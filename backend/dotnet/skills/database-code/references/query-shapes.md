# Query shapes

The samples are for PostgreSQL. What differs on SQL Server is in [`sql-server.md`](sql-server.md).

## Index forms

The composite index is in `OrderConfiguration` in [`SKILL.md`](../SKILL.md). Which form a table needs, and what it costs: `data/postgresql/references/indexing.md`, `data/sqlserver/references/indexing.md`.

**Covering.** The list below reads only the index, because every column it returns is in it:

```csharp
builder.HasIndex(p => new { p.CustomerId, p.DueAt, p.Id })
    .IsDescending(false, true, true)
    .IncludeProperties(p => new { p.AmountMinor, p.Currency })
    .HasDatabaseName("idx_payments_customer_id_due_at_id");
```

```csharp
public static IQueryable<PaymentItem> LatestOf(this IQueryable<Payment> payments, Guid customerId, int take) =>
    payments
        .Where(p => p.CustomerId == customerId)
        .OrderByDescending(p => p.DueAt).ThenByDescending(p => p.Id)
        .Take(Math.Clamp(take, 1, MaxPageSize))
        .Select(p => new PaymentItem(p.Id, p.AmountMinor, p.Currency, p.DueAt));
```

One more column in the `Select` and the gain is gone. PostgreSQL still visits the table for rows changed since the last vacuum, so this suits a table that changes slowly.

**Filtered.** For a query that always asks for the same small part of a table:

```csharp
builder.HasIndex(p => new { p.DueAt, p.Id })
    .HasFilter("status = 'Pending'")
    .IsCreatedConcurrently()
    .HasDatabaseName("idx_payments_pending_due_at_id");
```

- `HasFilter` takes SQL, with the column's name and its stored value
- **Write the value in the query as a constant.** `p.Status == PaymentStatus.Pending` becomes `p.status = 'Pending'`. A variable becomes a parameter, and a plan made for any parameter value cannot use the index

**Unique.** The database is the only place that can enforce "only one"; a check before the insert lets two requests through:

```csharp
builder.HasIndex(p => p.Reference)
    .IsUnique()
    .HasDatabaseName("ux_payments_reference");
```

With soft delete, filter it, or a deleted row keeps its value for ever:

```csharp
builder.HasIndex(c => c.Email)
    .IsUnique()
    .HasFilter("deleted_at IS NULL")
    .HasDatabaseName("ux_customers_email");
```

`GenerateCreateScript()` on an offline context shows the DDL of all of them.

## What the index is worth

PostgreSQL 18, 200,000 orders, half of them of one customer, pages of 20:

| Query | Index | Buffers read | Rows discarded |
|---|---|---|---|
| First page | `(customer_id)` | 2,470, whole table, sorted | 100,000 |
| First page | `(customer_id, placed_at DESC, id DESC)` | 23 | 0 |
| Page after row 75,000, `(placed_at, id) < (x, y)` | the same | 23 | 0 |
| Page after row 75,000, `placed_at < x OR (placed_at = x AND id < y)` | the same | 75,530 | 74,999 |

The last line has the right index and the wrong query: in the plan `placed_at` stands under `Filter`, not under `Index Cond`.

To get a plan, put `EXPLAIN (ANALYZE, BUFFERS)` before the text of `ToQueryString()` and the values its first lines list in place of the parameters. `ANALYZE` runs the statement: wrap a write in a transaction and roll it back. Diagnosis from the plan: `data/_shared/slow-query-fixes`.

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
        .Take(Math.Clamp(take, 1, OrderPages.MaxPageSize))
        .Select(o => new OrderWithLines(
            o.Id, o.Lines.Select(l => new OrderLineItem(l.ProductId, l.Quantity)).ToList()))
        .ToListAsync(ct);
```

## Several collections: a split query

One collection needs no split. Two at the same level multiply in a join: 10 addresses and 10 contacts are 100 rows. `AsSplitQuery` sends one statement for the parent and one for each collection:

```csharp
public async Task<CustomerCard?> CardAsync(Guid id, CancellationToken ct) =>
    await db.Customers.AsNoTracking().AsSplitQuery()
        .Where(c => c.Id == id)
        .Select(c => new CustomerCard(
            c.Email,
            c.Addresses.Select(a => a.City).ToList(),
            c.Contacts.Select(p => p.Phone).ToList()))
        .SingleOrDefaultAsync(ct);
