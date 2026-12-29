using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain;
using TaheriShop.Domain.Catalog;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Finance;

public sealed class FinancialProblem(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
public sealed record PostedDocumentResult(string Id, Guid OperationId, string BalanceAfter, bool Replayed);

public sealed partial class FinancialPostingService(IdentityDataContext db, TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static string Serialize(object value) => JsonSerializer.Serialize(value, JsonOptions);
    public static string Money(decimal n) => n.ToString("0.########", CultureInfo.InvariantCulture);
    public static decimal Amount(string text, bool signed = false)
    {
        if (!Regex.IsMatch(text, signed ? @"^-?[0-9]{1,20}$" : @"^[0-9]{1,20}$") ||
            !decimal.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) throw new FinancialProblem("InvalidRialAmount");
        FinancialDocument.RequireWholeRials(n); return n;
    }
    private static decimal Percentage(string text)
    {
        if (!Regex.IsMatch(text, @"^[0-9]{1,20}(?:\.[0-9]{1,8})?$") || !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) throw new FinancialProblem("InvalidPercentage");
        Product.ValidatePercentage(n); return n;
    }
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private void ValidateDate(DateTime occurred)
    { if (occurred.Kind != DateTimeKind.Utc || occurred > clock.GetUtcNow().UtcDateTime) throw new FinancialProblem("InvalidFinancialDate"); }
    private Task<bool> IsReversed(long id, CancellationToken ct) => db.FinancialDocuments.AnyAsync(d => d.ReversesDocumentId == id, ct);
    private IQueryable<PaymentAllocation> ActiveAllocations => db.PaymentAllocations.Where(a => !db.AllocationReleases.Any(r => r.AllocationId == a.Id));

    public async Task<InvoicePreview> PreviewAsync(InvoiceRequest r, CancellationToken ct)
    {
        ValidateDate(r.OccurredAtUtc);
        if (r.Mode is not ("Cash" or "Weekly" or "Monthly") || r.Count < 1 || r.Mode == "Cash" && r.Count != 1 || r.Lines.Any(l => l is null)) throw new FinancialProblem("InvalidInvoice");
        var settings = await db.CatalogPricingSettings.AsNoTracking().SingleAsync(s => s.Id == 1, ct);
        if (r.Mode == "Weekly" && r.Count > settings.MaximumWeeks || r.Mode == "Monthly" && r.Count > settings.MaximumMonths) throw new FinancialProblem("InvalidInstallmentCount");
        var customer = await (from c in db.Customers.AsNoTracking()
                              join u in db.Users.AsNoTracking() on c.UserId equals u.Id
                              where c.Id == r.CustomerId
                              select new { u.FirstName, u.LastName, u.PhoneNumber, u.Address }).SingleOrDefaultAsync(ct);
        if (customer is null) throw new FinancialProblem("CustomerNotFound", 404);
        var ids = r.Lines.Select(l => l.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != ids.Length) throw new FinancialProblem("ProductNotFound", 404);
        var overrides = await db.CustomerPriceOverrides.AsNoTracking().Where(o => o.CustomerId == r.CustomerId && (o.ProductId == null || ids.Contains(o.ProductId.Value))).ToArrayAsync(ct);
        var rows = new List<InvoiceLineSnapshot>(); decimal subtotal = 0;
        foreach (var line in r.Lines)
        {
            if (line.Quantity < 1) throw new FinancialProblem("InvalidInvoice");
            var p = products[line.ProductId]; var specific = overrides.SingleOrDefault(o => o.ProductId == p.Id); var general = overrides.SingleOrDefault(o => o.ProductId == null);
            decimal? Rate(decimal? weekly, decimal? monthly) => r.Mode == "Weekly" ? weekly : monthly;
            var baseRate = r.Mode == "Cash" ? 0 : EffectivePercentage.Resolve(Rate(specific?.WeeklyPercentage, specific?.MonthlyPercentage),
                Rate(general?.WeeklyPercentage, general?.MonthlyPercentage), Rate(p.WeeklyPercentage, p.MonthlyPercentage), Rate(settings.WeeklyPercentage, settings.MonthlyPercentage));
            if ((line.CashPriceOverride is not null || line.PercentageOverride is not null) && string.IsNullOrWhiteSpace(r.Reason)) throw new FinancialProblem("OverrideReasonRequired");
            if (r.Mode == "Cash" && line.PercentageOverride is not null) throw new FinancialProblem("InvalidInvoice");
            var cash = line.CashPriceOverride is null ? p.CashPrice : Amount(line.CashPriceOverride);
            var rate = line.PercentageOverride is null ? baseRate : Percentage(line.PercentageOverride);
            if (!rate.HasValue) throw new FinancialProblem("InstallmentRateMissing");
            var unit = r.Mode == "Cash" ? cash : InstallmentPrice.Calculate(cash, rate.Value, r.Mode == "Weekly" ? InstallmentPeriod.Weekly : InstallmentPeriod.Monthly, r.Count);
            var total = checked(unit * line.Quantity); FinancialDocument.RequireWholeRials(total); subtotal = checked(subtotal + total); FinancialDocument.RequireWholeRials(subtotal);
            rows.Add(new(p.Id.ToString(CultureInfo.InvariantCulture), p.Name, p.Version, line.Quantity, Money(p.CashPrice), baseRate.HasValue ? Money(baseRate.Value) : null, Money(cash), Money(rate.Value), Money(unit), Money(total)));
        }
        decimal discount;
        if (r.DiscountKind == "Amount") discount = Amount(r.DiscountValue);
        else if (r.DiscountKind == "Percent")
        {
            var percent = Percentage(r.DiscountValue); if (percent > 100) throw new FinancialProblem("InvalidDiscount");
            discount = InstallmentPrice.Calculate(subtotal, percent, InstallmentPeriod.Weekly, 1) - subtotal;
        }
        else throw new FinancialProblem("InvalidDiscount");
        if (discount > subtotal) throw new FinancialProblem("InvalidDiscount");
        if (discount != 0 && string.IsNullOrWhiteSpace(r.Reason)) throw new FinancialProblem("OverrideReasonRequired");
        var snapshot = new InvoiceSnapshot(r.Mode, r.Count, rows.ToArray(), Money(subtotal), r.DiscountKind, r.DiscountValue, Money(discount), Money(subtotal - discount));
        var quote = Hash(new { r.CustomerId, snapshot, customer.FirstName, customer.LastName, customer.PhoneNumber, customer.Address });
        return new(snapshot, quote);
    }

    public Task<PostedDocumentResult> InvoiceAsync(InvoiceRequest r, Guid actor, CancellationToken ct) => ExecuteAsync(
        "Invoice", r.OperationId, r.CustomerId, r.OccurredAtUtc, r, actor, async account =>
        {
            var preview = await PreviewAsync(r, ct);
            if (r.QuoteHash is null || !string.Equals(r.QuoteHash, preview.QuoteHash, StringComparison.Ordinal)) throw new FinancialProblem("InvoiceQuoteChanged", 409);
            await ValidateReplacement(r.ReplacesDocumentId, r.CustomerId, FinancialDocumentKind.Invoice, ct);
            var profile = await (from c in db.Customers
                                 join u in db.Users on c.UserId equals u.Id
                                 where c.Id == r.CustomerId
                                 select new { name = u.FirstName + " " + u.LastName, mobile = u.PhoneNumber, address = u.Address }).SingleAsync(ct);
            var total = Amount(preview.Snapshot.Total); var transactionId = Guid.NewGuid();
            account.PostInvoice(total, transactionId, r.OccurredAtUtc, r.Reason);
            return new FinancialDocument(r.OperationId, "", r.CustomerId, account.Id, transactionId, FinancialDocumentKind.Invoice, -total,
                r.OccurredAtUtc, clock.GetUtcNow().UtcDateTime, actor, r.Reason, Serialize(new { invoice = preview.Snapshot, customer = profile }), replacesDocumentId: r.ReplacesDocumentId);
        }, null, ct);

    public Task<PostedDocumentResult> PaymentAsync(PaymentRequest r, Guid actor, CancellationToken ct, bool confirmedFunds = false, Action<FinancialDocument>? onPosted = null)
    {
        long? invoiceId = null; decimal allocated = 0;
        return ExecuteAsync("Payment", r.OperationId, r.CustomerId, r.OccurredAtUtc, r, actor, async account =>
        {
            if (!confirmedFunds || r.InstallmentPlanId.HasValue) await ValidatePlanPaymentAsync(r, ct);
            var amount = Amount(r.Amount); if (amount <= 0) throw new FinancialProblem("InvalidRialAmount");
            await ValidateReplacement(r.ReplacesDocumentId, r.CustomerId, FinancialDocumentKind.Payment, ct);
            if (r.InvoiceId.HasValue)
            {
                var invoice = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.Id == r.InvoiceId && d.CustomerId == r.CustomerId && d.Kind == FinancialDocumentKind.Invoice, ct);
                if (invoice is null) throw new FinancialProblem("InvoiceNotFound", 404);
                if (await IsReversed(invoice.Id, ct)) throw new FinancialProblem("DocumentAlreadyReversed", 409);
                var used = await ActiveAllocations.Where(a => a.InvoiceDocumentId == invoice.Id).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
                allocated = Math.Min(amount, Math.Max(0, -invoice.SignedAmount - await ReturnedTotalAsync(invoice.Id, ct) - used)); invoiceId = invoice.Id;
            }
            var transactionId = Guid.NewGuid(); account.RecordPayment(amount, transactionId, r.OccurredAtUtc, r.Reason);
            return new FinancialDocument(r.OperationId, "", r.CustomerId, account.Id, transactionId, FinancialDocumentKind.Payment, amount,
                r.OccurredAtUtc, clock.GetUtcNow().UtcDateTime, actor, r.Reason,
                Serialize(new { method = r.Method, reference = r.Reference, invoiceId = invoiceId?.ToString(), allocated = Money(allocated), unallocated = Money(amount - allocated) }), replacesDocumentId: r.ReplacesDocumentId);
        }, async doc =>
        {
            if (invoiceId.HasValue && allocated > 0) db.PaymentAllocations.Add(new PaymentAllocation { PaymentDocumentId = doc.Id, InvoiceDocumentId = invoiceId.Value, Amount = allocated });
            await AllocateInstallmentsAsync(r, doc, ct);
            onPosted?.Invoke(doc);
        }, ct);
    }
    public Task<PostedDocumentResult> AdjustmentAsync(AdjustmentRequest r, Guid actor, CancellationToken ct) => ExecuteAsync(
        "Adjustment", r.OperationId, r.CustomerId, r.OccurredAtUtc, r, actor, async account =>
        {
            await ValidateReplacement(r.ReplacesDocumentId, r.CustomerId, FinancialDocumentKind.Adjustment, ct);
            var amount = Amount(r.SignedAmount, true); if (amount == 0) throw new FinancialProblem("InvalidRialAmount");
            var txId = Guid.NewGuid(); account.Adjust(amount, txId, r.OccurredAtUtc, r.Reason);
            return new FinancialDocument(r.OperationId, "", r.CustomerId, account.Id, txId, FinancialDocumentKind.Adjustment, amount,
                r.OccurredAtUtc, clock.GetUtcNow().UtcDateTime, actor, r.Reason, "{}", replacesDocumentId: r.ReplacesDocumentId);
        }, doc => StopPlansAfterChangeAsync(r.CustomerId, null, actor, "اصلاحیه حساب: " + r.Reason, ct), ct);
    public Task<PostedDocumentResult> ReverseAsync(ReversalRequest r, Guid actor, CancellationToken ct)
    {
        Guid[] allocationIds = [];
        return ExecuteAsync("Reversal", r.OperationId, r.CustomerId, r.OccurredAtUtc, r, actor, async account =>
        {
            var original = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.Id == r.DocumentId && d.CustomerId == r.CustomerId, ct);
            if (original is null) throw new FinancialProblem("DocumentNotFound", 404);
            if (original.Kind == FinancialDocumentKind.Reversal || await IsReversed(original.Id, ct)) throw new FinancialProblem("DocumentAlreadyReversed", 409);
            if (original.Kind == FinancialDocumentKind.Invoice && (await ActiveReturnsAsync(original.Id, ct)).Length > 0)
                throw new FinancialProblem("ReverseReturnsFirst", 409);
            if (original.Kind == FinancialDocumentKind.Return)
            {
                var invoiceId = ReturnInvoiceId(original.SnapshotJson);
                if ((await ActiveReturnsAsync(invoiceId, ct)).Any(d => d.Id > original.Id)) throw new FinancialProblem("ReverseLatestReturnFirst", 409);
            }
            allocationIds = await ActiveAllocations.Where(a => a.PaymentDocumentId == original.Id || a.InvoiceDocumentId == original.Id).Select(a => a.Id).ToArrayAsync(ct);
            var txId = Guid.NewGuid(); account.ReverseTransaction(original.TransactionId, txId, r.OccurredAtUtc, r.Reason);
            return new FinancialDocument(r.OperationId, "", r.CustomerId, account.Id, txId, FinancialDocumentKind.Reversal, -original.SignedAmount,
                r.OccurredAtUtc, clock.GetUtcNow().UtcDateTime, actor, r.Reason, Serialize(new { originalKind = original.Kind.ToString(), originalDocumentId = original.Id.ToString() }), reversesDocumentId: original.Id);
        }, async doc => { db.AllocationReleases.AddRange(allocationIds.Select(id => new AllocationRelease { AllocationId = id, ReversalDocumentId = doc.Id })); await StopPlansAfterChangeAsync(r.CustomerId, null, actor, "برگشت سند: " + r.Reason, ct); }, ct);
    }
    private async Task ValidateReplacement(long? id, long customerId, FinancialDocumentKind kind, CancellationToken ct)
    {
        if (!id.HasValue) return;
        var original = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.Id == id && d.CustomerId == customerId && d.Kind == kind, ct);
        if (original is null || !await IsReversed(id.Value, ct)) throw new FinancialProblem("ReplacementRequiresReversedDocument", 409);
        if (await db.FinancialDocuments.AnyAsync(d => d.ReplacesDocumentId == id, ct)) throw new FinancialProblem("DocumentAlreadyReplaced", 409);
    }
    private async Task<PostedDocumentResult> ExecuteAsync(string kind, Guid operationId, long customerId, DateTime occurred, object request,
        Guid actor, Func<Account, Task<FinancialDocument>> create, Func<FinancialDocument, Task>? afterSave, CancellationToken ct)
    {
        if (operationId == Guid.Empty) throw new FinancialProblem("OperationIdRequired");
        var hash = Hash(new { kind, actor, request });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var existing = await db.FinancialDocuments.SingleOrDefaultAsync(d => d.OperationId == operationId, ct);
        if (existing is not null)
        {
            if (existing.ActorId != actor || existing.RequestHash != hash) throw new FinancialProblem("OperationIdConflict", 409);
            var previous = await db.AccountTransactions.SingleAsync(t => EF.Property<long>(t, "AccountId") == existing.AccountId && t.Id == existing.TransactionId, ct);
            return new(existing.Id.ToString(), existing.OperationId, Money(previous.BalanceAfter), true);
        }
        ValidateDate(occurred);
        var account = await db.Accounts.Include(a => a.Transactions).SingleOrDefaultAsync(a => a.CustomerId == customerId, ct) ?? throw new FinancialProblem("CustomerNotFound", 404);
        var doc = await create(account);
        // Request hash is immutable with the posted document; create a final instance before tracking.
        doc = new FinancialDocument(doc.OperationId, hash, doc.CustomerId, doc.AccountId, doc.TransactionId, doc.Kind, doc.SignedAmount,
            doc.OccurredAtUtc, doc.RecordedAtUtc, doc.ActorId, doc.Reason, doc.SnapshotJson, doc.ReversesDocumentId, doc.ReplacesDocumentId);
        if (account.Balance > 99999999999999999999m || account.Balance < -99999999999999999999m) throw new FinancialProblem("PriceOutOfRange");
        db.FinancialDocuments.Add(doc);
        db.SecurityAudit.Add(new SecurityAuditEntry
        {
            ActorId = actor,
            Action = "Financial" + kind + "Posted",
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            Details = Serialize(new { operationId, customerId = customerId.ToString(), transactionId = doc.TransactionId, amount = Money(doc.SignedAmount), doc.Reason, doc.ReversesDocumentId, doc.ReplacesDocumentId })
        });
        await db.SaveChangesAsync(ct);
        if (afterSave is not null) await afterSave(doc);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new(doc.Id.ToString(), doc.OperationId, Money(account.Balance), false);
    }
}
