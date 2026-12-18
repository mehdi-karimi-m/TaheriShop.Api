using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Captcha;

public sealed class CaptchaService(IdentityDataContext db, IDataProtectionProvider protection,
    GoogleCaptchaVerifier google, IOptionsSnapshot<CaptchaOptions> options, TimeProvider clock)
{
    public const string GoogleProvider = "GoogleRecaptcha";
    public const string InternalProvider = "InternalImage";
    private readonly IDataProtector _protector = protection.CreateProtector("TaheriShop.Captcha.v1");

    public async Task<string> GetProviderAsync(CancellationToken cancellationToken) =>
        options.Value.ForceInternalImage ? InternalProvider :
        (await db.SecuritySettings.AsNoTracking().SingleAsync(entry => entry.Id == 1, cancellationToken)).CaptchaProvider
        ?? options.Value.Provider;

    public async Task<object> CreateAsync(CancellationToken cancellationToken)
    {
        var provider = await GetProviderAsync(cancellationToken);
        if (provider == GoogleProvider)
        {
            return new { provider, siteKey = options.Value.SiteKey, action = "login" };
        }
        if (provider != InternalProvider) throw new CaptchaUnavailableException();

        var answer = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var challenge = new CaptchaChallenge
        {
            ProtectedAnswer = _protector.Protect(answer),
            ExpiresAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(2)
        };
        db.CaptchaChallenges.Add(challenge);
        await db.SaveChangesAsync(cancellationToken);
        return new
        {
            provider,
            challengeId = challenge.Id,
            expiresAtUtc = challenge.ExpiresAtUtc,
            image = "data:image/png;base64," + Convert.ToBase64String(CaptchaImage.Render(answer))
        };
    }

    public async Task<bool> VerifyAsync(CaptchaProof proof, CancellationToken cancellationToken)
    {
        var provider = await GetProviderAsync(cancellationToken);
        if (provider == GoogleProvider) return await google.VerifyAsync(proof.Token, cancellationToken);
        if (provider != InternalProvider) throw new CaptchaUnavailableException();
        if (!proof.ChallengeId.HasValue || proof.Answer is null) return false;
        var challenge = await db.CaptchaChallenges.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Id == proof.ChallengeId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        if (challenge is null || challenge.Consumed || challenge.ExpiresAtUtc <= now) return false;
        var consumed = await db.CaptchaChallenges.Where(entry => entry.Id == challenge.Id && !entry.Consumed && entry.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.Consumed, true), cancellationToken);
        if (consumed != 1) return false;
        try
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(_protector.Unprotect(challenge.ProtectedAnswer)),
                Encoding.UTF8.GetBytes(proof.Answer.Trim()));
        }
        catch (CryptographicException) { return false; }
    }
}
