using TaheriShop.Framework.Domain.Common;

namespace TaheriShop.Domain;

public sealed class AccountTransaction : Entity<Guid>
{
    public decimal Amount { get; }
    public decimal BalanceAfter { get; }
    public AccountTransactionType Type { get; }
    public DateTime OccurredOn { get; }
    public Guid? ReversesTransactionId { get; }
    public string? Reason { get; }
    public long PostingSequence { get; }

    internal AccountTransaction(Guid id, decimal amount, decimal balanceAfter, AccountTransactionType type,
        DateTime occurredOn, long postingSequence, Guid? reversesTransactionId, string? reason) : base(id)
    {
        Amount = amount;
        BalanceAfter = balanceAfter;
        Type = type;
        OccurredOn = occurredOn;
        ReversesTransactionId = reversesTransactionId;
        Reason = reason;
        PostingSequence = postingSequence;
    }
}
