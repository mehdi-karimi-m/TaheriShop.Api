namespace TaheriShop.Persistence.EF.Identity;

public sealed class SecuritySettings
{
    public int Id { get; set; } = 1;
    public string? CaptchaProvider { get; set; }
    public DateTime? TwoFactorSuspendedUntilUtc { get; set; }
    public bool TwoFactorSuspendedIndefinitely { get; set; }
}
