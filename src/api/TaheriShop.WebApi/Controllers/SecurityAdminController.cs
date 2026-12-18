using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Captcha;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = UserRoles.SuperAdmin)]
[Route("api/admin/security")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SecurityAdminController(IdentityDataContext db, UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await db.SecuritySettings.AsNoTracking().SingleAsync(entry => entry.Id == 1, cancellationToken));

    [HttpPut("captcha")]
    public async Task<IActionResult> Captcha(CaptchaProviderRequest request, CancellationToken cancellationToken)
    {
        if (request.Provider is not (CaptchaService.GoogleProvider or CaptchaService.InternalProvider)) return BadRequest();
        var actor = (await users.GetUserAsync(User))!;
        if (!(await signIn.CheckPasswordSignInAsync(actor, request.Password, true)).Succeeded) return Unauthorized();
        var settings = await db.SecuritySettings.SingleAsync(entry => entry.Id == 1, cancellationToken);
        var before = settings.CaptchaProvider;
        settings.CaptchaProvider = request.Provider;
        AddAudit(actor.Id, "CaptchaProviderChanged", new { request.Reason, before, after = request.Provider });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("two-factor-suspension")]
    public async Task<IActionResult> Suspend(SuspensionRequest request, CancellationToken cancellationToken)
    {
        var actor = (await users.GetUserAsync(User))!;
        if (!(await signIn.CheckPasswordSignInAsync(actor, request.Password, true)).Succeeded) return Unauthorized();
        if (request.Indefinitely && request.UntilUtc.HasValue || request.UntilUtc.HasValue &&
            (request.UntilUtc.Value.Kind != DateTimeKind.Utc || request.UntilUtc <= clock.GetUtcNow().UtcDateTime))
            return BadRequest(new { error = "UseFutureUtcExpirationOrNullToResume" });
        var settings = await db.SecuritySettings.SingleAsync(entry => entry.Id == 1, cancellationToken);
        var before = new { settings.TwoFactorSuspendedUntilUtc, settings.TwoFactorSuspendedIndefinitely };
        settings.TwoFactorSuspendedUntilUtc = request.UntilUtc;
        settings.TwoFactorSuspendedIndefinitely = request.Indefinitely;
        AddAudit(actor.Id, "GlobalTwoFactorSuspensionChanged", new { request.Reason, before, request.UntilUtc, request.Indefinitely });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] int page = 1, CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 1000000) return BadRequest();
        return Ok(await db.SecurityAudit.AsNoTracking().OrderByDescending(entry => entry.CreatedAtUtc)
            .Skip((page - 1) * 50).Take(50).ToArrayAsync(cancellationToken));
    }

    private void AddAudit(Guid actor, string action, object details) => db.SecurityAudit.Add(new SecurityAuditEntry
    {
        ActorId = actor,
        Action = action,
        Details = JsonSerializer.Serialize(details),
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime
    });
}
