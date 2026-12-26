using Samples.Persistence;

namespace Samples.Api;

public sealed record OrderPage(IReadOnlyList<OrderListItem> Items, string? Next)
{
    public static OrderPage Of(IReadOnlyList<OrderListItem> items, int take) =>
        new(items, items.Count < take ? null : new PageToken(new OrderCursor(items[^1].PlacedAt, items[^1].Id)).ToString());
}
