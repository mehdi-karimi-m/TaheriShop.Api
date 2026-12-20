using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Persistence.EF.Identity;
using TaheriShop.Infrastructure.Identity.Customers;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = UserRoles.SuperAdmin)]
[Route("api/admin/users")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UserAdminController(IdentityDataContext db, UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles, SignInManager<ApplicationUser> signIn, TimeProvider clock, CustomerProvisioner customers) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] string? search = null, CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 1000000 || search?.Length > 200) return BadRequest();
        var query = users.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(user => (user.FirstName + " " + user.LastName).Contains(term) || user.UserName!.Contains(term) || user.PhoneNumber!.Contains(term));
        }
        return Ok(await query.OrderBy(user => user.UserName).Skip((page - 1) * 50).Take(50)
            .Select(user => new
            {
                user.Id,
                user.UserName,
                user.FirstName,
                user.LastName,
                mobileNumber = user.PhoneNumber,
                user.LandlineNumber,
                user.Address,
                user.Email,
                user.IsActive,
                user.TwoFactorEnabled,
                user.TwoFactorMethod,
                user.TwoFactorSuspendedUntilUtc,
                user.TwoFactorSuspendedIndefinitely
            }).ToArrayAsync(cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken cancellationToken)
    {
        if (request.Role is not (UserRoles.SuperAdmin or UserRoles.Operator or UserRoles.Customer)) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await roles.RoleExistsAsync(request.Role))
        {
            var roleResult = await roles.CreateAsync(new IdentityRole<Guid>(request.Role));
            if (!roleResult.Succeeded) return BadRequest(roleResult.Errors);
        }
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.UserName,
            FirstName = request.Profile.FirstName,
            LastName = request.Profile.LastName,
            PhoneNumber = request.Profile.MobileNumber,
            LandlineNumber = request.Profile.LandlineNumber,
            Address = request.Profile.Address,
            Email = request.Profile.Email,
            TwoFactorEnabled = false
        };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return BadRequest(result.Errors);
        result = await users.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded) return BadRequest(result.Errors);
        var actor = (await users.GetUserAsync(User))!;
        if (request.Role == UserRoles.Customer) await customers.CreateAsync(user.Id, actor.Id, cancellationToken: cancellationToken);
        Audit(actor.Id, user.Id, "UserCreated", request.Role);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Created($"/api/admin/users/{user.Id}", new { user.Id, user.UserName });
    }

    [HttpGet("{userId:guid}/permissions")]
    public async Task<IActionResult> GetPermissions(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? NotFound() : Ok(new
        {
            roles = await users.GetRolesAsync(user),
            catalog = UserPermissions.All,
            operatorDefaults = UserPermissions.OperatorDefaults,
            overrides = await db.PermissionOverrides.AsNoTracking().Where(entry => entry.UserId == userId)
                .ToDictionaryAsync(entry => entry.Permission, entry => entry.Granted, cancellationToken)
        });
    }

    [HttpPut("{userId:guid}/permissions")]
    public async Task<IActionResult> Permissions(Guid userId, PermissionChangeRequest request, CancellationToken cancellationToken)
    {
        var actor = (await users.GetUserAsync(User))!;
        if (!(await signIn.CheckPasswordSignInAsync(actor, request.Password, true)).Succeeded) return Unauthorized();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (!await users.IsInRoleAsync(user, UserRoles.Operator)) return Conflict(new { error = "OnlyOperatorPermissionsAreCustomizable" });
        if (request.Overrides.Keys.Any(key => !UserPermissions.All.Contains(key))) return BadRequest(new { error = "UnknownPermission" });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var old = await db.PermissionOverrides.Where(entry => entry.UserId == userId).ToArrayAsync(cancellationToken);
        var previous = old.ToDictionary(entry => entry.Permission, entry => entry.Granted);
        foreach (var existing in old)
        {
            if (request.Overrides.TryGetValue(existing.Permission, out var granted)) existing.Granted = granted;
            else db.PermissionOverrides.Remove(existing);
        }
        foreach (var entry in request.Overrides.Where(entry => old.All(existing => existing.Permission != entry.Key)))
            db.PermissionOverrides.Add(new UserPermissionOverride { UserId = userId, Permission = entry.Key, Granted = entry.Value });
        Audit(actor.Id, userId, "PermissionsChanged", JsonSerializer.Serialize(new { request.Reason, before = previous, after = request.Overrides }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("{userId:guid}/two-factor-suspension")]
    public async Task<IActionResult> Suspend(Guid userId, SuspensionRequest request, CancellationToken cancellationToken)
    {
        var actor = (await users.GetUserAsync(User))!;
        if (!(await signIn.CheckPasswordSignInAsync(actor, request.Password, true)).Succeeded) return Unauthorized();
        if (request.Indefinitely && request.UntilUtc.HasValue || request.UntilUtc.HasValue &&
            (request.UntilUtc.Value.Kind != DateTimeKind.Utc || request.UntilUtc <= clock.GetUtcNow().UtcDateTime))
            return BadRequest(new { error = "UseFutureUtcExpirationOrNullToResume" });
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        var before = new { user.TwoFactorSuspendedUntilUtc, user.TwoFactorSuspendedIndefinitely };
        user.TwoFactorSuspendedUntilUtc = request.UntilUtc;
        user.TwoFactorSuspendedIndefinitely = request.Indefinitely;
        Audit(actor.Id, userId, "TwoFactorSuspensionChanged", JsonSerializer.Serialize(new { request.Reason, before, request.UntilUtc, request.Indefinitely }));
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return BadRequest(result.Errors);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private void Audit(Guid actor, Guid? target, string action, string details) => db.SecurityAudit.Add(new SecurityAuditEntry
    {
        ActorId = actor,
        TargetUserId = target,
        Action = action,
        Details = details,
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime
    });
}
