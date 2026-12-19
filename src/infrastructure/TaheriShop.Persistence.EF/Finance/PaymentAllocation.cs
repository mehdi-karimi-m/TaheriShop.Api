namespace TaheriShop.Persistence.EF.Finance;

public sealed class PaymentAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long PaymentDocumentId { get; set; }
    public long InvoiceDocumentId { get; set; }
    public decimal Amount { get; set; }
}
public sealed class AllocationRelease
{
    public Guid AllocationId { get; set; }
    public long ReversalDocumentId { get; set; }
}
