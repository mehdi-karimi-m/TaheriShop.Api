using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Payments;

namespace TaheriShop.Infrastructure.Identity.Payments;

// Keep the application contract in rials; require explicit, confirmed wire units.
public sealed class PayPingGateway(HttpClient client, IOptions<OnlinePaymentOptions> options) : IPaymentGateway
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private long Rials(long wireAmount, bool report = false) => checked(wireAmount * Factor(report));
    private int Wire(int rials)
    {
        var factor = Factor(false);
        if (rials % factor != 0) throw new GatewayUnavailableException();
        return checked((int)(rials / factor));
    }
    private int Factor(bool report) => (report ? options.Value.ReportAmountUnit : options.Value.AmountUnit) switch
    { "Rial" => 1, "Toman" => 10, _ => throw new GatewayUnavailableException() };
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.AccessToken)) throw new GatewayUnavailableException();
        using var request = new HttpRequestMessage(method, "https://api.payping.ir/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.AccessToken);
        if (body is not null) request.Content = JsonContent.Create(body);
        try { return await client.SendAsync(request, ct); }
        catch (HttpRequestException) { throw new GatewayUnavailableException(); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GatewayUnavailableException(); }
    }
    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try { return await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct); }
        catch (JsonException) { throw new GatewayUnavailableException(); }
    }
    private static JsonElement Property(JsonElement value, string name)
    {
        foreach (var p in value.EnumerateObject()) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        throw new GatewayUnavailableException();
    }
    private static string Text(JsonElement value, string name) => Property(value, name).GetString() ?? throw new GatewayUnavailableException();
    private static long Number(JsonElement value, string name) => Property(value, name).GetInt64();
    private static long? OptionalNumber(JsonElement value, string name)
    {
        foreach (var p in value.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number) return p.Value.GetInt64();
        return null;
    }
    public async Task<GatewayPayment> CreateAsync(Guid reference, int amountRials, string returnUrl, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "v3/pay", new { amount = Wire(amountRials), returnUrl, clientRefId = reference.ToString(), description = "پرداخت حساب طاهری‌شاپ", isReversible = false }, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new GatewayRejectedException();
        if (response.StatusCode != HttpStatusCode.OK) throw new GatewayUnavailableException();
        var data = await ReadAsync(response, ct);
        var code = Text(data, "paymentCode");
        // Do not redirect a browser to an arbitrary URL supplied in a response.
        if (code.Length is < 1 or > 100 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')) throw new GatewayUnavailableException();
        return new(code, "https://api.payping.ir/v3/pay/start/" + Uri.EscapeDataString(code), Rials(Number(data, "amount")), Rials(Number(data, "gatewayAmount")), Rials(Number(data, "payerWage")));
    }
    public async Task<GatewayVerification?> VerifyAsync(string code, long reference, int amountRials, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "v3/pay/verify", new { paymentCode = code, paymentRefId = reference, amount = Wire(amountRials) }, ct);
        if (response.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.BadGateway) return null;
        var data = await ReadAsync(response, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var meta = Property(data, "metaData");
            if (Number(meta, "code") != 110) throw new GatewayUnavailableException();
            data = Property(meta, "message");
        }
        else if (response.StatusCode != HttpStatusCode.OK) throw new GatewayUnavailableException();
        return new(Text(data, "code"), Text(data, "clientRefId"), Number(data, "paymentRefId"), Rials(Number(data, "amount")), Rials(Number(data, "gatewayAmount")), Rials(Number(data, "payerWage")), Rials(Number(data, "businessWage")), OptionalNumber(data, "paypingVat") is { } vat ? Rials(vat) : null);
    }
    public async Task<bool> CancelAsync(string code, int amountRials, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Delete, "v3/pay", new { paymentCode = code }, ct);
        if (response.StatusCode == HttpStatusCode.NoContent) return true;
        return false;
    }
    public async Task<GatewayReport> ReportAsync(string code, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, "v3/report/" + Uri.EscapeDataString(code), null, ct);
        if (response.StatusCode != HttpStatusCode.OK) throw new GatewayUnavailableException();
        var data = await ReadAsync(response, ct); long? reference = null;
        var raw = Property(data, "refId");
        if (raw.ValueKind == JsonValueKind.Number) reference = raw.GetInt64();
        else if (raw.ValueKind == JsonValueKind.String && long.TryParse(raw.GetString(), out var parsed)) reference = parsed;
        return new(Text(data, "code"), Text(data, "clientRefId"), Rials(Number(data, "amount"), report: true), (int)Number(data, "paymentStatus"), reference);
    }
}