```

**The statements do not see one moment.** A commit between them gives a parent from before it and children from after it. Where they must agree, as a total and its lines, run the query in a `RepeatableRead` transaction (`Snapshot` on SQL Server, where the database allows it), inside the execution strategy as in `SKILL.md`. Each statement is also a round trip.

## Tags

`TagWith` puts a comment before the SQL, so a slow statement in the server's log leads back to the code:

```csharp
public static IQueryable<PaymentItem> PendingDueBy(this IQueryable<Payment> payments, DateTimeOffset dueBy, int take) =>
    payments
        .TagWith("Payments pending and due")
        .Where(p => p.Status == PaymentStatus.Pending && p.DueAt <= dueBy)
        .OrderBy(p => p.DueAt).ThenBy(p => p.Id)
        .Take(Math.Clamp(take, 1, MaxPageSize))
        .Select(p => new PaymentItem(p.Id, p.AmountMinor, p.Currency, p.DueAt));
```

The tag is a constant. A value in it makes every statement a different text and writes data to the log.

## Streaming a large result

A list for a screen has a limit. An export has a period instead, and handles one row at a time:

```csharp
var rows = db.Payments.AsNoTracking()
    .Where(p => p.CustomerId == customerId && p.DueAt >= from && p.DueAt < to)
    .OrderBy(p => p.DueAt).ThenBy(p => p.Id)
    .Select(p => new { p.Reference, p.AmountMinor, p.Currency })
    .AsAsyncEnumerable();

var written = 0;
await foreach (var row in rows.WithCancellation(ct))
{
    await output.WriteLineAsync($"{row.Reference};{row.AmountMinor};{row.Currency}");
    written++;
}
```

- **With `EnableRetryOnFailure` this does not stream.** EF reads the whole result into memory first, so that it can repeat the query. Give the export a context without retries, or read keyset pages in a loop
- A split query is read into memory too
- The connection stays taken until the last row. When the reader is slow, keyset pages give it back in between

## Bulk load

`AddRange` and one `SaveChangesAsync` batch the inserts, which is enough for ordinary writes. For an import use `COPY`: 50,000 payments took 0.3 to 0.7 s against 3.1 to 3.7 s with `SaveChangesAsync` (PostgreSQL 18 in a local container, three runs):

```csharp
await using var db = await contexts.CreateDbContextAsync(ct);
await db.Database.OpenConnectionAsync(ct);
var connection = (NpgsqlConnection)db.Database.GetDbConnection();

await using var writer = await connection.BeginBinaryImportAsync(
    "COPY payments (id, customer_id, reference, currency, amount_minor, due_at, status) FROM STDIN (FORMAT BINARY)",
    ct);
foreach (var payment in payments)
{
    await writer.StartRowAsync(ct);
    await writer.WriteAsync(payment.Id, NpgsqlDbType.Uuid, ct);
    await writer.WriteAsync(payment.CustomerId, NpgsqlDbType.Uuid, ct);
    await writer.WriteAsync(payment.Reference, NpgsqlDbType.Varchar, ct);
    await writer.WriteAsync(payment.Currency, NpgsqlDbType.Varchar, ct);
    await writer.WriteAsync(payment.AmountMinor, NpgsqlDbType.Bigint, ct);
    await writer.WriteAsync(payment.DueAt, NpgsqlDbType.TimestampTz, ct);
    await writer.WriteAsync(payment.Status.ToString(), NpgsqlDbType.Varchar, ct);
}
return await writer.CompleteAsync(ct);
```

- **Without `CompleteAsync` nothing is stored.** One row that breaks a constraint fails the whole load
- It bypasses EF: no value converter, no interceptor, no retry. Write each value as the column stores it, with its `NpgsqlDbType`
- SQL Server has `SqlBulkCopy`: see [`sql-server.md`](sql-server.md)

## Parallel and background work: `IDbContextFactory`

A context runs one operation at a time. Work that runs side by side, or outlives the request, creates its own:

```csharp
public static IServiceCollection AddBillingPersistence(this IServiceCollection services, string connectionString) =>
    services.AddDbContextFactory<BillingDbContext>(options => options.UseNpgsql(connectionString));
