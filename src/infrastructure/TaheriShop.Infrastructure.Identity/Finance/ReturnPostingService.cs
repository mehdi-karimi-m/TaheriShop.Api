using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Finance;

namespace TaheriShop.Infrastructure.Identity.Finance;

public sealed partial class FinancialPostingService
{
    private static long ReturnInvoiceId(string snapshotJson)
    {
        var value = JsonSerializer.Deserialize<JsonElement>(snapshotJson).GetProperty("invoiceId");
        return value.ValueKind == JsonValueKind.String ? long.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : value.GetInt64();
    }

    private async Task<FinancialDocument[]> ActiveReturnsAsync(long invoiceId, CancellationToken ct)
    {
        var customerId = await db.FinancialDocuments.Where(d => d.Id == invoiceId).Select(d => d.CustomerId).SingleAsync(ct);
        var docs = await db.FinancialDocuments.AsNoTracking().Where(d => d.CustomerId == customerId && d.Kind == FinancialDocumentKind.Return &&
            !db.FinancialDocuments.Any(r => r.ReversesDocumentId == d.Id)).ToArrayAsync(ct);
        return docs.Where(d => ReturnInvoiceId(d.SnapshotJson) == invoiceId).ToArray();
    }
    public async Task<decimal> ReturnedTotalAsync(long invoiceId, CancellationToken ct) => (await ActiveReturnsAsync(invoiceId, ct)).Sum(d => d.SignedAmount);

    public Task<PostedDocumentResult> ReturnAsync(ReturnRequest r, Guid actor, CancellationToken ct)
    {
        decimal netInvoice = 0;
        return ExecuteAsync("Return", r.OperationId, r.CustomerId, r.OccurredAtUtc, r, actor, async account =>
        {
            var invoice = await db.FinancialDocuments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == r.InvoiceId && d.CustomerId == r.CustomerId && d.Kind == FinancialDocumentKind.Invoice, ct)
                ?? throw new FinancialProblem("InvoiceNotFound", 404);
            if (await IsReversed(invoice.Id, ct)) throw new FinancialProblem("DocumentAlreadyReversed", 409);
            if (r.Lines.Length == 0 || r.Lines.Any(l => l is null) || r.Lines.Select(l => l.LineIndex).Distinct().Count() != r.Lines.Length || string.IsNullOrWhiteSpace(r.Reason)) throw new FinancialProblem("InvalidReturn");
            var snapshot = JsonSerializer.Deserialize<JsonElement>(invoice.SnapshotJson).GetProperty("invoice").Deserialize<InvoiceSnapshot>(JsonOptions)!;
            var netLines = ReturnValuation.NetLineTotals(snapshot.Lines.Select(l => Amount(l.Total)).ToArray(), Amount(snapshot.Discount));
            var previous = await ActiveReturnsAsync(invoice.Id, ct);
            var quantities = new Dictionary<int, int>();
            foreach (var doc in previous)
                foreach (var line in JsonSerializer.Deserialize<JsonElement>(doc.SnapshotJson).GetProperty("lines").EnumerateArray())
                {
                    var index = line.GetProperty("lineIndex").GetInt32();
                    quantities[index] = quantities.GetValueOrDefault(index) + line.GetProperty("quantity").GetInt32();
                }
            var lines = r.Lines.Select(line =>
            {
                if (line.LineIndex < 0 || line.LineIndex >= snapshot.Lines.Length) throw new FinancialProblem("InvalidReturn");
                var source = snapshot.Lines[line.LineIndex];
                if (line.Quantity < 1 || line.Quantity > source.Quantity - quantities.GetValueOrDefault(line.LineIndex))
                    throw new FinancialProblem("ReturnQuantityExceeded");
                var amount = ReturnValuation.Increment(netLines[line.LineIndex], source.Quantity, quantities.GetValueOrDefault(line.LineIndex), line.Quantity);
                return new { line.LineIndex, line.Quantity, source.ProductId, source.ProductName, amount = Money(amount) };
            }).ToArray();
            var total = lines.Sum(l => Amount(l.amount));
            netInvoice = -invoice.SignedAmount - previous.Sum(d => d.SignedAmount) - total;
            var txId = Guid.NewGuid(); account.PostReturn(total, txId, r.OccurredAtUtc, r.Reason);
            return new FinancialDocument(r.OperationId, "", r.CustomerId, account.Id, txId, FinancialDocumentKind.Return, total,
                r.OccurredAtUtc, clock.GetUtcNow().UtcDateTime, actor, r.Reason, Serialize(new { invoiceId = invoice.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), lines, total = Money(total) }));
        }, async doc =>
        {
            // Retain original allocations; append releases and smaller replacement allocations where needed.
            var allocations = await ActiveAllocations.Where(a => a.InvoiceDocumentId == r.InvoiceId).OrderBy(a => a.PaymentDocumentId).ThenBy(a => a.Id).ToArrayAsync(ct);
            await StopPlansAfterChangeAsync(r.CustomerId, r.InvoiceId, actor, "مرجوعی: " + r.Reason, ct);
            var remaining = netInvoice;
            foreach (var allocation in allocations)
            {
                var keep = Math.Min(remaining, allocation.Amount); remaining -= keep;
                if (keep == allocation.Amount) continue;
                db.AllocationReleases.Add(new AllocationRelease { AllocationId = allocation.Id, ReversalDocumentId = doc.Id });
                if (keep > 0) db.PaymentAllocations.Add(new PaymentAllocation { PaymentDocumentId = allocation.PaymentDocumentId, InvoiceDocumentId = allocation.InvoiceDocumentId, Amount = keep });
            }
        }, ct);
    }
}
