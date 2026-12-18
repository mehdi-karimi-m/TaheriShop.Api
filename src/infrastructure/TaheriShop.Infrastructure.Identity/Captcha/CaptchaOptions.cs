namespace TaheriShop.Infrastructure.Identity.Captcha;

public sealed class CaptchaOptions
{
    public string Provider { get; set; } = "GoogleRecaptcha";
    public bool ForceInternalImage { get; set; }
    public string SiteKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public double MinimumScore { get; set; } = 0.5;
    public string[] AllowedHostnames { get; set; } = [];
}
