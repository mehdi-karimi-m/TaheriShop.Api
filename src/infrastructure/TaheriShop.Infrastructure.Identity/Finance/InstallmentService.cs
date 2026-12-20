using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain.Catalog;
using TaheriShop.Domain.Finance;
using TaheriShop.Domain.Installments;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Finance;

public sealed class InstallmentService(IdentityDataContext db, TimeProvider clock, FinancialPostingService posting)
{
    public async Task<Guid> CreateAsync(InstallmentPlanRequest r, Guid actor, CancellationToken ct)
    {
        if (r.Period is not ("Weekly" or "Monthly")) throw new FinancialProblem("InvalidInstallmentPlan");
        if (r.FirstDueAtUtc.Kind != DateTimeKind.Utc) throw new FinancialProblem("InvalidInstallmentPlan");
        var firstLocal = TimeZoneInfo.ConvertTimeFromUtc(r.FirstDueAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
        var calendar = new PersianCalendar();
        var firstYear = calendar.GetYear(firstLocal); var firstMonth = calendar.GetMonth(firstLocal); var firstDay = calendar.GetDayOfMonth(firstLocal);
        if (r.OperationId == Guid.Empty || string.IsNullOrWhiteSpace(r.Reason)) throw new FinancialProblem("InvalidInstallmentPlan");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var existing = await db.InstallmentPlans.Include(p => p.Dues).SingleOrDefaultAsync(p => p.Id == r.OperationId, ct);
        if (existing is not null)
        {
            if (existing.ActorId != actor || existing.CustomerId != r.CustomerId || existing.InvoiceId != r.InvoiceId || existing.Period != r.Period || existing.Reason != r.Reason || existing.Dues.Count != r.Count)
                throw new FinancialProblem("OperationIdConflict", 409);
            var first = existing.Dues.OrderBy(d => d.Number).First();
            if (first.DueAtUtc != r.FirstDueAtUtc) throw new FinancialProblem("OperationIdConflict", 409);
            return existing.Id;
        }
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.CustomerId == r.CustomerId, ct) ?? throw new FinancialProblem("CustomerNotFound", 404);
        var active = await db.InstallmentPlans.Where(p => p.CustomerId == r.CustomerId && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)).ToArrayAsync(ct);
        if (active.Any(p => !p.InvoiceId.HasValue || !r.InvoiceId.HasValue || p.InvoiceId == r.InvoiceId)) throw new FinancialProblem("InstallmentPlanOverlap", 409);
        decimal principal;
        if (r.InvoiceId.HasValue)
        {
            var invoice = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.Id == r.InvoiceId && d.CustomerId == r.CustomerId && d.Kind == FinancialDocumentKind.Invoice && !db.FinancialDocuments.Any(x => x.ReversesDocumentId == d.Id), ct)
                ?? throw new FinancialProblem("InvoiceNotFound", 404);
            var allocated = await db.PaymentAllocations.Where(a => a.InvoiceDocumentId == invoice.Id && !db.AllocationReleases.Any(x => x.AllocationId == a.Id)).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
            principal = Math.Max(0, -invoice.SignedAmount - await posting.ReturnedTotalAsync(invoice.Id, ct) - allocated);
        }
        else principal = Math.Max(0, -account.Balance);
        if (principal <= 0) throw new FinancialProblem("NoDebtToSchedule");
        var settings = await db.CatalogPricingSettings.SingleAsync(s => s.Id == 1, ct);
        if (!Enum.TryParse<InstallmentPeriod>(r.Period, out var period) || !Enum.IsDefined(period)) throw new FinancialProblem("InvalidInstallmentPlan");
        var maximum = period == InstallmentPeriod.Weekly ? settings.MaximumWeeks : settings.MaximumMonths;
        if (r.Count < 1 || r.Count > maximum) throw new FinancialProblem("InvalidInstallmentCount");
        var rows = InstallmentSchedule.Generate(principal, period, r.Count, maximum, firstYear, firstMonth, firstDay);
        if (rows[0].DueAtUtc != r.FirstDueAtUtc) throw new FinancialProblem("InvalidInstallmentPlan");
        var plan = new InstallmentPlan { Id = r.OperationId, CustomerId = r.CustomerId, InvoiceId = r.InvoiceId, Principal = principal, Period = r.Period, ActorId = actor, CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Reason = r.Reason };
        plan.Dues = rows.Select(d => new InstallmentDue { Id = Guid.NewGuid(), PlanId = plan.Id, Number = d.Number, Amount = d.Amount, DueAtUtc = d.DueAtUtc }).ToList();
        db.InstallmentPlans.Add(plan);
        Audit(actor, "InstallmentPlanCreated", plan.Id, r.Reason);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return plan.Id;
    }

    public async Task CancelAsync(Guid id, string reason, Guid actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new FinancialProblem("InvalidInstallmentPlan");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.InstallmentPlans.AnyAsync(p => p.Id == id, ct)) throw new FinancialProblem("InstallmentPlanNotFound", 404);
        if (await db.InstallmentPlanCancellations.AnyAsync(p => p.PlanId == id, ct)) return;
        db.InstallmentPlanCancellations.Add(new() { PlanId = id, ActorId = actor, CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Reason = reason });
        Audit(actor, "InstallmentPlanCancelled", id, reason);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<object> ListAsync(long customerId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var plans = await db.InstallmentPlans.AsNoTracking().Include(p => p.Dues).Where(p => p.CustomerId == customerId).OrderByDescending(p => p.CreatedAtUtc).ToArrayAsync(ct);
        var ids = plans.Select(p => p.Id).ToArray();
        var cancellations = await db.InstallmentPlanCancellations.AsNoTracking().Where(p => ids.Contains(p.PlanId)).ToDictionaryAsync(p => p.PlanId, ct);
        var dueIds = plans.SelectMany(p => p.Dues).Select(d => d.Id).ToArray();
        var allocations = await db.InstallmentPaymentAllocations.AsNoTracking().Where(a => dueIds.Contains(a.DueId)).ToArrayAsync(ct);
        var paymentIds = allocations.Select(a => a.PaymentId).Distinct().ToArray();
        var reversedPayments = (await db.FinancialDocuments.Where(d => d.ReversesDocumentId.HasValue && paymentIds.Contains(d.ReversesDocumentId.Value)).Select(d => d.ReversesDocumentId!.Value).ToArrayAsync(ct)).ToHashSet();
        return plans.Select(p => new
        {
            p.Id,
            customerId = p.CustomerId.ToString(),
            invoiceId = p.InvoiceId?.ToString(),
            p.Period,
            principal = FinancialPostingService.Money(p.Principal),
            p.CreatedAtUtc,
            p.Reason,
            cancelled = cancellations.ContainsKey(p.Id),
            cancellationReason = cancellations.GetValueOrDefault(p.Id)?.Reason,
            dues = p.Dues.OrderBy(d => d.Number).Select(d =>
            {
                var paid = allocations.Where(a => a.DueId == d.Id && !reversedPayments.Contains(a.PaymentId)).Sum(a => a.Amount);
                return new { d.Id, d.Number, d.DueAtUtc, amount = FinancialPostingService.Money(d.Amount), paid = FinancialPostingService.Money(paid), remaining = FinancialPostingService.Money(d.Amount - paid), overdue = !cancellations.ContainsKey(p.Id) && paid < d.Amount && TimeZoneInfo.ConvertTimeFromUtc(d.DueAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).Date < TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).Date, payments = allocations.Where(a => a.DueId == d.Id).Select(a => new { documentId = a.PaymentId.ToString(), amount = FinancialPostingService.Money(a.Amount), reversed = reversedPayments.Contains(a.PaymentId) }) };
            })
        }).ToArray();
    }
    private void Audit(Guid actor, string action, Guid planId, string reason) => db.SecurityAudit.Add(new() { ActorId = actor, Action = action, CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Details = System.Text.Json.JsonSerializer.Serialize(new { planId, reason }) });
}
