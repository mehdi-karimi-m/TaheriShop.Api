using System.Collections.ObjectModel;
using TaheriShop.Domain.Contract.Events;
using TaheriShop.Domain.Exceptions;
using TaheriShop.Framework.Domain.Common;

namespace TaheriShop.Domain;

public class Account : AggregateRoot<long>
{
    private readonly List<AccountTransaction> _transactions = [];
    private ReadOnlyCollection<AccountTransaction>? _transactionsView;

    public long CustomerId { get; private set; }
    public decimal OpeningBalance { get; private set; }
    public decimal Balance { get; private set; }
    public IReadOnlyCollection<AccountTransaction> Transactions =>
        _transactionsView ??= _transactions.AsReadOnly();

    private Account() { }

    public Account(long accountId, long customerId)
        : base(accountId)
    {
        CustomerId = customerId;
        AddDomainEvent(new AccountCreated(Id, CustomerId));
    }

    public Account(long accountId, long customerId, decimal balance)
        : this(accountId, customerId)
    {
        OpeningBalance = balance;
        Balance = balance;
    }

    // Database-generated identities are available only after saving a new aggregate.
    // Preserve event IDs/timestamps while resolving any provisional aggregate IDs.
    public void ResolveGeneratedIdentityEvents()
    {
        if (Id <= 0) throw new InvalidOperationException("An account identity must be assigned first.");
        var events = DomainEvents.Select(domainEvent => domainEvent switch
        {
            AccountCreated created when created.AccountId == 0 => created with { AccountId = Id },
            AccountTransactionPosted posted when posted.AccountId == 0 => posted with { AccountId = Id },
            _ => domainEvent
        }).ToArray();
        ClearDomainEvents();
        foreach (var domainEvent in events) AddDomainEvent(domainEvent);
    }

    public void Deposit(decimal depositAmount, Guid transactionId, DateTime occurredOn)
    {
        MakeSureAmountIsGreaterThatZero(depositAmount);

        Post(transactionId, depositAmount, AccountTransactionType.Deposit, occurredOn);
    }

    public void Withdraw(decimal withdrawalAmount, Guid transactionId, DateTime occurredOn)
    {
        if (withdrawalAmount <= decimal.Zero)
        {
            throw new InvalidWithdrawalAmountException(withdrawalAmount);
        }

        Post(transactionId, -withdrawalAmount, AccountTransactionType.Withdrawal, occurredOn);
    }

    public void PostInvoice(decimal total, Guid transactionId, DateTime occurredOn, string reason)
    {
        Finance.FinancialDocument.RequireWholeRials(total);
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        Post(transactionId, -total, AccountTransactionType.Invoice, occurredOn, reason: reason);
    }

    public void RecordPayment(decimal amount, Guid transactionId, DateTime occurredOn, string reason)
    {
        Finance.FinancialDocument.RequireWholeRials(amount);
        MakeSureAmountIsGreaterThatZero(amount);
        Post(transactionId, amount, AccountTransactionType.Payment, occurredOn, reason: reason);
    }

    public void PostReturn(decimal amount, Guid transactionId, DateTime occurredOn, string reason)
    {
        Finance.FinancialDocument.RequireWholeRials(amount);
        if (amount < 0 || string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A return requires a nonnegative amount and reason.");
        Post(transactionId, amount, AccountTransactionType.Return, occurredOn, reason: reason);
    }

    public void Adjust(decimal signedAmount, Guid transactionId, DateTime occurredOn, string reason)
    {
        Finance.FinancialDocument.RequireWholeRials(signedAmount);
        if (signedAmount == 0 || string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A nonzero adjustment and reason are required.");
        Post(transactionId, signedAmount, AccountTransactionType.Adjustment, occurredOn, reason: reason);
    }

    public void ReverseTransaction(Guid transactionId, Guid reversalId, DateTime occurredOn, string reason)
    {
        var original = _transactions.SingleOrDefault(transaction => transaction.Id == transactionId)
            ?? throw new AccountTransactionException(ErrorCode.TransactionNotFound, "Transaction was not found in this account.");

        if (original.Type == AccountTransactionType.Reversal ||
            _transactions.Any(transaction => transaction.ReversesTransactionId == transactionId))
        {
            throw new AccountTransactionException(ErrorCode.TransactionCannotBeReversed, "Transaction is a reversal or has already been reversed.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new AccountTransactionException(ErrorCode.ReversalReasonRequired, "A reason is required to reverse a transaction.");
        }

        Post(reversalId, -original.Amount, AccountTransactionType.Reversal, occurredOn, transactionId, reason);
    }

    private void Post(Guid transactionId, decimal amount, AccountTransactionType type, DateTime occurredOn,
        Guid? reversesTransactionId = null, string? reason = null)
    {
        if (transactionId == Guid.Empty)
        {
            throw new AccountTransactionException(ErrorCode.InvalidTransactionId, "Transaction ID cannot be empty.");
        }

        if (_transactions.Any(transaction => transaction.Id == transactionId))
        {
            throw new AccountTransactionException(ErrorCode.DuplicateTransaction, "Transaction ID has already been recorded in this account.");
        }

        var balanceAfter = Balance + amount;
        var transaction = new AccountTransaction(transactionId, amount, balanceAfter, type, occurredOn, _transactions.Count + 1L,
            reversesTransactionId, reason);

        _transactions.Add(transaction);
        Balance = balanceAfter;
        AddDomainEvent(new AccountTransactionPosted(Id, transactionId, amount, balanceAfter, occurredOn,
            reversesTransactionId));
    }

    private static void MakeSureAmountIsGreaterThatZero(decimal amount)
    {
        if (amount <= decimal.Zero)
        {
            throw new InvalidDepositAmountException(amount);
        }
    }
}
