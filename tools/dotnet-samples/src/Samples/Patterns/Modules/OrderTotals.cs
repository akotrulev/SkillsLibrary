namespace Shop.Modules.Orders.Internal;

internal sealed class OrderTotals(IReadOnlyDictionary<Guid, long> totals)
{
    public long? Find(Guid orderId) => totals.TryGetValue(orderId, out var total) ? total : null;
}
