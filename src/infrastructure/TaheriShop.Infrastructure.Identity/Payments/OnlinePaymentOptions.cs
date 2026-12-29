namespace TaheriShop.Infrastructure.Identity.Payments;

public sealed class OnlinePaymentOptions
{
    public string AmountUnit { get; set; } = "";
    public string ReportAmountUnit { get; set; } = "";
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "PayPing";
    public string AccessToken { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";
}
