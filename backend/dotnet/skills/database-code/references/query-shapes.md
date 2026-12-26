# Query shapes

## Children in the parent's query

One query for the orders, then one more for each order (N+1):

```csharp bad
foreach (var order in orders)
{
    var lines = await db.OrderLines.Where(l => l.OrderId == order.Id).ToListAsync(ct);
}
```

Project the children instead. EF sends one statement:

```csharp
public async Task<IReadOnlyList<OrderWithLines>> LatestWithLinesAsync(
    Guid customerId, int take, CancellationToken ct) =>
    await db.Orders.AsNoTracking()
        .Where(o => o.CustomerId == customerId)
        .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
        .Take(Math.Clamp(take, 1, MaxPageSize))
        .Select(o => new OrderWithLines(
            o.Id, o.Lines.Select(l => new OrderLineItem(l.ProductId, l.Quantity)).ToList()))
        .ToListAsync(ct);
```

## Compiled queries

A compiled query skips EF's query-cache lookup on each call. The gain is small beside the database round trip, so measure first:

```csharp
public static readonly Func<OrdersDbContext, Guid, CancellationToken, Task<OrderStatus?>> StatusById =
    EF.CompileAsyncQuery((OrdersDbContext db, Guid id, CancellationToken ct) =>
        db.Orders.Where(o => o.Id == id).Select(o => (OrderStatus?)o.Status).FirstOrDefault());
```

The caller passes its context: `await CompiledOrderQueries.StatusById(db, id, ct)`.
