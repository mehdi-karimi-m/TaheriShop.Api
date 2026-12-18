using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Authentication;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[Route("api/security/two-factor")]
[EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TwoFactorController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    ChallengeService challenges, IdentityDataContext db, TimeProvider clock) : ControllerBase
{
    [HttpPost("authenticator/setup")]
    public async Task<IActionResult> SetupAuthenticator(PasswordRequest request)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await VerifyPassword(user, request.Password)) return Unauthorized();
        if (user.TwoFactorEnabled) return Conflict(new { error = "DisableExistingTwoFactorFirst" });
        var result = await users.ResetAuthenticatorKeyAsync(user);
        if (!result.Succeeded) return BadRequest(result.Errors);
        var key = await users.GetAuthenticatorKeyAsync(user);
        await signIn.RefreshSignInAsync(user);
        return Ok(new
        {
            sharedKey = key,
            authenticatorUri = $"otpauth://totp/TaheriShop:{Uri.EscapeDataString(user.UserName!)}?secret={key}&issuer=TaheriShop&digits=6"
        });
    }

    [HttpPost("authenticator/enable")]
    public async Task<IActionResult> EnableAuthenticator(AuthenticatorEnableRequest request)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await VerifyPassword(user, request.Password)) return Unauthorized();
        if (user.TwoFactorEnabled) return Conflict();
        if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.Code))
        {
            await users.AccessFailedAsync(user);
            return BadRequest(new { error = "InvalidVerificationCode" });
        }
        return await Enable(user, ChallengeService.AuthenticatorMethod);
    }

    [HttpPost("sms/send")]
    public async Task<IActionResult> SendSms(SmsChallengeRequest request, CancellationToken cancellationToken)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await VerifyPassword(user, request.Password)) return Unauthorized();
        if (request.Purpose == ChallengeService.EnableSmsPurpose && user.TwoFactorEnabled ||
            request.Purpose == ChallengeService.DisablePurpose && (!user.TwoFactorEnabled || user.TwoFactorMethod != ChallengeService.SmsMethod))
            return Conflict();
        if (request.Purpose is not (ChallengeService.EnableSmsPurpose or ChallengeService.DisablePurpose)) return BadRequest();
        var challenge = await challenges.CreateAsync(user, request.Purpose, ChallengeService.SmsMethod, cancellationToken);
        return challenge is null ? StatusCode(429) : Ok(new { challengeId = challenge.Id, expiresAtUtc = challenge.ExpiresAtUtc });
    }

    [HttpPost("sms/enable")]
    public async Task<IActionResult> EnableSms(SmsEnableRequest request, CancellationToken cancellationToken)
    {
        var current = (await users.GetUserAsync(User))!;
        if (current.TwoFactorEnabled) return Conflict();
        var user = await challenges.ConsumeAsync(request.ChallengeId, ChallengeService.EnableSmsPurpose, request.Code,
            false, current.Id, cancellationToken);
        if (user is null) return BadRequest(new { error = "InvalidVerificationCode" });
        user.PhoneNumberConfirmed = true;
        return await Enable(user, ChallengeService.SmsMethod);
    }

    [HttpPost("disable")]
    public async Task<IActionResult> Disable(DisableTwoFactorRequest request, CancellationToken cancellationToken)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await VerifyPassword(user, request.Password)) return Unauthorized();
        if (!user.TwoFactorEnabled) return Conflict();
        bool verified;
        if (request.UseRecoveryCode)
            verified = (await users.RedeemTwoFactorRecoveryCodeAsync(user, request.Code)).Succeeded;
        else if (user.TwoFactorMethod == ChallengeService.AuthenticatorMethod)
            verified = await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.Code);
        else
            verified = request.ChallengeId.HasValue && await challenges.ConsumeAsync(request.ChallengeId.Value,
                ChallengeService.DisablePurpose, request.Code, false, user.Id, cancellationToken) is not null;
        if (!verified)
        {
            await users.AccessFailedAsync(user);
            return BadRequest(new { error = "InvalidVerificationCode" });
        }

        user.TwoFactorEnabled = false;
        user.TwoFactorMethod = null;
        user.TwoFactorSuspendedUntilUtc = null;
        user.TwoFactorSuspendedIndefinitely = false;
        return await SaveSecurityChange(user, "TwoFactorDisabled", false);
    }

    private async Task<IActionResult> Enable(ApplicationUser user, string method)
    {
        user.TwoFactorEnabled = true;
        user.TwoFactorMethod = method;
        user.TwoFactorSuspendedUntilUtc = null;
        user.TwoFactorSuspendedIndefinitely = false;
        return await SaveSecurityChange(user, "TwoFactorEnabled", true);
    }

    private async Task<IActionResult> SaveSecurityChange(ApplicationUser user, string action, bool generateRecoveryCodes)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) return BadRequest(result.Errors);
        var recoveryCodes = generateRecoveryCodes ? await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) : null;
        db.SecurityAudit.Add(new SecurityAuditEntry
        {
            ActorId = user.Id,
            TargetUserId = user.Id,
            Action = action,
            Details = user.TwoFactorMethod ?? string.Empty,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await signIn.SignInAsync(user, isPersistent: false, authenticationMethod: user.TwoFactorEnabled ? "mfa" : "pwd");
        return Ok(new { user.TwoFactorEnabled, user.TwoFactorMethod, recoveryCodes });
    }

    private async Task<bool> VerifyPassword(ApplicationUser user, string password) =>
        (await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded;
}
