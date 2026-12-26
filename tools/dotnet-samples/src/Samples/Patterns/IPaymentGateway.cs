namespace Samples.Patterns;

public interface IPaymentGateway
{
    Task RefundAsync(Guid paymentId, long amountMinor, CancellationToken ct);
}
