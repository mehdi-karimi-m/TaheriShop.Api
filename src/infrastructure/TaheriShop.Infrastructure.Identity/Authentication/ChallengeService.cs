using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Messaging;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Authentication;

public sealed class ChallengeService(IdentityDataContext db, UserManager<ApplicationUser> users,
    ISmsSender sms, IDataProtectionProvider protection, TimeProvider clock, IOptions<AuthenticationOptions> options)
{
    public const string SmsMethod = "Sms";
    public const string AuthenticatorMethod = "Authenticator";
    public const string RecoveryMethod = "RecoveryCode";
    public const string LoginPurpose = "Login";
    public const string EnableSmsPurpose = "EnableSms";
    public const string DisablePurpose = "DisableTwoFactor";
    private readonly IDataProtector _protector = protection.CreateProtector("TaheriShop.SmsCodes.v1");

    public async Task<AuthenticationChallenge?> CreateAsync(ApplicationUser user, string purpose, string method,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (method == SmsMethod && await db.AuthenticationChallenges.AnyAsync(challenge =>
                challenge.UserId == user.Id && challenge.Method == SmsMethod &&
                challenge.CreatedAtUtc > now.AddSeconds(-options.Value.SmsCooldownSeconds), cancellationToken))
        {
            return null;
        }

        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var challenge = new AuthenticationChallenge
        {
            UserId = user.Id,
            SecurityStamp = await users.GetSecurityStampAsync(user),
            Purpose = purpose,
            Method = method,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(options.Value.ChallengeLifetimeMinutes),
            ProtectedCode = method == SmsMethod ? _protector.Protect(code) : null
        };
        db.AuthenticationChallenges.Add(challenge);
        await db.SaveChangesAsync(cancellationToken);

        if (method == SmsMethod)
        {
            try
            {
                await sms.SendVerificationCodeAsync(user.PhoneNumber!, code, cancellationToken);
            }
            catch
            {
                challenge.Consumed = true;
                await db.SaveChangesAsync(CancellationToken.None);
                throw;
            }
        }

        return challenge;
    }

    public async Task<ApplicationUser?> ConsumeAsync(Guid id, string purpose, string code, bool recoveryCode,
        Guid? requiredUserId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var challenge = await db.AuthenticationChallenges.AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (challenge is null || challenge.Consumed || challenge.Purpose != purpose || challenge.ExpiresAtUtc <= now ||
            challenge.Attempts >= options.Value.MaximumChallengeAttempts ||
            requiredUserId.HasValue && challenge.UserId != requiredUserId.Value)
        {
            return null;
        }

        var user = await users.FindByIdAsync(challenge.UserId.ToString());
        if (user is null || !user.IsActive || await users.IsLockedOutAsync(user) ||
            challenge.SecurityStamp != await users.GetSecurityStampAsync(user))
        {
            return null;
        }

        var reserved = await db.AuthenticationChallenges.Where(entry => entry.Id == id && !entry.Consumed &&
                entry.Attempts == challenge.Attempts && entry.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.Attempts, entry => entry.Attempts + 1), cancellationToken);
        if (reserved != 1)
        {
            return null;
        }

        var valid = recoveryCode && purpose == LoginPurpose
            ? (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded
            : challenge.Method == AuthenticatorMethod
                ? await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code)
                : challenge.ProtectedCode is not null && Matches(challenge.ProtectedCode, code);

        if (!valid)
        {
            await users.AccessFailedAsync(user);
            return null;
        }

        var consumed = await db.AuthenticationChallenges.Where(entry => entry.Id == id && !entry.Consumed &&
                entry.Attempts == challenge.Attempts + 1 && entry.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.Consumed, true), cancellationToken);
        if (consumed != 1)
        {
            return null;
        }

        await users.ResetAccessFailedCountAsync(user);
        return user;
    }

    private bool Matches(string protectedCode, string code)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(_protector.Unprotect(protectedCode)),
                Encoding.UTF8.GetBytes(code));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
