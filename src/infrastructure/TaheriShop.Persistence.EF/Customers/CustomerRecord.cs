namespace TaheriShop.Persistence.EF.Customers;

// Identity owns contact/login details; this row links the financial customer identity without duplicating profiles.
public sealed class CustomerRecord
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string? OpeningBalanceReason { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
