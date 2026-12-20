using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed partial class FinancialPostingTests
{
    private static DateTime FirstDue(int year, int month, int day) => TimeZoneInfo.ConvertTimeToUtc(
        new System.Globalization.PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
    [Fact]
    public async Task Partial_returns_credit_original_discounted_price_release_excess_and_are_idempotent()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var invoice = long.Parse(await PostInvoice(admin, Invoice(f, c, p) with { DiscountValue = "60", Reason = "Synthetic discount" }));
            // Two units at 280, less 60 discount => net 250 per unit.
            var pay = await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "600", invoice, "Synthetic", "", "", null)));
            var r = new ReturnRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, invoice, [new(0, 1)], "Synthetic return");
            var first = await Json(await Send(admin, "/api/finance/returns", r)); Assert.Equal(350, await Balance(f));
            var retry = await Json(await Send(admin, "/api/finance/returns", r)); Assert.True(retry.GetProperty("replayed").GetBoolean());
            Assert.Equal(first.GetProperty("id").GetString(), retry.GetProperty("id").GetString());
            var receipt = await Json(await admin.GetAsync($"/api/finance/documents/{pay.GetProperty("id").GetString()}"));
            Assert.Equal("350", receipt.GetProperty("paymentUnallocated").GetString()); Assert.Equal(2, receipt.GetProperty("allocations").GetArrayLength());
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/returns", r with { OperationId = Guid.NewGuid(), Lines = [new(0, 2)] })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/reversals", new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, invoice, "Cannot double credit"))).StatusCode);
            var detail = await Json(await admin.GetAsync($"/api/finance/documents/{invoice}")); Assert.Equal("250", detail.GetProperty("returned").GetString()); Assert.Equal("0", detail.GetProperty("invoiceOutstanding").GetString());
        }
    }

    [Fact]
    public async Task Plans_do_not_post_debt_and_payment_allocates_oldest_or_selected_due()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var invoice = long.Parse(await PostInvoice(admin, Invoice(f, c, p)));
            var r = new InstallmentPlanRequest(Guid.NewGuid(), c, invoice, "Monthly", 3, FirstDue(1405, 6, 31), "Synthetic plan");
            await Json(await Send(admin, "/api/finance/installment-plans", r)); Assert.Equal(-560, await Balance(f));
            await Json(await Send(admin, "/api/finance/installment-plans", r));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/installment-plans", r with { OperationId = Guid.NewGuid(), InvoiceId = null })).StatusCode);
            var missing = new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "200", invoice, "Synthetic", "", "", null);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/payments", missing)).StatusCode);
            await Json(await Send(admin, "/api/finance/payments", missing with { InstallmentPlanId = r.OperationId }));
            var list = await Json(await admin.GetAsync($"/api/finance/customers/{c}/installment-plans"));
            var dues = list[0].GetProperty("dues"); Assert.Equal("186", dues[0].GetProperty("paid").GetString()); Assert.Equal("14", dues[1].GetProperty("paid").GetString());
            await Json(await Send(admin, "/api/finance/payments", missing with { OperationId = Guid.NewGuid(), Amount = "30", InstallmentPlanId = r.OperationId, InstallmentDueId = dues[2].GetProperty("id").GetGuid() }));
            list = await Json(await admin.GetAsync($"/api/finance/customers/{c}/installment-plans")); Assert.Equal("30", list[0].GetProperty("dues")[2].GetProperty("paid").GetString());
            Assert.Equal(-330, await Balance(f));
        }
    }

    [Fact]
    public async Task Return_stops_plan_preserves_payment_history_and_reversal_restores_payment_availability()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var invoice = long.Parse(await PostInvoice(admin, Invoice(f, c, p)));
            var plan = new InstallmentPlanRequest(Guid.NewGuid(), c, invoice, "Weekly", 2, FirstDue(1405, 12, 25), "Synthetic plan");
            await Json(await Send(admin, "/api/finance/installment-plans", plan));
            var payment = await Json(await Send(admin, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "100", invoice, "Synthetic", "", "", null, plan.OperationId)));
            await Json(await Send(admin, "/api/finance/returns", new ReturnRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, invoice, [new(0, 1)], "Synthetic return")));
            var list = await Json(await admin.GetAsync($"/api/finance/customers/{c}/installment-plans")); Assert.True(list[0].GetProperty("cancelled").GetBoolean()); Assert.Equal("100", list[0].GetProperty("dues")[0].GetProperty("paid").GetString());
            await Json(await Send(admin, "/api/finance/reversals", new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, long.Parse(payment.GetProperty("id").GetString()!), "Synthetic reversal")));
            list = await Json(await admin.GetAsync($"/api/finance/customers/{c}/installment-plans")); Assert.Equal("0", list[0].GetProperty("dues")[0].GetProperty("paid").GetString());
            Assert.Equal(-280, await Balance(f));
        }
    }

    [Fact]
    public async Task Customer_can_read_only_own_plans_and_operator_requires_explicit_management_permission()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f)) using (var op = await Login(f, "operator")) using (var customer = await Login(f, "customer"))
        {
            await PostInvoice(admin, Invoice(f, c, p));
            var plan = new InstallmentPlanRequest(Guid.NewGuid(), c, null, "Monthly", 2, FirstDue(1405, 1, 1), "Synthetic plan");
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(op, "/api/finance/installment-plans", plan)).StatusCode);
            await Json(await Send(admin, "/api/finance/installment-plans", plan));
            Assert.Equal(1, (await Json(await customer.GetAsync("/api/my/installment-plans"))).GetArrayLength());
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync($"/api/finance/customers/{c}/installment-plans")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(customer, "/api/finance/returns", new ReturnRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, 1, [new(0, 1)], "Forbidden"))).StatusCode);
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            var due = await db.InstallmentDues.FirstAsync(); due.Amount = 1;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Return_reversals_keep_rounding_history_and_invoice_must_wait_for_all_returns()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            var invoice = long.Parse(await PostInvoice(admin, Invoice(f, c, p) with { Lines = [new(p, 3, null, null)], DiscountValue = "40", Reason = "Synthetic discount" }));
            var request = new ReturnRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, invoice, [new(0, 1)], "Synthetic return");
            var first = await Json(await Send(admin, "/api/finance/returns", request));
            var second = await Json(await Send(admin, "/api/finance/returns", request with { OperationId = Guid.NewGuid() }));
            var reverseFirst = new ReversalRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, long.Parse(first.GetProperty("id").GetString()!), "Synthetic reversal");
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/reversals", reverseFirst)).StatusCode);
            await Json(await Send(admin, "/api/finance/reversals", reverseFirst with { OperationId = Guid.NewGuid(), DocumentId = long.Parse(second.GetProperty("id").GetString()!) }));
            await Json(await Send(admin, "/api/finance/reversals", reverseFirst));
            Assert.Equal(-800, await Balance(f));
            await Json(await Send(admin, "/api/finance/reversals", reverseFirst with { OperationId = Guid.NewGuid(), DocumentId = invoice }));
            Assert.Equal(0, await Balance(f));
        }
    }

    [Fact]
    public async Task Plan_count_limits_idempotency_customer_isolation_and_limited_receipt_lookup_are_enforced()
    {
        var (f, c, p) = await Setup(); using (f) using (var admin = await Login(f))
        {
            await PostInvoice(admin, Invoice(f, c, p));
            var plan = new InstallmentPlanRequest(Guid.NewGuid(), c, null, "Monthly", 5, FirstDue(1406, 1, 1), "Synthetic plan");
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/finance/installment-plans", plan)).StatusCode);
            plan = plan with { Count = 2 };
            await Json(await Send(admin, "/api/finance/installment-plans", plan));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, "/api/finance/installment-plans", plan with { Count = int.MaxValue })).StatusCode);
            var other = await Json(await Send(admin, "/api/customers", new { userName = "other-schedule-customer", password = AuthenticationFactory.Password, profile = new { firstName = "Other", lastName = "Synthetic", mobileNumber = "09120000009" } }));
            using var customer = await Login(f, "other-schedule-customer");
            Assert.Equal(0, (await Json(await customer.GetAsync($"/api/my/installment-plans?customerId={c}"))).GetArrayLength());
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); db.PermissionOverrides.Add(new() { UserId = f.OperatorId, Permission = TaheriShop.Application.Contract.Identity.UserPermissions.ViewCustomerAccounts, Granted = false }); await db.SaveChangesAsync();
            }
            using var op = await Login(f, "operator");
            var choices = await Json(await op.GetAsync($"/api/finance/customers/{c}/payment-plans"));
            Assert.False(choices[0].TryGetProperty("principal", out _)); Assert.False(choices[0].GetProperty("dues")[0].TryGetProperty("amount", out _));
            var payment = await Json(await Send(op, "/api/finance/payments", new PaymentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "10", null, "Synthetic", "", "", null, plan.OperationId)));
            Assert.Equal(JsonValueKind.Null, payment.GetProperty("balanceAfter").ValueKind);
            await Json(await Send(admin, "/api/finance/adjustments", new AdjustmentRequest(Guid.NewGuid(), c, f.Clock.GetUtcNow().UtcDateTime, "-5", "Synthetic correction", null)));
            var plans = await Json(await admin.GetAsync($"/api/finance/customers/{c}/installment-plans")); Assert.True(plans[0].GetProperty("cancelled").GetBoolean());
            await Json(await Send(admin, "/api/finance/installment-plans", plan with { OperationId = Guid.NewGuid() }));
        }
    }
}
