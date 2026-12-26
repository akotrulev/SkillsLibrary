namespace Shop.Modules.Orders.Internal;

internal sealed class OrdersApi(OrderTotals totals) : IOrdersApi
{
    public Task<long?> TotalMinorAsync(Guid orderId, CancellationToken ct) => Task.FromResult(totals.Find(orderId));
}
