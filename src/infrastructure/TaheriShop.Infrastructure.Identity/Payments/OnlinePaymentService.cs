using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Application.Contract.Payments;
using TaheriShop.Domain.Finance;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Payments;

public sealed record OnlinePaymentRequest(Guid OperationId, [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MaxLength(20)] string Target, [System.ComponentModel.DataAnnotations.MaxLength(20)] string? Amount, long? InvoiceId, Guid? DueId);
public sealed class OnlinePaymentService(IdentityDataContext db, FinancialPostingService posting, IPaymentGateway gateway,
    IOptions<OnlinePaymentOptions> settings, TimeProvider clock)
{
    public bool Enabled => settings.Value.Enabled;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    public async Task<OnlinePayment> CreateAsync(Guid actor, OnlinePaymentRequest r, CancellationToken ct)
    {
        if (!Enabled) throw new FinancialProblem("OnlinePaymentsDisabled", 409);
        if (r.OperationId == Guid.Empty || r.Target is not ("Account" or "Invoice" or "Installment")) throw new FinancialProblem("InvalidOnlinePayment");
        var owner = await db.Customers.SingleOrDefaultAsync(c => c.UserId == actor, ct) ?? throw new FinancialProblem("CustomerNotFound", 404);
        var replay = await db.OnlinePayments.SingleOrDefaultAsync(p => p.Id == r.OperationId, ct);
        if (replay is not null)
        {
            if (replay.ActorId != actor || replay.Target != r.Target || replay.InvoiceId != r.InvoiceId && r.Target == "Invoice" || replay.DueId != r.DueId || r.Target == "Account" && FinancialPostingService.Amount(r.Amount ?? "") != replay.Amount)
                throw new FinancialProblem("OperationIdConflict", 409);
            return replay;
        }
        if (await db.FinancialDocuments.AnyAsync(d => d.OperationId == r.OperationId, ct) || await db.CardTransferReceipts.AnyAsync(p => p.Id == r.OperationId, ct)) throw new FinancialProblem("OperationIdConflict", 409);
        OnlinePayment payment;
        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            if (await db.OnlinePayments.AnyAsync(p => p.ActiveCustomerId == owner.Id, ct)) throw new FinancialProblem("OnlinePaymentPending", 409);
            var account = await db.Accounts.SingleAsync(a => a.CustomerId == owner.Id, ct);
            var debt = Math.Max(0, -account.Balance); decimal amount;
            long? invoiceId = null; Guid? planId = null;
            if (r.Target == "Account")
            {
                if (r.InvoiceId.HasValue || r.DueId.HasValue) throw new FinancialProblem("InvalidOnlinePayment");
                amount = FinancialPostingService.Amount(r.Amount ?? "");
                planId = await db.InstallmentPlans.Where(p => p.CustomerId == owner.Id && p.InvoiceId == null && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
            }
            else if (r.Target == "Invoice")
            {
                if (!r.InvoiceId.HasValue || r.DueId.HasValue) throw new FinancialProblem("InvalidOnlinePayment");
                var invoice = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.Id == r.InvoiceId && d.CustomerId == owner.Id && d.Kind == FinancialDocumentKind.Invoice && !db.FinancialDocuments.Any(x => x.ReversesDocumentId == d.Id), ct)
                    ?? throw new FinancialProblem("InvoiceNotFound", 404);
                invoiceId = invoice.Id;
                var allocated = await db.PaymentAllocations.Where(a => a.InvoiceDocumentId == invoice.Id && !db.AllocationReleases.Any(x => x.AllocationId == a.Id)).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
                amount = Math.Max(0, -invoice.SignedAmount - await posting.ReturnedTotalAsync(invoice.Id, ct) - allocated);
                planId = await db.InstallmentPlans.Where(p => p.CustomerId == owner.Id && p.InvoiceId == invoice.Id && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
            }
            else
            {
                if (!r.DueId.HasValue || r.InvoiceId.HasValue) throw new FinancialProblem("InvalidOnlinePayment");
                var due = await (from d in db.InstallmentDues
                                 join p in db.InstallmentPlans on d.PlanId equals p.Id
                                 where d.Id == r.DueId && p.CustomerId == owner.Id && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)
                                 select new { d.Amount, p.InvoiceId, PlanId = p.Id }).SingleOrDefaultAsync(ct);
                if (due is null) throw new FinancialProblem("InstallmentPlanNotFound", 404);
                invoiceId = due.InvoiceId; planId = due.PlanId;
                var paid = await db.InstallmentPaymentAllocations.Where(a => a.DueId == r.DueId && !db.FinancialDocuments.Any(x => x.ReversesDocumentId == a.PaymentId)).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
                amount = Math.Max(0, due.Amount - paid);
            }
            if (amount <= 0 || amount > debt || amount != decimal.Truncate(amount) || amount > int.MaxValue) throw new FinancialProblem("OnlineAmountOutsideDebt");
            if (settings.Value.AmountUnit == "Toman" && amount % 10 != 0) throw new FinancialProblem("GatewayAmountNotRepresentable");
            payment = new() { Id = r.OperationId, CustomerId = owner.Id, ActorId = actor, ActiveCustomerId = owner.Id, Target = r.Target, Amount = (int)amount, InvoiceId = invoiceId, PlanId = planId, DueId = r.DueId, CreatedAtUtc = Now };
            db.OnlinePayments.Add(payment);
            db.SecurityAudit.Add(new()
            {
                ActorId = actor,
                Action = "OnlinePaymentRequested",
                CreatedAtUtc = Now,
                Details = System.Text.Json.JsonSerializer.Serialize(new { payment.Id, payment.CustomerId, payment.Amount, payment.Target })
            }); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        // Never repeat an uncertain create call: the durable operation remains available for reconciliation.
        try
        {
            var created = await gateway.CreateAsync(payment.Id, payment.Amount, settings.Value.PublicBaseUrl.TrimEnd('/') + "/payments/payping/callback", ct);
            payment.Code = created.Code;
            if (created.Amount != payment.Amount || created.PayerFee != 0 || created.GatewayAmount != payment.Amount)
            { payment.Status = "NeedsReview"; payment.LastError = "GatewayAmountMismatch"; }
            else payment.Status = "Pending";
            await db.SaveChangesAsync(ct);
        }
        catch (GatewayRejectedException)
        { payment.Status = "Failed"; payment.ActiveCustomerId = null; payment.LastError = "GatewayRequestRejected"; await db.SaveChangesAsync(CancellationToken.None); }
        catch (GatewayUnavailableException)
        { payment.Status = "NeedsReview"; payment.LastError = "CreateOutcomeUnknown"; await db.SaveChangesAsync(CancellationToken.None); }
        return payment;
    }

    public async Task CheckAsync(Guid id, string? callbackCode, long? callbackReference, CancellationToken ct)
    {
        var p = await db.OnlinePayments.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null || p.Status == "Completed") return;
        callbackCode = string.IsNullOrWhiteSpace(callbackCode) ? null : callbackCode.Trim();
        var code = p.Code ?? callbackCode;
        if (p.Code is not null && callbackCode is not null && p.Code != callbackCode) throw new FinancialProblem("GatewayVerificationMismatch", 409);
        if (string.IsNullOrWhiteSpace(code) || code.Length > 100) return;
        p.CheckedAtUtc = Now; await db.SaveChangesAsync(ct);
        // Callback fields are untrusted; confirmation and reconciliation always use the authenticated gateway API.
        var report = await gateway.ReportAsync(code, ct);
        if (report.Code != code || report.ClientReference != p.Id.ToString() || report.Amount != p.Amount) throw new FinancialProblem("GatewayVerificationMismatch", 409);
        p.CheckedAtUtc = Now;
        if (p.Code is null) { p.Code = code; p.Status = "Pending"; await db.SaveChangesAsync(ct); }
        if (report.Status is 10 or 30)
        {
            p.Status = "Failed"; p.ActiveCustomerId = null; p.LastError = "GatewayReportedFailed";
            await db.SaveChangesAsync(ct); return;
        }
        var reference = report.Reference ?? callbackReference;
        if (!reference.HasValue || reference <= 0) { await db.SaveChangesAsync(ct); return; }
        var verified = await gateway.VerifyAsync(code, reference.Value, p.Amount, ct);
        if (verified is null) { p.LastError = "VerificationPending"; await db.SaveChangesAsync(ct); return; }
        if (verified.Code != code || verified.ClientReference != p.Id.ToString() || verified.Reference != reference || verified.Amount != p.Amount || verified.PayerFee != 0 || verified.GatewayAmount != p.Amount)
            throw new FinancialProblem("GatewayVerificationMismatch", 409);
        p.Code = code; p.Reference = reference; p.BusinessFee = verified.BusinessFee; p.Vat = verified.Vat; p.VerifiedAtUtc ??= Now;
        var invoice = p.InvoiceId;
        var plan = p.PlanId;
        if (invoice.HasValue && await db.FinancialDocuments.AnyAsync(d => d.ReversesDocumentId == invoice, ct)) { invoice = null; plan = null; }
        if (plan.HasValue && await db.InstallmentPlanCancellations.AnyAsync(c => c.PlanId == plan, ct)) plan = null;
        var request = new PaymentRequest(p.Id, p.CustomerId, p.VerifiedAtUtc.Value, p.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture), invoice,
            "PayPing", reference.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "پرداخت آنلاین پی‌پینگ", null, plan, plan.HasValue ? p.DueId : null);
        await posting.PaymentAsync(request, p.ActorId, ct, confirmedFunds: true, onPosted: doc =>
        { p.Status = "Completed"; p.DocumentId = doc.Id; p.ActiveCustomerId = null; p.LastError = null; });
    }

    public async Task CancelAsync(OnlinePayment p, CancellationToken ct)
    {
        if (p.Status == "Completed" || p.Code is null) throw new FinancialProblem("OnlinePaymentNeedsReview", 409);
        if (!await gateway.CancelAsync(p.Code, p.Amount, ct)) throw new FinancialProblem("OnlinePaymentPending", 409);
        p.Status = "Failed"; p.ActiveCustomerId = null; p.LastError = "CancelledAtGateway";
        await db.SaveChangesAsync(ct);
    }

    public async Task<object> ViewAsync(OnlinePayment p, CancellationToken ct) => new
    {
        p.Id,
        p.Target,
        p.Status,
        amount = p.Amount.ToString(),
        invoiceId = p.InvoiceId?.ToString(),
        p.DueId,
        p.CreatedAtUtc,
        p.VerifiedAtUtc,
        documentId = p.DocumentId?.ToString(),
        reference = p.Reference?.ToString(),
        p.LastError,
        paymentUrl = p.Status == "Pending" && p.Code is not null && Enabled ? "https://api.payping.ir/v3/pay/start/" + Uri.EscapeDataString(p.Code) : null,
        customerId = p.CustomerId.ToString(),
        customerName = await (from c in db.Customers join u in db.Users on c.UserId equals u.Id where c.Id == p.CustomerId select u.FirstName + " " + u.LastName).SingleAsync(ct)
    };
}
