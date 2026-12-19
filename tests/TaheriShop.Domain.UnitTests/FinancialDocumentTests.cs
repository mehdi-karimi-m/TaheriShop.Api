using TaheriShop.Domain.Finance;

namespace TaheriShop.Domain.UnitTests;

public sealed class FinancialDocumentTests
{
    [Fact]
    public void Posting_invoice_payment_and_adjustment_preserves_signed_running_balances()
    {
        var a = new Account(1, 1); var now = DateTime.UtcNow;
        a.PostInvoice(100, Guid.NewGuid(), now, "Invoice");
        a.RecordPayment(120, Guid.NewGuid(), now, "Payment");
        a.Adjust(-5, Guid.NewGuid(), now, "Correction");
        Assert.Equal(15, a.Balance); Assert.Equal(new decimal[] { -100, 20, 15 }, a.Transactions.Select(t => t.BalanceAfter));
        Assert.Equal(new[] { AccountTransactionType.Invoice, AccountTransactionType.Payment, AccountTransactionType.Adjustment }, a.Transactions.Select(t => t.Type));
    }
    [Theory]
    [InlineData("1.5")]
    [InlineData("100000000000000000000")]
    public void New_financial_inputs_reject_fractional_and_out_of_range_rials(string text)
    {
        var value = decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentOutOfRangeException>(() => FinancialDocument.RequireWholeRials(value));
    }
    [Fact]
    public void Zero_invoice_is_recorded_and_reversible_but_zero_payment_or_adjustment_is_invalid()
    {
        var a = new Account(1, 1); var id = Guid.NewGuid(); var now = DateTime.UtcNow;
        a.PostInvoice(0, id, now, "Full discount"); a.ReverseTransaction(id, Guid.NewGuid(), now, "Cancellation");
        Assert.Equal(0, a.Balance); Assert.Equal(2, a.Transactions.Count);
        Assert.Throws<TaheriShop.Domain.Exceptions.InvalidDepositAmountException>(() => a.RecordPayment(0, Guid.NewGuid(), now, ""));
        Assert.Throws<ArgumentException>(() => a.Adjust(0, Guid.NewGuid(), now, "Reason"));
    }
    [Fact]
    public void Correction_requires_a_reason_and_preserves_opening_balance()
    {
        var a = new Account(1, 1, -100);
        Assert.Throws<ArgumentException>(() => a.Adjust(10, Guid.NewGuid(), DateTime.UtcNow, " "));
        a.Adjust(10, Guid.NewGuid(), DateTime.UtcNow, "Reason"); Assert.Equal(-100, a.OpeningBalance); Assert.Equal(-90, a.Balance);
    }
}
