namespace TaheriShop.Persistence.EF.Finance;

public sealed class OnlinePayment
{
    public Guid Id { get; set; }
    public long CustomerId { get; set; }
    public Guid ActorId { get; set; }
    public long? ActiveCustomerId { get; set; }
    public string Target { get; set; } = "";
    public long? InvoiceId { get; set; }
    public Guid? PlanId { get; set; }
    public Guid? DueId { get; set; }
    public int Amount { get; set; }
    public string Status { get; set; } = "Creating";
    public string? Code { get; set; }
    public long? Reference { get; set; }
    public long? DocumentId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    public DateTime? CheckedAtUtc { get; set; }
    public long BusinessFee { get; set; }
    public long? Vat { get; set; }
    public string? LastError { get; set; }
    public Guid Version { get; set; }
}
