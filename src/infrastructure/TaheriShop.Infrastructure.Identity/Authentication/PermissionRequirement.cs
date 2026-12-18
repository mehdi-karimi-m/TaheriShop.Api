using Microsoft.AspNetCore.Authorization;

namespace TaheriShop.Infrastructure.Identity.Authentication;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
