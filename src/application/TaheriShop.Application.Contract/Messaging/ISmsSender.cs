namespace TaheriShop.Application.Contract.Messaging;

public interface ISmsSender
{
    Task SendVerificationCodeAsync(string mobileNumber, string code, CancellationToken cancellationToken);
}
