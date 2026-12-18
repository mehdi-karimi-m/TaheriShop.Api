namespace TaheriShop.Persistence.EF.Identity;

public sealed class UserPermissionOverride
{
    public Guid UserId { get; set; }
    public string Permission { get; set; } = string.Empty;
    public bool Granted { get; set; }
}
