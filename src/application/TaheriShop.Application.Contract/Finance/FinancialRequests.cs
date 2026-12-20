using System.ComponentModel.DataAnnotations;

namespace TaheriShop.Application.Contract.Finance;

public sealed record InvoiceLineRequest(long ProductId, [Range(1, int.MaxValue)] int Quantity,
    string? CashPriceOverride, string? PercentageOverride);
public sealed record InvoiceRequest(Guid OperationId, long CustomerId, DateTime OccurredAtUtc,
    [Required, MinLength(1), MaxLength(100)] InvoiceLineRequest[] Lines,
    [Required] string Mode, [Range(1, int.MaxValue)] int Count,
    [Required] string DiscountKind, [Required] string DiscountValue,
    [Required(AllowEmptyStrings = true), MaxLength(1000)] string Reason,
    string? QuoteHash, long? ReplacesDocumentId);
public sealed record PaymentRequest(Guid OperationId, long CustomerId, DateTime OccurredAtUtc,
    [Required] string Amount, long? InvoiceId, [Required, MaxLength(100)] string Method,
    [Required(AllowEmptyStrings = true), MaxLength(200)] string Reference,
    [Required(AllowEmptyStrings = true), MaxLength(1000)] string Reason, long? ReplacesDocumentId, Guid? InstallmentPlanId = null, Guid? InstallmentDueId = null);
public sealed record AdjustmentRequest(Guid OperationId, long CustomerId, DateTime OccurredAtUtc,
    [Required] string SignedAmount, [Required, MaxLength(1000)] string Reason, long? ReplacesDocumentId);
public sealed record ReversalRequest(Guid OperationId, long CustomerId, DateTime OccurredAtUtc,
    long DocumentId, [Required, MaxLength(1000)] string Reason);
public sealed record InvoiceLineSnapshot(string ProductId, string ProductName, Guid ProductVersion, int Quantity,
    string BaseCashPrice, string? BasePercentage, string CashPrice, string Percentage, string UnitPrice, string Total);
public sealed record InvoiceSnapshot(string Mode, int Count, InvoiceLineSnapshot[] Lines, string Subtotal,
    string DiscountKind, string DiscountValue, string Discount, string Total);
public sealed record InvoicePreview(InvoiceSnapshot Snapshot, string QuoteHash);

public sealed record ReturnLineRequest([Range(0, 99)] int LineIndex, [Range(1, int.MaxValue)] int Quantity);
public sealed record ReturnRequest(Guid OperationId, long CustomerId, DateTime OccurredAtUtc, long InvoiceId,
    [Required, MinLength(1), MaxLength(100)] ReturnLineRequest[] Lines, [Required, MaxLength(1000)] string Reason);
public sealed record InstallmentPlanRequest(Guid OperationId, long CustomerId, long? InvoiceId,
    [Required] string Period, [Range(1, int.MaxValue)] int Count,
    DateTime FirstDueAtUtc, [Required, MaxLength(1000)] string Reason);
public sealed record CancelInstallmentPlanRequest([Required, MaxLength(1000)] string Reason);
