using TaheriShop.Framework.Domain.Common;

namespace TaheriShop.Domain.Finance;

public enum FinancialDocumentKind { Invoice = 1, Payment = 2, Adjustment = 3, Reversal = 4, Return = 5 }

public sealed class FinancialDocument : AggregateRoot<long>
{
    public Guid OperationId { get; private set; }
    public string RequestHash { get; private set; } = "";
    public long CustomerId { get; private set; }
    public long AccountId { get; private set; }
    public Guid TransactionId { get; private set; }
    public FinancialDocumentKind Kind { get; private set; }
    public decimal SignedAmount { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime RecordedAtUtc { get; private set; }
    public Guid ActorId { get; private set; }
    public string Reason { get; private set; } = "";
    public string SnapshotJson { get; private set; } = "{}";
    public long? ReversesDocumentId { get; private set; }
    public long? ReplacesDocumentId { get; private set; }
    private FinancialDocument() { }
    public FinancialDocument(Guid operationId, string requestHash, long customerId, long accountId, Guid transactionId,
        FinancialDocumentKind kind, decimal signedAmount, DateTime occurredAtUtc, DateTime recordedAtUtc, Guid actorId,
        string reason, string snapshotJson, long? reversesDocumentId = null, long? replacesDocumentId = null)
    {
        if (operationId == Guid.Empty || transactionId == Guid.Empty || actorId == Guid.Empty || customerId <= 0 || accountId <= 0 || !Enum.IsDefined(kind)) throw new ArgumentException("Invalid document identity.");
        RequireWholeRials(signedAmount);
        if (kind == FinancialDocumentKind.Return && signedAmount < 0) throw new ArgumentException("Invalid return amount.");
        if (kind == FinancialDocumentKind.Invoice && signedAmount > 0 || kind == FinancialDocumentKind.Payment && signedAmount <= 0 || kind == FinancialDocumentKind.Adjustment && signedAmount == 0) throw new ArgumentException("Invalid document amount direction.");
        if (occurredAtUtc.Kind != DateTimeKind.Utc || recordedAtUtc.Kind != DateTimeKind.Utc || occurredAtUtc > recordedAtUtc) throw new ArgumentException("Occurrence must be a past or current UTC instant.");
        if (reason.Length > 1000 || (kind is FinancialDocumentKind.Adjustment or FinancialDocumentKind.Reversal) && string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A correction reason is required.");
        if (kind == FinancialDocumentKind.Reversal != reversesDocumentId.HasValue || reversesDocumentId.HasValue && replacesDocumentId.HasValue) throw new ArgumentException("Invalid correction relationship.");
        OperationId = operationId; RequestHash = requestHash; CustomerId = customerId; AccountId = accountId; TransactionId = transactionId; Kind = kind; SignedAmount = signedAmount;
        OccurredAtUtc = occurredAtUtc; RecordedAtUtc = recordedAtUtc; ActorId = actorId; Reason = reason; SnapshotJson = snapshotJson; ReversesDocumentId = reversesDocumentId; ReplacesDocumentId = replacesDocumentId;
    }
    public static void RequireWholeRials(decimal amount)
    {
        if (decimal.Truncate(amount) != amount || amount > 99999999999999999999m || amount < -99999999999999999999m) throw new ArgumentOutOfRangeException(nameof(amount), "New financial values must be whole rials within the supported range.");
    }
}
