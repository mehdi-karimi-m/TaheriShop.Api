using TaheriShop.Framework.Domain.Exceptions;

namespace TaheriShop.Domain.Exceptions;

public sealed class InvalidWithdrawalAmountException(decimal amount) : BusinessException(
    ((int)Exceptions.ErrorCode.InvalidWithdrawalAmount).ToString(),
    $"Withdrawal amount must be greater than zero. Actual value: {amount}.")
{
    public decimal Amount { get; } = amount;
}
