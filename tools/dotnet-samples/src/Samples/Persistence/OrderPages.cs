using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence;

public static class OrderPages
{
    public const int MaxPageSize = 100;

    public static IQueryable<OrderListItem> FirstPage(this IQueryable<Order> orders, Guid customerId, int take) =>
        orders
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt));

    public static IQueryable<OrderListItem> NextPage(
        this IQueryable<Order> orders, Guid customerId, OrderCursor last, int take) =>
        orders
            .Where(o => o.CustomerId == customerId
                && EF.Functions.LessThan(
                    ValueTuple.Create(o.PlacedAt, o.Id),
                    ValueTuple.Create(last.PlacedAt, last.Id)))
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt));
}
