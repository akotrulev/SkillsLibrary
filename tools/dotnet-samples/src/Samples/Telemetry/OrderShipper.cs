using System.Diagnostics;

namespace Samples.Telemetry;

public sealed class OrderShipper(IShippingLabels labels, OrderMetrics metrics)
{
    private static readonly ActivitySource Source = new("App.Orders");

    public async Task ShipAsync(Guid orderId, string carrier, CancellationToken ct)
    {
        using var activity = Source.StartActivity("order.ship");
        activity?.SetTag("order.id", orderId);

        try
        {
            await labels.PrintAsync(orderId, ct);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }

        metrics.OrderShipped(carrier);
    }
}