```

```csharp
public async Task<PaymentCounts> CountAsync(Guid customerId, CancellationToken ct)
{
    var pending = CountAsync(customerId, PaymentStatus.Pending, ct);
    var paid = CountAsync(customerId, PaymentStatus.Paid, ct);
    await Task.WhenAll(pending, paid);
    return new PaymentCounts(await pending, await paid);
}

private async Task<int> CountAsync(Guid customerId, PaymentStatus status, CancellationToken ct)
{
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Payments.CountAsync(p => p.CustomerId == customerId && p.Status == status, ct);
}
```

- `AddDbContextFactory` registers the scoped context too: do not add `AddDbContext` beside it
- Whoever creates the context disposes it
- Each parallel query takes a connection of the pool, and they do not see one moment. First try one query: here a `GroupBy` on the status would do

## Named query filters

A condition that belongs to every query of an entity, such as soft delete, stands once in its configuration:

```csharp
builder.HasQueryFilter(BillingFilters.NotDeleted, c => c.DeletedAt == null);
```

The one query that needs the hidden rows drops that filter by name; the entity's other filters stay:

```csharp
public async Task<IReadOnlyList<Guid>> DeletedBeforeAsync(DateTimeOffset before, int take, CancellationToken ct) =>
    await db.Customers.IgnoreQueryFilters([BillingFilters.NotDeleted])
        .Where(c => c.DeletedAt < before)
        .OrderBy(c => c.DeletedAt).ThenBy(c => c.Id)
        .Take(Math.Clamp(take, 1, 500))
        .Select(c => c.Id)
        .ToListAsync(ct);
```

- **`IgnoreQueryFilters()` without a name drops all of them**, a tenant filter included. How a filter reads the tenant, and what it does not protect: [`tenancy-and-audit.md`](tenancy-and-audit.md)
- Names need EF Core 10. Before it an entity has one filter, and a second `HasQueryFilter` replaces the first: join the conditions with `&&`
- A required navigation to a filtered entity is an inner join: the children of a deleted parent disappear with it
- Raw SQL and `COPY` know no filters

## Raw SQL

For a query EF expresses badly, such as a window function. It is not a second data layer: writes and ordinary reads stay in LINQ.

```csharp
public IQueryable<DailyTotal> PerDay(Guid customerId, string currency, DateTimeOffset from) =>
    db.Database.SqlQuery<DailyTotal>($"""
        SELECT day AS "Day", total AS "TotalMinor", (sum(total) OVER (ORDER BY day))::bigint AS "RunningMinor"
        FROM (
            SELECT (due_at AT TIME ZONE 'UTC')::date AS day, sum(amount_minor)::bigint AS total
            FROM payments
            WHERE customer_id = {customerId} AND currency = {currency} AND due_at >= {from}
            GROUP BY 1
        ) AS days
        ORDER BY day
        LIMIT 366
        """);
```

- Each `{value}` becomes a parameter. `SqlQueryRaw` and a string built before the call do not do that: use them only with text from your own code
- The result type is a plain record outside the model; each column carries the property's name, quoted on PostgreSQL
- A `Where` or `Take` after it wraps the SQL in a subquery; the limit stands inside

## Compiled queries

A compiled query skips EF's query-cache lookup on each call. The gain is small beside the database round trip, so measure first:

```csharp
public static readonly Func<OrdersDbContext, Guid, CancellationToken, Task<OrderStatus?>> StatusById =
    EF.CompileAsyncQuery((OrdersDbContext db, Guid id, CancellationToken ct) =>
        db.Orders.Where(o => o.Id == id).Select(o => (OrderStatus?)o.Status).FirstOrDefault());
```

The caller passes its context: `await CompiledOrderQueries.StatusById(db, id, ct)`.
