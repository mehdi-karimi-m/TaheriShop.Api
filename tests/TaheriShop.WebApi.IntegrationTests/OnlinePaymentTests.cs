using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Application.Contract.Payments;
using TaheriShop.Domain.Finance;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Infrastructure.Identity.Payments;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class OnlinePaymentTests
{
    private sealed class Gateway : IPaymentGateway
    {
        public Guid Id; public int Amount; public int Creates; public bool Pending; public bool Mismatch; public bool UnknownCreate; public bool Rejected; public bool Cancelled;
        public Task<GatewayPayment> CreateAsync(Guid reference, int amountRials, string returnUrl, CancellationToken ct)
        {
            Creates++; Id = reference; Amount = amountRials;
            if (UnknownCreate) throw new GatewayUnavailableException();
            if (Rejected) throw new GatewayRejectedException();
            return Task.FromResult(new GatewayPayment("test-code", "https://api.payping.ir/v3/pay/start/test-code", amountRials, amountRials, 0));
        }
        public Task<GatewayVerification?> VerifyAsync(string code, long reference, int amountRials, CancellationToken ct) => Task.FromResult<GatewayVerification?>(Pending ? null : new(code, Id.ToString(), reference, Mismatch ? amountRials + 1 : amountRials, amountRials, 0, 100, 10));
        public Task<GatewayReport> ReportAsync(string code, CancellationToken ct) => Task.FromResult(new GatewayReport(code, Id.ToString(), Amount, 25, 123456));
        public Task<bool> CancelAsync(string code, int amountRials, CancellationToken ct) { Cancelled = true; return Task.FromResult(true); }
    }
    private static async Task<(AuthenticationFactory, Gateway, long)> Setup()
    {
        var gateway = new Gateway();
        var factory = new AuthenticationFactory
        {
            ExtraServices = services =>
        {
            services.RemoveAll<IPaymentGateway>(); services.AddSingleton<IPaymentGateway>(gateway);
            services.Configure<OnlinePaymentOptions>(o => { o.AmountUnit = "Rial"; o.ReportAmountUnit = "Rial"; o.Enabled = true; o.AccessToken = "synthetic"; o.PublicBaseUrl = "https://example.test"; });
        }
        };
        await factory.InitializeAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var customer = await db.Customers.Select(c => c.Id).SingleAsync();
        await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().AdjustmentAsync(new(Guid.NewGuid(), customer, factory.Clock.GetUtcNow().UtcDateTime, "-10000", "Synthetic test debt", null), factory.AdminId, default);
        return (factory, gateway, customer);
    }
    private static OnlinePaymentRequest Request(Guid? id = null, string amount = "1000") => new(id ?? Guid.NewGuid(), "Account", amount, null, null);
    private static async Task<OnlinePayment> Create(AuthenticationFactory f, OnlinePaymentRequest request)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OnlinePaymentService>().CreateAsync(f.CustomerId, request, default);
    }
    private static async Task Check(AuthenticationFactory f, Guid id, string? code = null)
    {
        using var scope = f.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OnlinePaymentService>().CheckAsync(id, code, null, default);
    }
    [Fact]
    public async Task Server_confirmation_posts_exactly_one_receipt_and_finishes_attempt_atomically()
    {
        var (f, gateway, customer) = await Setup(); using (f)
        {
            var p = await Create(f, Request());
            await Check(f, p.Id); await Check(f, p.Id);
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            var saved = await db.OnlinePayments.SingleAsync(); var doc = await db.FinancialDocuments.SingleAsync(d => d.Kind == FinancialDocumentKind.Payment);
            Assert.Equal("Completed", saved.Status); Assert.Null(saved.ActiveCustomerId); Assert.Equal(doc.Id, saved.DocumentId);
            Assert.Equal(-9000, (await db.Accounts.SingleAsync(a => a.CustomerId == customer)).Balance);
            Assert.Equal(1000, doc.SignedAmount); Assert.Equal(100, saved.BusinessFee); Assert.Equal(1, gateway.Creates);
        }
    }
    [Fact]
    public async Task Pending_and_mismatched_confirmations_cannot_credit_an_account()
    {
        var (f, gateway, _) = await Setup(); using (f)
        {
            var p = await Create(f, Request()); gateway.Pending = true; await Check(f, p.Id);
            gateway.Pending = false; gateway.Mismatch = true;
            await Assert.ThrowsAsync<FinancialProblem>(() => Check(f, p.Id));
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.False(await db.FinancialDocuments.AnyAsync(d => d.Kind == FinancialDocumentKind.Payment));
            Assert.Equal("Pending", (await db.OnlinePayments.SingleAsync()).Status);
        }
    }
    [Fact]
    public async Task Repeated_create_replays_same_operation_and_another_pending_payment_is_blocked()
    {
        var (f, gateway, _) = await Setup(); using (f)
        {
            var r = Request(); await Create(f, r); await Create(f, r);
            Assert.Equal(1, gateway.Creates);
            await Assert.ThrowsAsync<FinancialProblem>(() => Create(f, Request()));
            await Assert.ThrowsAsync<FinancialProblem>(() => Create(f, r with { Amount = "999" }));
        }
    }
    [Theory]
    [InlineData("10001")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    public async Task Invalid_amounts_never_reach_gateway(string amount)
    {
        var (f, gateway, _) = await Setup(); using (f)
        { await Assert.ThrowsAsync<FinancialProblem>(() => Create(f, Request(amount: amount))); Assert.Equal(0, gateway.Creates); }
    }
    [Fact]
    public async Task Unknown_create_is_not_repeated_and_can_be_recovered_from_provider_code()
    {
        var (f, gateway, _) = await Setup(); using (f)
        {
            gateway.UnknownCreate = true; var r = Request(); var p = await Create(f, r);
            Assert.Equal("NeedsReview", p.Status); await Create(f, r); Assert.Equal(1, gateway.Creates);
            await Check(f, p.Id, "test-code");
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal("Completed", (await db.OnlinePayments.SingleAsync()).Status);
        }
    }
    [Fact]
    public async Task Definitively_rejected_create_releases_the_customer_reservation()
    {
        var (f, gateway, _) = await Setup(); using (f)
        {
            gateway.Rejected = true; var p = await Create(f, Request()); Assert.Equal("Failed", p.Status);
            gateway.Rejected = false; Assert.Equal("Pending", (await Create(f, Request())).Status);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invoice_or_installment_payment_uses_server_remaining_amount_and_allocates(bool installment)
    {
        var (f, _, customer) = await Setup(); using (f)
        {
            long invoiceId; Guid dueId = Guid.Empty;
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
                var product = new TaheriShop.Domain.Catalog.Product("Synthetic", "synthetic", "", "", 1000, null, null, true, f.Clock.GetUtcNow().UtcDateTime);
                db.Products.Add(product); await db.SaveChangesAsync();
                var posting = scope.ServiceProvider.GetRequiredService<FinancialPostingService>();
                var request = new InvoiceRequest(Guid.NewGuid(), customer, f.Clock.GetUtcNow().UtcDateTime, [new(product.Id, 1, null, null)], "Cash", 1, "Amount", "0", "", null, null);
                var preview = await posting.PreviewAsync(request, default);
                invoiceId = long.Parse((await posting.InvoiceAsync(request with { QuoteHash = preview.QuoteHash }, f.AdminId, default)).Id);
                if (installment)
                {
                    var first = new DateTime(2026, 12, 30, 20, 30, 0, DateTimeKind.Utc);
                    await scope.ServiceProvider.GetRequiredService<InstallmentService>().CreateAsync(new(Guid.NewGuid(), customer, invoiceId, "Weekly", 2, first, "Synthetic schedule"), f.AdminId, default);
                    dueId = await db.InstallmentDues.OrderBy(d => d.Number).Select(d => d.Id).FirstAsync();
                }
            }
            var p = await Create(f, installment ? new(Guid.NewGuid(), "Installment", "999999", null, dueId) : new(Guid.NewGuid(), "Invoice", "999999", invoiceId, null));
            Assert.Equal(installment ? 500 : 1000, p.Amount);
            await Check(f, p.Id);
            using var verify = f.Services.CreateScope(); var data = verify.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal(p.Amount, await data.PaymentAllocations.SumAsync(a => a.Amount));
            if (installment) Assert.Equal(p.Amount, await data.InstallmentPaymentAllocations.SumAsync(a => a.Amount));
        }
    }

    [Fact]
    public async Task Received_money_is_preserved_if_manual_payment_changes_debt_while_gateway_is_open()
    {
        var (f, _, customer) = await Setup(); using (f)
        {
            var p = await Create(f, Request(amount: "10000"));
            using (var scope = f.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().PaymentAsync(new(Guid.NewGuid(), customer, f.Clock.GetUtcNow().UtcDateTime, "10000", null, "Cash", "", "", null), f.AdminId, default);
            await Check(f, p.Id);
            using var verify = f.Services.CreateScope();
            Assert.Equal(10000, (await verify.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.SingleAsync()).Balance);
        }
    }

    private static async Task<HttpClient> CustomerClient(AuthenticationFactory f)
    {
        var client = f.NewClient(); await Post(client, "/api/auth/login", new { userName = "customer", password = AuthenticationFactory.Password, captcha = new { token = "valid" } }); return client;
    }
    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object value)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await client.SendAsync(request);
    }
    [Fact]
    public async Task Callback_does_not_require_cookie_but_forgery_cannot_post_and_customer_cannot_read_other_attempts()
    {
        var (f, _, _) = await Setup(); using (f)
        {
            using var anonymous = f.NewClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/my/online-payments")).StatusCode);
            using var customer = await CustomerClient(f);
            Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync("/api/my/online-payments/" + Guid.NewGuid())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/finance/online-payments")).StatusCode);
            var response = await anonymous.PostAsync("/payments/payping/callback", new FormUrlEncodedContent(new Dictionary<string, string> { ["data"] = JsonSerializer.Serialize(new { clientRefId = Guid.NewGuid(), paymentCode = "forged", paymentRefId = 99 }) }));
            Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
            using var scope = f.Services.CreateScope();
            Assert.False(await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().FinancialDocuments.AnyAsync(d => d.Kind == FinancialDocumentKind.Payment));
        }
    }
}
