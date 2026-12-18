using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Identity;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Authentication;

public sealed class PermissionHandler(IdentityDataContext db, UserManager<ApplicationUser> users)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return;
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive) return;
        var overrides = await db.PermissionOverrides.AsNoTracking().Where(entry => entry.UserId == userId)
            .ToDictionaryAsync(entry => entry.Permission, entry => entry.Granted);
        var roles = await users.GetRolesAsync(user);
        if (PermissionEvaluator.IsGranted(requirement.Permission, roles.ToArray(), overrides)) context.Succeed(requirement);
    }
}
