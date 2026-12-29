namespace TaheriShop.Persistence.EF.Finance;

public sealed class ReceivingCard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string Holder { get; set; } = "";
    public string Bank { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class CardTransferReceipt
{
    public Guid Id { get; set; }
    public long CustomerId { get; set; }
    public Guid ActorId { get; set; }
    public Guid CardId { get; set; }
    public string DestinationNumber { get; set; } = "";
    public string DestinationHolder { get; set; } = "";
    public string DestinationBank { get; set; } = "";
    public string Target { get; set; } = "";
    public long? InvoiceId { get; set; }
    public Guid? PlanId { get; set; }
    public Guid? DueId { get; set; }
    public decimal Amount { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public string Reference { get; set; } = "";
    public string TransferKey { get; set; } = "";
    public string ImageHash { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public string? ConfirmedTransferKey { get; set; }
    public string? ConfirmedImageHash { get; set; }
    public long? DocumentId { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string ReviewReason { get; set; } = "";
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class ReceiptEvidence
{
    public Guid ReceiptId { get; set; }
    public byte[] Bytes { get; set; } = [];
    public string ContentType { get; set; } = "";
}
