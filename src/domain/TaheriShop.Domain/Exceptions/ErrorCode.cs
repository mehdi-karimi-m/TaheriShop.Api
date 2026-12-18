namespace TaheriShop.Domain.Exceptions;

public enum ErrorCode
{
    InvalidAmount = 10001,
    InvalidDepositAmount,
    InvalidWithdrawalAmount,
    InvalidTransactionId,
    DuplicateTransaction,
    TransactionNotFound,
    TransactionCannotBeReversed,
    ReversalReasonRequired,
}
