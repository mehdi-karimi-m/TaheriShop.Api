using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Customers;

public sealed class CustomerQueries(IdentityDataContext db)
{
    public static string Money(decimal value) => value.ToString("0.########", CultureInfo.InvariantCulture);
    public static string Status(decimal balance) => balance < 0 ? "Debtor" : balance > 0 ? "Creditor" : "Settled";

    public async Task<object?> SummaryAsync(long customerId, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(entry => entry.CustomerId == customerId, cancellationToken);
        if (account is null) return null;
        return new
        {
            accountId = account.Id.ToString(CultureInfo.InvariantCulture),
            customerId = customerId.ToString(CultureInfo.InvariantCulture),
            currency = "IRR",
            balance = Money(account.Balance),
            openingBalance = Money(account.OpeningBalance),
            status = Status(account.Balance)
        };
    }

    public async Task<object?> StatementAsync(long customerId, int page, DateTime? fromUtc, DateTime? untilUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(entry => entry.CustomerId == customerId, cancellationToken);
        if (account is null) return null;
        var query = db.AccountTransactions.AsNoTracking().Where(entry => EF.Property<long>(entry, "AccountId") == account.Id);
        if (fromUtc.HasValue) query = query.Where(entry => entry.OccurredOn >= fromUtc.Value);
        if (untilUtc.HasValue) query = query.Where(entry => entry.OccurredOn < untilUtc.Value);
        var count = await query.CountAsync(cancellationToken);
        var credits = await query.Where(entry => entry.Amount > 0).SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0;
        var debits = await query.Where(entry => entry.Amount < 0).SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0;
        var entries = await query.OrderBy(entry => entry.PostingSequence).Skip((page - 1) * 50).Take(50).ToArrayAsync(cancellationToken);
        var transactionIds = entries.Select(entry => entry.Id).ToArray();
        var documents = await db.FinancialDocuments.AsNoTracking().Where(d => d.AccountId == account.Id && transactionIds.Contains(d.TransactionId))
            .ToDictionaryAsync(d => d.TransactionId, cancellationToken);
        return new
        {
            accountId = account.Id.ToString(CultureInfo.InvariantCulture),
            customerId = customerId.ToString(CultureInfo.InvariantCulture),
            currency = "IRR",
            openingBalance = Money(account.OpeningBalance),
            balance = Money(account.Balance),
            status = Status(account.Balance),
            totalCredits = Money(credits),
            totalDebits = Money(-debits),
            totalCount = count,
            page,
            pageSize = 50,
            entries = entries.Select(entry => new
            {
                entry.Id,
                documentId = documents.TryGetValue(entry.Id, out var document) ? document.Id.ToString(CultureInfo.InvariantCulture) : null,
                recordedAtUtc = documents.TryGetValue(entry.Id, out var source) ? (DateTime?)source.RecordedAtUtc : null,
                sequence = entry.PostingSequence.ToString(CultureInfo.InvariantCulture),
                type = entry.Type.ToString(),
                amount = Money(entry.Amount),
                balanceAfter = Money(entry.BalanceAfter),
                occurredOn = DateTime.SpecifyKind(entry.OccurredOn, DateTimeKind.Utc),
                entry.ReversesTransactionId,
                entry.Reason
            })
        };
    }

    public static bool ValidRange(int page, DateTime? fromUtc, DateTime? untilUtc) =>
        page is >= 1 and <= 1000000 && (!fromUtc.HasValue || fromUtc.Value.Kind == DateTimeKind.Utc) &&
        (!untilUtc.HasValue || untilUtc.Value.Kind == DateTimeKind.Utc) && (!fromUtc.HasValue || !untilUtc.HasValue || fromUtc < untilUtc);
}
