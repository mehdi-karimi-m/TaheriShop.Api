using System.Text.Json;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Messaging;

namespace TaheriShop.Infrastructure.Identity.Sms;

public sealed class KavenegarSmsSender(HttpClient client, IOptionsSnapshot<KavenegarOptions> options) : ISmsSender
{
    public async Task SendVerificationCodeAsync(string mobileNumber, string code, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ApiKey) || string.IsNullOrWhiteSpace(settings.VerificationTemplate))
        {
            throw new SmsDeliveryException();
        }

        // Kavenegar requires the API key in the URL. This client must have HTTP logging disabled.
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.kavenegar.com/v1/{Uri.EscapeDataString(settings.ApiKey)}/verify/lookup.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["receptor"] = mobileNumber,
                ["token"] = code,
                ["template"] = settings.VerificationTemplate,
                ["type"] = "sms"
            })
        };

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new SmsDeliveryException();
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var result = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (result.RootElement.ValueKind != JsonValueKind.Object ||
                !result.RootElement.TryGetProperty("return", out var status) ||
                status.ValueKind != JsonValueKind.Object ||
                !status.TryGetProperty("status", out var codeValue) ||
                codeValue.ValueKind != JsonValueKind.Number ||
                !codeValue.TryGetInt32(out var statusCode) || statusCode != 200)
            {
                throw new SmsDeliveryException();
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
                                          exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Do not expose the vendor URL/API key, destination number, code or response body.
            throw new SmsDeliveryException();
        }
    }
}
