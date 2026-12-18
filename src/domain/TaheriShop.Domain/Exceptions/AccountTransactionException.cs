using TaheriShop.Framework.Domain.Exceptions;

namespace TaheriShop.Domain.Exceptions;

public sealed class AccountTransactionException(ErrorCode code, string message)
    : BusinessException(((int)code).ToString(), message);
