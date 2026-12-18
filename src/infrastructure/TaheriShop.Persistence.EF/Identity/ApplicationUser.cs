using Microsoft.AspNetCore.Identity;

namespace TaheriShop.Persistence.EF.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? LandlineNumber { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
    public string? TwoFactorMethod { get; set; }
    public DateTime? TwoFactorSuspendedUntilUtc { get; set; }
    public bool TwoFactorSuspendedIndefinitely { get; set; }
}
