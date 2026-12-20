namespace TaheriShop.Persistence.EF.Finance;

public sealed class InstallmentPlan
{
    public Guid Id { get; set; }
    public long CustomerId { get; set; }
    public long? InvoiceId { get; set; }
    public string Period { get; set; } = "";
    public decimal Principal { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid ActorId { get; set; }
    public string Reason { get; set; } = "";
    public List<InstallmentDue> Dues { get; set; } = [];
}
public sealed class InstallmentDue
{
    public Guid Id { get; set; }
    public Guid PlanId { get; set; }
    public int Number { get; set; }
    public DateTime DueAtUtc { get; set; }
    public decimal Amount { get; set; }
}
public sealed class InstallmentPlanCancellation
{
    public Guid PlanId { get; set; }
    public Guid ActorId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class InstallmentPaymentAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DueId { get; set; }
    public long PaymentId { get; set; }
    public decimal Amount { get; set; }
}
