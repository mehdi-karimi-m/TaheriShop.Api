using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Payments;
using TaheriShop.Infrastructure.Identity.Payments;

namespace TaheriShop.Identity.UnitTests;

public sealed class PayPingGatewayTests
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request); }
    private static HttpResponseMessage Reply(HttpStatusCode code, object value) => new(code) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    private static PayPingGateway Gateway(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => new(new HttpClient(new Handler(send)), Options.Create(new OnlinePaymentOptions { AmountUnit = "Rial", ReportAmountUnit = "Rial", AccessToken = "synthetic-token" }));
    [Fact]
    public async Task Create_sends_the_confirmed_wire_unit_and_private_bearer_and_uses_fixed_payment_host()
    {
        var id = Guid.NewGuid();
        var gateway = Gateway(async request =>
        {
            Assert.Equal("https://api.payping.ir/v3/pay", request.RequestUri!.ToString());
            Assert.Equal("Bearer synthetic-token", request.Headers.Authorization!.ToString());
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal(12345, json.RootElement.GetProperty("amount").GetInt32());
            Assert.Equal(id.ToString(), json.RootElement.GetProperty("clientRefId").GetString());
            return Reply(HttpStatusCode.OK, new { paymentCode = "abc123", amount = 12345, gatewayAmount = 12345, payerWage = 0, url = "https://untrusted.example" });
        });
        var result = await gateway.CreateAsync(id, 12345, "https://example.test/return", default);
        Assert.Equal("https://api.payping.ir/v3/pay/start/abc123", result.Url);
    }
    [Theory]
    [InlineData(202)]
    [InlineData(502)]
    public async Task Processing_is_never_treated_as_success(int status)
    {
        var gateway = Gateway(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)));
        Assert.Null(await gateway.VerifyAsync("code", 42, 1000, default));
    }
    [Fact]
    public async Task Already_verified_110_requires_the_server_returned_matching_receipt_data()
    {
        var id = Guid.NewGuid();
        var gateway = Gateway(_ => Task.FromResult(Reply(HttpStatusCode.Conflict, new { metaData = new { code = 110, message = new { Amount = 1234, PayerWage = 0, BusinessWage = 10, GatewayAmount = 1234, ClientRefId = id.ToString(), PaymentRefId = 42, Code = "code" } } })));
        var receipt = await gateway.VerifyAsync("code", 42, 1234, default);
        Assert.NotNull(receipt);
        Assert.Null(receipt.Vat); Assert.Equal(1234, receipt.Amount); Assert.Equal(id.ToString(), receipt.ClientReference); Assert.Equal(42, receipt.Reference);
    }
    [Fact]
    public async Task Non_110_conflict_cannot_verify()
    {
        var gateway = Gateway(_ => Task.FromResult(Reply(HttpStatusCode.Conflict, new { metaData = new { code = 999 } })));
        await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.VerifyAsync("code", 42, 1000, default));
    }
    [Fact]
    public async Task Cancel_sends_delete_and_only_a_confirmed_gateway_deletion_releases_a_link()
    {
        var gateway = Gateway(async request =>
        {
            Assert.Equal(HttpMethod.Delete, request.Method);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("code", json.RootElement.GetProperty("paymentCode").GetString());
            return new(HttpStatusCode.NoContent);
        });
        Assert.True(await gateway.CancelAsync("code", 1000, default));
    }
    [Fact]
    public async Task Toman_requests_and_receipts_convert_exactly_while_report_can_use_confirmed_rials()
    {
        var id = Guid.NewGuid();
        var gateway = new PayPingGateway(new HttpClient(new Handler(async request =>
        {
            if (request.Method == HttpMethod.Get) return Reply(HttpStatusCode.OK, new { code = "code", clientRefId = id.ToString(), amount = 12340, paymentStatus = 25, refId = "42" });
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal(1234, json.RootElement.GetProperty("amount").GetInt32());
            return Reply(HttpStatusCode.OK, new { code = "code", clientRefId = id.ToString(), paymentRefId = 42, amount = 1234, gatewayAmount = 1234, payerWage = 0, businessWage = 10, paypingVat = 1 });
        })), Options.Create(new OnlinePaymentOptions { AccessToken = "synthetic", AmountUnit = "Toman", ReportAmountUnit = "Rial" }));
        var receipt = await gateway.VerifyAsync("code", 42, 12340, default);
        Assert.Equal(12340, receipt!.Amount); Assert.Equal(100, receipt.BusinessFee); Assert.Equal(10, receipt.Vat);
        Assert.Equal(12340, (await gateway.ReportAsync("code", default)).Amount);
        await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.VerifyAsync("code", 42, 12341, default));
    }

}
