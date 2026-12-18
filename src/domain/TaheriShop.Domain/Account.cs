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

    public Account(int accountId, int customerId)
        : base(accountId)
    {
        CustomerId = customerId;
        AddDomainEvent(new AccountCreated(Id, CustomerId));
    }

    public Account(int accountId, int customerId, decimal balance)
        : this(accountId, customerId)
    {
        OpeningBalance = balance;
        Balance = balance;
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
        var transaction = new AccountTransaction(transactionId, amount, balanceAfter, type, occurredOn,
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
