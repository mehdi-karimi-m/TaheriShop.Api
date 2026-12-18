using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TaheriShop.Infrastructure.Identity.Captcha;

public sealed class GoogleCaptchaVerifier(HttpClient client, IOptionsSnapshot<CaptchaOptions> options, TimeProvider clock)
{
    public async Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.SecretKey) || settings.AllowedHostnames.Length == 0)
        {
            throw new CaptchaUnavailableException();
        }

        try
        {
            using var response = await client.PostAsync("https://www.google.com/recaptcha/api/siteverify",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["secret"] = settings.SecretKey,
                    ["response"] = token
                }), cancellationToken);
            if (!response.IsSuccessStatusCode) throw new CaptchaUnavailableException();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = document.RootElement;
            var now = clock.GetUtcNow();
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.True &&
                   root.TryGetProperty("score", out var score) && score.ValueKind == JsonValueKind.Number &&
                   score.TryGetDouble(out var value) && double.IsFinite(value) && value >= settings.MinimumScore && value <= 1 &&
                   root.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String && action.GetString() == "login" &&
                   root.TryGetProperty("hostname", out var hostname) && hostname.ValueKind == JsonValueKind.String &&
                   settings.AllowedHostnames.Contains(hostname.GetString(), StringComparer.OrdinalIgnoreCase) &&
                   root.TryGetProperty("challenge_ts", out var timestamp) && timestamp.ValueKind == JsonValueKind.String &&
                   timestamp.TryGetDateTimeOffset(out var created) && created > now.AddMinutes(-2) && created <= now.AddSeconds(30);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
                                          exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new CaptchaUnavailableException();
        }
    }
}
