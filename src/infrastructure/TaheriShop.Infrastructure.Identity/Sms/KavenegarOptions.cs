namespace TaheriShop.Infrastructure.Identity.Sms;

public sealed class KavenegarOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string VerificationTemplate { get; set; } = string.Empty;
}
