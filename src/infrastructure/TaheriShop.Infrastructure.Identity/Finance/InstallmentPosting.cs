using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Finance;

namespace TaheriShop.Infrastructure.Identity.Finance;

public sealed partial class FinancialPostingService
{
    private async Task ValidatePlanPaymentAsync(PaymentRequest r, CancellationToken ct)
    {
        if (!r.InstallmentPlanId.HasValue)
        {
            if (r.InstallmentDueId.HasValue) throw new FinancialProblem("InvalidInstallmentPlan");
            // Every receipt against an active plan needs an explicit allocation choice.
            if (await db.InstallmentPlans.AnyAsync(p => p.CustomerId == r.CustomerId &&
                !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id) && (!p.InvoiceId.HasValue || p.InvoiceId == r.InvoiceId), ct))
                throw new FinancialProblem("InstallmentAllocationRequired");
            return;
        }
        var plan = await db.InstallmentPlans.SingleOrDefaultAsync(p => p.Id == r.InstallmentPlanId && p.CustomerId == r.CustomerId && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id), ct)
            ?? throw new FinancialProblem("InstallmentPlanNotFound", 404);
        if (plan.InvoiceId != r.InvoiceId) throw new FinancialProblem("InstallmentInvoiceMismatch");
        if (r.InstallmentDueId.HasValue && !await db.InstallmentDues.AnyAsync(d => d.Id == r.InstallmentDueId && d.PlanId == plan.Id, ct))
            throw new FinancialProblem("InstallmentPlanNotFound", 404);
    }

    private async Task AllocateInstallmentsAsync(PaymentRequest r, FinancialDocument payment, CancellationToken ct)
    {
        if (!r.InstallmentPlanId.HasValue) return;
        var dues = await db.InstallmentDues.Where(d => d.PlanId == r.InstallmentPlanId && (!r.InstallmentDueId.HasValue || d.Id == r.InstallmentDueId))
            .OrderBy(d => d.DueAtUtc).ThenBy(d => d.Number).ToArrayAsync(ct);
        var ids = dues.Select(d => d.Id).ToArray();
        var previous = await db.InstallmentPaymentAllocations.Where(a => ids.Contains(a.DueId) && !db.FinancialDocuments.Any(d => d.ReversesDocumentId == a.PaymentId)).ToArrayAsync(ct);
        var remaining = payment.SignedAmount;
        foreach (var due in dues)
        {
            var amount = Math.Min(remaining, Math.Max(0, due.Amount - previous.Where(a => a.DueId == due.Id).Sum(a => a.Amount)));
            if (amount > 0) db.InstallmentPaymentAllocations.Add(new() { DueId = due.Id, PaymentId = payment.Id, Amount = amount });
            remaining -= amount;
        }
    }

    private async Task StopPlansAfterChangeAsync(long customerId, long? invoiceId, Guid actor, string reason, CancellationToken ct)
    {
        var plans = await db.InstallmentPlans.Where(p => p.CustomerId == customerId &&
            !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id) &&
            (!invoiceId.HasValue || !p.InvoiceId.HasValue || p.InvoiceId == invoiceId)).ToArrayAsync(ct);
        foreach (var plan in plans)
        {
            db.SecurityAudit.Add(new() { ActorId = actor, Action = "InstallmentPlanCancelled", CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Details = System.Text.Json.JsonSerializer.Serialize(new { planId = plan.Id, reason }) });
            db.InstallmentPlanCancellations.Add(new() { PlanId = plan.Id, ActorId = actor, CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Reason = reason.Length > 1000 ? reason[..1000] : reason });
        }
    }
}
