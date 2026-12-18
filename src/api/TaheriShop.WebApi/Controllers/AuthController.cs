using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Authentication;
using TaheriShop.Infrastructure.Identity.Captcha;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    CaptchaService captcha, ChallengeService challenges, IdentityDataContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("antiforgery")]
    public IActionResult Antiforgery([FromServices] IAntiforgery antiforgery) =>
        Ok(new { token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpGet("captcha")]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Captcha(CancellationToken cancellationToken) => Ok(await captcha.CreateAsync(cancellationToken));

    [HttpPost("login")]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        if (!await captcha.VerifyAsync(request.Captcha, cancellationToken)) return BadRequest(new { error = "InvalidCaptcha" });
        var user = await users.FindByNameAsync(request.UserName);
        if (user is null || !user.IsActive || !(await signIn.CheckPasswordSignInAsync(user, request.Password, true)).Succeeded)
            return Unauthorized(new { error = "InvalidCredentials" });

        var now = clock.GetUtcNow().UtcDateTime;
        var global = await db.SecuritySettings.AsNoTracking().SingleAsync(entry => entry.Id == 1, cancellationToken);
        if (user.TwoFactorEnabled && !user.TwoFactorSuspendedIndefinitely && !global.TwoFactorSuspendedIndefinitely &&
            !(user.TwoFactorSuspendedUntilUtc > now) && !(global.TwoFactorSuspendedUntilUtc > now))
        {
            if (user.TwoFactorMethod is not (ChallengeService.SmsMethod or ChallengeService.AuthenticatorMethod) ||
                user.TwoFactorMethod == ChallengeService.SmsMethod && !user.PhoneNumberConfirmed)
                return StatusCode(409, new { error = "TwoFactorConfigurationRequired" });
            var challenge = await challenges.CreateAsync(user, ChallengeService.LoginPurpose,
                request.UseRecoveryCode ? ChallengeService.RecoveryMethod : user.TwoFactorMethod, cancellationToken);
            return challenge is null ? StatusCode(429) : Ok(new
            {
                status = "TwoFactorRequired",
                challengeId = challenge.Id,
                method = challenge.Method,
                expiresAtUtc = challenge.ExpiresAtUtc
            });
        }

        await signIn.SignInAsync(user, isPersistent: false, authenticationMethod: "pwd");
        return Ok(new { status = "SignedIn" });
    }

    [HttpPost("two-factor")]
    [EnableRateLimiting("authentication")]
    public async Task<IActionResult> CompleteLogin(CompleteLoginRequest request, CancellationToken cancellationToken)
    {
        var user = await challenges.ConsumeAsync(request.ChallengeId, ChallengeService.LoginPurpose, request.Code,
            request.UseRecoveryCode, null, cancellationToken);
        if (user is null) return Unauthorized(new { error = "InvalidVerificationCode" });
        await signIn.SignInAsync(user, isPersistent: false, authenticationMethod: "mfa");
        return Ok(new { status = "SignedIn" });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = (await users.GetUserAsync(User))!;
        var overrides = await db.PermissionOverrides.AsNoTracking().Where(entry => entry.UserId == user.Id)
            .ToDictionaryAsync(entry => entry.Permission, entry => entry.Granted);
        var roles = (await users.GetRolesAsync(user)).ToArray();
        return Ok(new
        {
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            mobileNumber = user.PhoneNumber,
            user.LandlineNumber,
            user.Address,
            user.Email,
            user.TwoFactorEnabled,
            user.TwoFactorMethod,
            user.TwoFactorSuspendedUntilUtc,
            user.TwoFactorSuspendedIndefinitely,
            roles,
            permissions = UserPermissions.All.Where(permission =>
                TaheriShop.Application.Identity.PermissionEvaluator.IsGranted(permission, roles, overrides))
        });
    }
}
