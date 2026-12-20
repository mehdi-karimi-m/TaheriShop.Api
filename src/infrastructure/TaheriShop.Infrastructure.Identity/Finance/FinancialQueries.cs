using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Finance;

public sealed class FinancialQueries(IdentityDataContext db, FinancialPostingService posting)
{
    public async Task<object> ListAsync(long customerId, int page, string? kind, DateTime? from, DateTime? until, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var query = db.FinancialDocuments.AsNoTracking().Where(d => d.CustomerId == customerId);
        if (kind is not null) { if (!Enum.TryParse<FinancialDocumentKind>(kind, out var type) || !Enum.IsDefined(type)) throw new FinancialProblem("InvalidDocumentFilter"); query = query.Where(d => d.Kind == type); }
        if (from.HasValue) query = query.Where(d => d.OccurredAtUtc >= from);
        if (until.HasValue) query = query.Where(d => d.OccurredAtUtc < until);
        var count = await query.CountAsync(ct); var docs = await query.OrderByDescending(d => d.Id).Skip((page - 1) * 25).Take(25).ToArrayAsync(ct);
        var ids = docs.Select(d => d.Id).ToArray();
        var reversals = await db.FinancialDocuments.AsNoTracking().Where(d => d.ReversesDocumentId.HasValue && ids.Contains(d.ReversesDocumentId.Value)).ToDictionaryAsync(d => d.ReversesDocumentId!.Value, d => d.Id, ct);
        return new
        {
            page,
            pageSize = 25,
            totalCount = count,
            items = docs.Select(d => new
            {
                id = d.Id.ToString(),
                kind = d.Kind.ToString(),
                amount = FinancialPostingService.Money(d.SignedAmount),
                d.OccurredAtUtc,
                d.RecordedAtUtc,
                d.Reason,
                reversedById = reversals.TryGetValue(d.Id, out var reverse) ? reverse.ToString() : null
            })
        };
    }
    public async Task<object?> DetailAsync(long id, long? ownerCustomerId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var d = await db.FinancialDocuments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && (!ownerCustomerId.HasValue || d.CustomerId == ownerCustomerId), ct);
        if (d is null) return null;
        var reverse = await db.FinancialDocuments.AsNoTracking().Where(x => x.ReversesDocumentId == id).Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
        var replacement = await db.FinancialDocuments.AsNoTracking().Where(x => x.ReplacesDocumentId == id).Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);
        var allocations = await db.PaymentAllocations.AsNoTracking().Where(a => a.InvoiceDocumentId == id || a.PaymentDocumentId == id).ToArrayAsync(ct);
        var allocationIds = allocations.Select(a => a.Id).ToArray();
        var releases = await db.AllocationReleases.AsNoTracking().Where(r => allocationIds.Contains(r.AllocationId)).ToDictionaryAsync(r => r.AllocationId, r => r.ReversalDocumentId, ct);
        var activeTotal = allocations.Where(a => !releases.ContainsKey(a.Id)).Sum(a => a.Amount);
        var balance = await db.AccountTransactions.AsNoTracking().Where(t => EF.Property<long>(t, "AccountId") == d.AccountId && t.Id == d.TransactionId).Select(t => t.BalanceAfter).SingleAsync(ct);
        var returned = d.Kind == FinancialDocumentKind.Invoice ? await posting.ReturnedTotalAsync(d.Id, ct) : 0;
        return new
        {
            returned = FinancialPostingService.Money(returned),
            id = d.Id.ToString(),
            customerId = d.CustomerId.ToString(),
            kind = d.Kind.ToString(),
            amount = FinancialPostingService.Money(d.SignedAmount),
            d.OccurredAtUtc,
            d.RecordedAtUtc,
            d.ActorId,
            d.Reason,
            d.TransactionId,
            balanceAfter = FinancialPostingService.Money(balance),
            reversedById = reverse?.ToString(),
            replacesDocumentId = d.ReplacesDocumentId?.ToString(),
            reversesDocumentId = d.ReversesDocumentId?.ToString(),
            replacedById = replacement?.ToString(),
            snapshot = JsonSerializer.Deserialize<JsonElement>(d.SnapshotJson),
            invoiceOutstanding = d.Kind == FinancialDocumentKind.Invoice ? FinancialPostingService.Money(reverse.HasValue ? 0 : Math.Max(0, -d.SignedAmount - returned - activeTotal)) : null,
            paymentUnallocated = d.Kind == FinancialDocumentKind.Payment ? FinancialPostingService.Money(reverse.HasValue ? 0 : d.SignedAmount - activeTotal) : null,
            allocations = allocations.Select(a => new { a.Id, invoiceId = a.InvoiceDocumentId.ToString(), paymentId = a.PaymentDocumentId.ToString(), amount = FinancialPostingService.Money(a.Amount), releasedById = releases.TryGetValue(a.Id, out var release) ? release.ToString() : null })
        };
    }
    public async Task<object> OpenInvoicesAsync(long customerId, int page, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var query = db.FinancialDocuments.AsNoTracking().Where(d => d.CustomerId == customerId && d.Kind == FinancialDocumentKind.Invoice && !db.FinancialDocuments.Any(r => r.ReversesDocumentId == d.Id));
        var count = await query.CountAsync(ct); var docs = await query.OrderByDescending(d => d.Id).Skip((page - 1) * 25).Take(25).ToArrayAsync(ct);
        var ids = docs.Select(d => d.Id).ToArray();
        var allocations = await db.PaymentAllocations.AsNoTracking().Where(a => ids.Contains(a.InvoiceDocumentId) && !db.AllocationReleases.Any(r => r.AllocationId == a.Id)).ToArrayAsync(ct);
        var returned = new Dictionary<long, decimal>();
        foreach (var doc in docs) returned[doc.Id] = await posting.ReturnedTotalAsync(doc.Id, ct);
        return new
        {
            page,
            pageSize = 25,
            totalCount = count,
            items = docs.Select(d => new
            {
                id = d.Id.ToString(),
                d.OccurredAtUtc,
                total = FinancialPostingService.Money(-d.SignedAmount),
                outstanding = FinancialPostingService.Money(Math.Max(0, -d.SignedAmount - returned[d.Id] - allocations.Where(a => a.InvoiceDocumentId == d.Id).Sum(a => a.Amount)))
            })
        };
    }
}
