namespace TaheriShop.Persistence.EF.Identity;

public sealed class CaptchaChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProtectedAnswer { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public bool Consumed { get; set; }
}
