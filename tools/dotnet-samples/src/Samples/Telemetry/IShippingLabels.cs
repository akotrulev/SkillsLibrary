namespace Samples.Telemetry;

public interface IShippingLabels
{
    Task PrintAsync(Guid orderId, CancellationToken ct);
}
