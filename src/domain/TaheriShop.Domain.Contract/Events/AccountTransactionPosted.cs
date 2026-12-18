using TaheriShop.Framework.Domain.Events;

namespace TaheriShop.Domain.Contract.Events;

public sealed record AccountTransactionPosted(
    long AccountId,
    Guid TransactionId,
    decimal Amount,
    decimal BalanceAfter,
    DateTime OccurredOn,
    Guid? ReversesTransactionId) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
