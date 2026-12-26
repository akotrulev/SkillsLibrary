using Samples.Persistence;

namespace Samples.UnitTesting;

public static class OrderMapper
{
    public static OrderDto ToDto(Order order) => new(
        order.Id,
        order.CustomerId,
        order.Status.ToString(),
        order.Currency,
        order.TotalMinor,
        order.PlacedAt,
        [.. order.Lines.Select(line => new OrderLineItem(line.ProductId, line.Quantity))]);
}
