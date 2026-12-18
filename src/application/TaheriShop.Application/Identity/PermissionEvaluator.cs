using TaheriShop.Application.Contract.Identity;

namespace TaheriShop.Application.Identity;

public static class PermissionEvaluator
{
    public static bool IsGranted(string permission, IReadOnlyCollection<string> roles,
        IReadOnlyDictionary<string, bool> overrides)
    {
        if (!UserPermissions.All.Contains(permission))
        {
            return false;
        }

        if (roles.Contains(UserRoles.SuperAdmin))
        {
            return true;
        }

        if (!roles.Contains(UserRoles.Operator))
        {
            return false;
        }

        return overrides.TryGetValue(permission, out var granted)
            ? granted
            : UserPermissions.OperatorDefaults.Contains(permission);
    }
}
