using System.Diagnostics.Metrics;

namespace Samples.Telemetry;

public sealed class OrderMetrics
{
    private readonly Counter<long> _shipped;

    public OrderMetrics(IMeterFactory meters) =>
        _shipped = meters.Create("App.Orders").CreateCounter<long>("orders.shipped", "{order}", "Orders shipped");

    public void OrderShipped(string carrier) =>
        _shipped.Add(1, new KeyValuePair<string, object?>("carrier", carrier));
}
