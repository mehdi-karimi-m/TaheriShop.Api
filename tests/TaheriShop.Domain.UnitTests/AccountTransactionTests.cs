using FluentAssertions;
using TaheriShop.Domain.Contract.Events;
using TaheriShop.Domain.Exceptions;
using TaheriShop.Domain.UnitTests.Builders;

namespace TaheriShop.Domain.UnitTests;

public class AccountTransactionTests
{
    private static readonly DateTime RecordedOn = new(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-10000)]
    [InlineData(0)]
    [InlineData(340000)]
    public void Create_PreservesOpeningBalanceWithoutFabricatingHistory(decimal balance)
    {
        var account = AccountBuilder.Create().WithBalance(balance).Build();

        account.OpeningBalance.Should().Be(balance);
        account.Balance.Should().Be(balance);
        account.Transactions.Should().BeEmpty();
    }

    [Fact]
    public void Deposit_RecordsTransactionAndEventWhileReducingDebt()
    {
        var account = AccountBuilder.Create().WithBalance(-500000).Build();
        var transactionId = Guid.NewGuid();
        account.ClearDomainEvents();

        account.Deposit(200000, transactionId, RecordedOn);

        account.Balance.Should().Be(-300000);
        var transaction = account.Transactions.Should().ContainSingle().Subject;
        transaction.Id.Should().Be(transactionId);
        transaction.Amount.Should().Be(200000);
        transaction.BalanceAfter.Should().Be(-300000);
        transaction.Type.Should().Be(AccountTransactionType.Deposit);
        transaction.OccurredOn.Should().Be(RecordedOn);
        transaction.ReversesTransactionId.Should().BeNull();
        account.DomainEvents.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new AccountTransactionPosted(account.Id, transactionId, 200000, -300000, RecordedOn, null),
            options => options.Excluding(value => value.EventId));
    }

    [Fact]
    public void Withdraw_RecordsChargeAndAllowsDebt()
    {
        var account = AccountBuilder.Create().WithBalance(100000).Build();
        var transactionId = Guid.NewGuid();

        account.Withdraw(300000, transactionId, RecordedOn);

        account.Balance.Should().Be(-200000);
        var transaction = account.Transactions.Should().ContainSingle().Subject;
        transaction.Id.Should().Be(transactionId);
        transaction.Amount.Should().Be(-300000);
        transaction.Type.Should().Be(AccountTransactionType.Withdrawal);
        transaction.BalanceAfter.Should().Be(-200000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100000)]
    public void Withdraw_NonPositiveAmountLeavesAccountUnchanged(decimal amount)
    {
        var account = AccountBuilder.Create().WithBalance(-100000).Build();
        account.ClearDomainEvents();

        var action = () => account.Withdraw(amount, Guid.NewGuid(), RecordedOn);

        action.Should().Throw<InvalidWithdrawalAmountException>().Which.Amount.Should().Be(amount);
        account.Balance.Should().Be(-100000);
        account.Transactions.Should().BeEmpty();
        account.DomainEvents.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Post_EmptyIdLeavesAccountUnchanged(bool deposit)
    {
        var account = AccountBuilder.Create().WithBalance(100000).Build();
        account.ClearDomainEvents();

        var action = () => Post(account, deposit, Guid.Empty);

        action.Should().Throw<AccountTransactionException>().Which.ErrorCode
            .Should().Be(((int)ErrorCode.InvalidTransactionId).ToString());
        account.Balance.Should().Be(100000);
        account.Transactions.Should().BeEmpty();
        account.DomainEvents.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Post_DuplicateIdDoesNotApplyAnotherTransaction(bool deposit)
    {
        var account = AccountBuilder.Create().Build();
        var transactionId = Guid.NewGuid();
        account.Deposit(200000, transactionId, RecordedOn);
        account.ClearDomainEvents();

        var action = () => Post(account, deposit, transactionId);

        action.Should().Throw<AccountTransactionException>().Which.ErrorCode
            .Should().Be(((int)ErrorCode.DuplicateTransaction).ToString());
        account.Balance.Should().Be(200000);
        account.Transactions.Should().ContainSingle();
        account.DomainEvents.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reverse_OffsetsOriginalAndPreservesBothRecords(bool deposit)
    {
        var account = AccountBuilder.Create().WithBalance(-500000).Build();
        var originalId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();
        Post(account, deposit, originalId);
        var original = account.Transactions.Single();
        var originalBalance = original.BalanceAfter;
        account.ClearDomainEvents();

        account.ReverseTransaction(originalId, reversalId, RecordedOn.AddDays(1), "Incorrect amount");

        account.Balance.Should().Be(-500000);
        account.OpeningBalance.Should().Be(-500000);
        account.Transactions.Should().HaveCount(2).And.Contain(original);
        original.BalanceAfter.Should().Be(originalBalance);
        var reversal = account.Transactions.Last();
        reversal.Id.Should().Be(reversalId);
        reversal.Amount.Should().Be(-original.Amount);
        reversal.Type.Should().Be(AccountTransactionType.Reversal);
        reversal.ReversesTransactionId.Should().Be(originalId);
        reversal.Reason.Should().Be("Incorrect amount");
        reversal.OccurredOn.Should().Be(RecordedOn.AddDays(1));
        reversal.BalanceAfter.Should().Be(-500000);
        account.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AccountTransactionPosted>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reverse_MissingReasonLeavesAccountUnchanged(string? reason)
    {
        var account = AccountBuilder.Create().Build();
        var originalId = Guid.NewGuid();
        account.Deposit(200000, originalId, RecordedOn);
        account.ClearDomainEvents();

        var action = () => account.ReverseTransaction(originalId, Guid.NewGuid(), RecordedOn, reason!);

        action.Should().Throw<AccountTransactionException>().Which.ErrorCode
            .Should().Be(((int)ErrorCode.ReversalReasonRequired).ToString());
        account.Balance.Should().Be(200000);
        account.Transactions.Should().ContainSingle();
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Reverse_TransactionFromAnotherAccountIsRejected()
    {
        var account = AccountBuilder.Create().Build();
        var otherAccount = AccountBuilder.Create().Build();
        var transactionId = Guid.NewGuid();
        otherAccount.Deposit(200000, transactionId, RecordedOn);
        account.ClearDomainEvents();

        var action = () => account.ReverseTransaction(transactionId, Guid.NewGuid(), RecordedOn, "Wrong account");

        action.Should().Throw<AccountTransactionException>().Which.ErrorCode
            .Should().Be(((int)ErrorCode.TransactionNotFound).ToString());
        account.Balance.Should().Be(0);
        account.Transactions.Should().BeEmpty();
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Reverse_DuplicateReversalIdLeavesOriginalAvailableForReversal()
    {
        var account = AccountBuilder.Create().Build();
        var originalId = Guid.NewGuid();
        account.Deposit(200000, originalId, RecordedOn);
        account.ClearDomainEvents();

        var action = () => account.ReverseTransaction(originalId, originalId, RecordedOn, "Correction");

        action.Should().Throw<AccountTransactionException>();
        account.Balance.Should().Be(200000);
        account.Transactions.Should().ContainSingle();
        account.DomainEvents.Should().BeEmpty();
        account.ReverseTransaction(originalId, Guid.NewGuid(), RecordedOn, "Correction");
        account.Balance.Should().Be(0);
    }

    [Fact]
    public void Reverse_AlreadyReversedTransactionOrReversalIsRejected()
    {
        var account = AccountBuilder.Create().Build();
        var originalId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();
        account.Deposit(200000, originalId, RecordedOn);
        account.ReverseTransaction(originalId, reversalId, RecordedOn, "Correction");
        account.ClearDomainEvents();

        var repeat = () => account.ReverseTransaction(originalId, Guid.NewGuid(), RecordedOn, "Repeat");
        var reverseReversal = () => account.ReverseTransaction(reversalId, Guid.NewGuid(), RecordedOn, "Repeat");

        repeat.Should().Throw<AccountTransactionException>();
        reverseReversal.Should().Throw<AccountTransactionException>();
        account.Balance.Should().Be(0);
        account.Transactions.Should().HaveCount(2);
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Transactions_CannotBeMutatedThroughCollectionInterface()
    {
        var account = AccountBuilder.Create().Build();
        account.Deposit(200000, Guid.NewGuid(), RecordedOn);

        var action = () => ((ICollection<AccountTransaction>)account.Transactions).Clear();

        action.Should().Throw<NotSupportedException>();
        account.Transactions.Should().ContainSingle();
        account.Balance.Should().Be(200000);
    }

    [Fact]
    public void Deposit_OverflowLeavesHistoryAndEventsUnchanged()
    {
        var account = AccountBuilder.Create().WithBalance(decimal.MaxValue).Build();
        account.ClearDomainEvents();

        var action = () => account.Deposit(1, Guid.NewGuid(), RecordedOn);

        action.Should().Throw<OverflowException>();
        account.Balance.Should().Be(decimal.MaxValue);
        account.Transactions.Should().BeEmpty();
        account.DomainEvents.Should().BeEmpty();
    }

    private static void Post(Account account, bool deposit, Guid transactionId)
    {
        if (deposit)
        {
            account.Deposit(200000, transactionId, RecordedOn);
        }
        else
        {
            account.Withdraw(200000, transactionId, RecordedOn);
        }
    }
}
