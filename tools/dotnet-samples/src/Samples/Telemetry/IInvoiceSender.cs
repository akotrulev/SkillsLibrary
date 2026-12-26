namespace Samples.Telemetry;

public interface IInvoiceSender
{
    Task SendAsync(Guid orderId, CancellationToken ct);
}
