using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Domain;
using TaheriShop.Domain.Catalog;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed partial class FinancialPostingTests
{
    private static async Task<(AuthenticationFactory factory, long customer, long product)> Setup()
    {
        var f = new AuthenticationFactory(); await f.InitializeAsync(); using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var p = new Product("Synthetic product", "synthetic", "", "", 100, 10, 60, true, f.Clock.GetUtcNow().UtcDateTime);
        db.Products.Add(p); await db.SaveChangesAsync(); return (f, await db.Customers.Select(c => c.Id).SingleAsync(), p.Id);
    }
    private static InvoiceRequest Invoice(AuthenticationFactory f, long c, long p) => new(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime.AddDays(-1),
        [new(p, 2, null, null)], "Monthly", 3, "Amount", "0", "", null, null);
    private static async Task<HttpClient> Login(AuthenticationFactory f, string name = "admin")
    {
        var c = f.NewClient(); await Json(await Send(c, "/api/auth/login", new { userName = name, password = AuthenticationFactory.Password, captcha = new { token = "test" } })); return c;
    }
    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, object payload)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery"); using var r = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        r.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); return await client.SendAsync(r);
    }
    private static async Task<JsonElement> Json(HttpResponseMessage r)
    { Assert.True(r.IsSuccessStatusCode, $"HTTP {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}"); return (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone(); }
    private static async Task<InvoiceRequest> Quote(HttpClient client, InvoiceRequest request)
    { var preview = await Json(await Send(client, "/api/finance/invoices/preview", request)); return request with { QuoteHash = preview.GetProperty("quoteHash").GetString() }; }
    private static async Task<string> PostInvoice(HttpClient client, InvoiceRequest r) => (await Json(await Send(client, "/api/finance/invoices", await Quote(client, r)))).GetProperty("id").GetString()!;
    private static async Task<decimal> Balance(AuthenticationFactory f)
    { using var scope = f.Services.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.Select(a => a.Balance).SingleAsync(); }

    [Fact]
    public async Task InvoicePaymentAndReversal_are_atomic_and_keep_allocation_history()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var invoice = await PostInvoice(admin, Invoice(f, c, p)); Assert.Equal(-560, await Balance(f));
            var payment = await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "600", long.Parse(invoice), "Synthetic transfer", "ref", "", null)));
            Assert.Equal(40, await Balance(f));
            var original = await Json(await admin.GetAsync($"/api/finance/documents/{invoice}")); Assert.Equal("0", original.GetProperty("invoiceOutstanding").GetString());
            var receipt = await Json(await admin.GetAsync($"/api/finance/documents/{payment.GetProperty("id").GetString()}")); Assert.Equal("40", receipt.GetProperty("paymentUnallocated").GetString());
            await Json(await Send(admin, "/api/finance/reversals", new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, long.Parse(invoice), "Synthetic correction")));
            Assert.Equal(600, await Balance(f));
            receipt = await Json(await admin.GetAsync($"/api/finance/documents/{payment.GetProperty("id").GetString()}")); Assert.Equal("600", receipt.GetProperty("paymentUnallocated").GetString());
            Assert.NotEqual(JsonValueKind.Null, receipt.GetProperty("allocations")[0].GetProperty("releasedById").ValueKind);
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal(3, await db.FinancialDocuments.CountAsync()); Assert.Equal(3, await db.AccountTransactions.CountAsync()); Assert.Equal(1, await db.PaymentAllocations.CountAsync()); Assert.Equal(1, await db.AllocationReleases.CountAsync());
            var account = await db.Accounts.Include(a => a.Transactions).SingleAsync(); Assert.Equal(new decimal[] { -560, 40, 600 }, account.Transactions.OrderBy(t => t.PostingSequence).Select(t => t.BalanceAfter));
        }
    }
    [Fact]
    public async Task Retrying_same_operation_returns_original_result_and_different_payload_conflicts()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var r = await Quote(admin, Invoice(f, c, p)); var first = await Json(await Send(admin, "/api/finance/invoices", r));
            var second = await Json(await Send(admin, "/api/finance/invoices", r)); Assert.Equal(first.GetProperty("id").GetString(), second.GetProperty("id").GetString()); Assert.True(second.GetProperty("replayed").GetBoolean());
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/invoices", r with { Reason = "Changed" })).StatusCode); Assert.Equal(-560, await Balance(f));
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); Assert.Equal(1, await db.FinancialDocuments.CountAsync()); Assert.Equal(1, await db.AccountTransactions.CountAsync());
        }
    }
    [Fact]
    public async Task Changed_quote_is_rejected_without_posting_and_historical_invoice_does_not_change()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var r = await Quote(admin, Invoice(f, c, p));
            using (var scope = f.Services.CreateScope()) { var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var product = await db.Products.SingleAsync(); product.Update("Changed name", product.Slug, "", "", 200, 10, 60, true, f.Clock.GetUtcNow().UtcDateTime); await db.SaveChangesAsync(); }
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/invoices", r)).StatusCode); Assert.Equal(0, await Balance(f));
            var id = await PostInvoice(admin, r); var before = await Json(await admin.GetAsync($"/api/finance/documents/{id}"));
            using (var scope = f.Services.CreateScope()) { var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var product = await db.Products.SingleAsync(); product.Update("Another name", product.Slug, "", "", 900, 10, 60, true, f.Clock.GetUtcNow().UtcDateTime); await db.SaveChangesAsync(); }
            var after = await Json(await admin.GetAsync($"/api/finance/documents/{id}")); Assert.Equal(before.GetProperty("snapshot").ToString(), after.GetProperty("snapshot").ToString()); Assert.Equal(-1120, await Balance(f));
        }
    }
    [Fact]
    public async Task Overrides_and_discounts_require_reason_and_are_snapshotted_exactly()
    {
        var (f, c, p) = await Setup(); using (f) using (var op = await Login(f, "operator"))
        {
            var r = Invoice(f, c, p) with { Lines = [new(p, 3, "200", "20")], DiscountKind = "Percent", DiscountValue = "10" };
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(op, "/api/finance/invoices/preview", r)).StatusCode);
            r = r with { Reason = "Synthetic negotiated price" }; var id = await PostInvoice(op, r);
            var doc = await Json(await op.GetAsync($"/api/finance/documents/{id}")); var inv = doc.GetProperty("snapshot").GetProperty("invoice");
            Assert.Equal("320", inv.GetProperty("lines")[0].GetProperty("unitPrice").GetString()); Assert.Equal("96", inv.GetProperty("discount").GetString()); Assert.Equal("864", inv.GetProperty("total").GetString()); Assert.Equal(-864, await Balance(f));
        }
    }
    [Fact]
    public async Task General_payments_are_not_silently_allocated_and_payment_reversal_restores_invoice_outstanding()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var id = await PostInvoice(admin, Invoice(f, c, p));
            await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "100", null, "Cash", "", "", null)));
            var doc = await Json(await admin.GetAsync($"/api/finance/documents/{id}")); Assert.Equal("560", doc.GetProperty("invoiceOutstanding").GetString());
            var payment = await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "200", long.Parse(id), "Cash", "", "", null)));
            await Json(await Send(admin, "/api/finance/reversals", new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, long.Parse(payment.GetProperty("id").GetString()!), "Wrong payment")));
            doc = await Json(await admin.GetAsync($"/api/finance/documents/{id}")); Assert.Equal("560", doc.GetProperty("invoiceOutstanding").GetString()); Assert.Equal(-460, await Balance(f));
        }
    }
    [Fact]
    public async Task Adjustments_and_linked_replacements_preserve_history_and_need_permission()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f)) using (var op = await Login(f, "operator"))
        {
            var request = new AdjustmentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "-50", "Synthetic adjustment", null);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(op, "/api/finance/adjustments", request)).StatusCode);
            var doc = await Json(await Send(admin, "/api/finance/adjustments", request)); var id = long.Parse(doc.GetProperty("id").GetString()!);
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/adjustments", request with { OperationId = Guid.NewGuid(), ReplacesDocumentId = id })).StatusCode);
            var reversal = new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, id, "Correction"); await Json(await Send(admin, "/api/finance/reversals", reversal));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/reversals", reversal with { OperationId = Guid.NewGuid() })).StatusCode);
            await Json(await Send(admin, "/api/finance/adjustments", request with { OperationId = Guid.NewGuid(), SignedAmount = "-20", ReplacesDocumentId = id })); Assert.Equal(-20, await Balance(f));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/adjustments", request with { OperationId = Guid.NewGuid(), ReplacesDocumentId = id })).StatusCode);
        }
    }
    [Fact]
    public async Task Invalid_amounts_future_dates_and_wrong_customer_allocations_leave_no_partial_posting()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            foreach (var amount in new[] { "0", "-1", "1.5", "100000000000000000000" }) Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, amount, null, "Cash", "", "", null))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/adjustments", new AdjustmentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime.AddDays(1), "5", "Future", null))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "20", 999999, "Cash", "", "", null))).StatusCode);
            Assert.Equal(0, await Balance(f)); using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); Assert.Equal(0, await db.FinancialDocuments.CountAsync()); Assert.Equal(0, await db.AccountTransactions.CountAsync());
        }
    }
    [Fact]
    public async Task Customer_reads_own_documents_but_cannot_post_or_enumerate_other_accounts()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f)) using (var customer = await Login(f, "customer"))
        {
            var id = await PostInvoice(admin, Invoice(f, c, p)); Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/my/documents/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync("/api/my/documents/999999")).StatusCode); Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync($"/api/finance/documents/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(customer, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "20", null, "Cash", "", "", null))).StatusCode);
            Assert.Equal(1, (await Json(await customer.GetAsync("/api/my/documents?customerId=999999"))).GetProperty("totalCount").GetInt32());
        }
    }
    [Fact]
    public async Task Backdated_entries_keep_posting_order_and_posted_history_cannot_be_modified()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            await PostInvoice(admin, Invoice(f, c, p)); await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime.AddDays(-10), "100", null, "Cash", "", "", null)));
            var statement = await Json(await admin.GetAsync($"/api/customers/{c}/statement")); Assert.Equal("Invoice", statement.GetProperty("entries")[0].GetProperty("type").GetString()); Assert.Equal("Payment", statement.GetProperty("entries")[1].GetProperty("type").GetString());
            Assert.NotEqual(JsonValueKind.Null, statement.GetProperty("entries")[0].GetProperty("documentId").ValueKind);
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var doc = await db.FinancialDocuments.FirstAsync(); db.FinancialDocuments.Remove(doc); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
    [Fact]
    public async Task Writer_without_account_view_cannot_receive_balance_and_cross_customer_allocation_is_rejected()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); db.PermissionOverrides.Add(new UserPermissionOverride { UserId = f.OperatorId, Permission = UserPermissions.ViewCustomerAccounts, Granted = false }); await db.SaveChangesAsync();
            }
            using var op = await Login(f, "operator");
            var result = await Json(await Send(op, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "10", null, "Cash", "", "", null)));
            Assert.Equal(JsonValueKind.Null, result.GetProperty("balanceAfter").ValueKind);
            Assert.Equal(HttpStatusCode.Forbidden, (await op.GetAsync($"/api/finance/documents/{result.GetProperty("id").GetString()}")).StatusCode);
            var id = await PostInvoice(admin, Invoice(f, c, p));
            var other = await Json(await Send(admin, "/api/customers", new { userName = "other-finance-customer", password = AuthenticationFactory.Password, profile = new { firstName = "Other", lastName = "Synthetic", mobileNumber = "09120000009" } }));
            var wrongCustomer = long.Parse(other.GetProperty("id").GetString()!);
            Assert.Equal(HttpStatusCode.NotFound, (await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), wrongCustomer, f.Clock.GetUtcNow().UtcDateTime, "5", long.Parse(id), "Cash", "", "", null))).StatusCode);
            using var customer = await Login(f, "other-finance-customer"); Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/my/documents/{id}")).StatusCode);
        }
    }
    [Fact]
    public async Task Overflow_rolls_back_and_source_documents_cannot_be_forged_against_existing_entries()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var account = await db.Accounts.Include(a => a.Transactions).SingleAsync(); account.Deposit(99999999999999999999m, Guid.NewGuid(), f.Clock.GetUtcNow().UtcDateTime); await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "1", null, "Cash", "", "", null))).StatusCode);
            using var check = f.Services.CreateScope(); var db2 = check.ServiceProvider.GetRequiredService<IdentityDataContext>(); Assert.Equal(0, await db2.FinancialDocuments.CountAsync()); Assert.Equal(99999999999999999999m, await Balance(f));
            var a2 = await db2.Accounts.Include(a => a.Transactions).SingleAsync(); db2.FinancialDocuments.Add(new FinancialDocument(Guid.NewGuid(), "hash", c, a2.Id, a2.Transactions.Single().Id, FinancialDocumentKind.Payment, 10, f.Clock.GetUtcNow().UtcDateTime, f.Clock.GetUtcNow().UtcDateTime, f.AdminId, "", "{}"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => db2.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Zero_total_invoice_and_large_integer_payment_preserve_exact_values()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var id = await PostInvoice(admin, Invoice(f, c, p) with { DiscountKind = "Percent", DiscountValue = "100", Reason = "Synthetic full discount" }); Assert.Equal(0, await Balance(f));
            await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "9007199254740993", null, "Cash", "", "", null))); Assert.Equal(9007199254740993m, await Balance(f));
            var detail = await Json(await admin.GetAsync($"/api/finance/documents/{id}")); Assert.Equal("0", detail.GetProperty("snapshot").GetProperty("invoice").GetProperty("total").GetString());
        }
    }
}
