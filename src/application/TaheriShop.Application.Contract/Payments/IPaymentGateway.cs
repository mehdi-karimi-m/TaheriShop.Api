namespace TaheriShop.Application.Contract.Payments;

public sealed record GatewayPayment(string Code, string Url, long Amount, long GatewayAmount, long PayerFee);
public sealed record GatewayVerification(string Code, string ClientReference, long Reference, long Amount, long GatewayAmount, long PayerFee, long BusinessFee, long? Vat);
public sealed record GatewayReport(string Code, string ClientReference, long Amount, int Status, long? Reference);
public interface IPaymentGateway
{
    Task<GatewayPayment> CreateAsync(Guid reference, int amountRials, string returnUrl, CancellationToken ct);
    Task<GatewayVerification?> VerifyAsync(string code, long reference, int amountRials, CancellationToken ct);
    Task<bool> CancelAsync(string code, int amountRials, CancellationToken ct);
    Task<GatewayReport> ReportAsync(string code, CancellationToken ct);
}
public sealed class GatewayUnavailableException : Exception;

public sealed class GatewayRejectedException : Exception;
