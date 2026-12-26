# SQL Server: what differs

Everything in [`SKILL.md`](../SKILL.md) holds except the points below.

## Concurrency token

A `byte[]` mapped to `rowversion`, which the server changes on every update. Unlike `xmin` it is a real column and takes a name:

```csharp
public sealed class Invoice
{
    public Guid Id { get; private set; }
    public required Guid CustomerId { get; init; }
    public required DateTimeOffset IssuedAt { get; init; }
    public byte[] Version { get; private set; } = [];
}
```

```csharp
builder.Property(i => i.Version).HasColumnName("version").IsRowVersion();
```

A client that sends the version back gets it as Base64 text.

## Ids

Leave the key unset, as `Invoice.Id` above does. The provider fills it when the entity is added, with values that grow in SQL Server's own sort order. Do not use `Guid.CreateVersion7` for a clustered key: `uniqueidentifier` compares the last six bytes first, which are random in a version 7 id.

## Keyset pagination

SQL Server has no row-value comparison. Bound the sort column on its own, then break ties:

```csharp
public static IQueryable<Invoice> NextPage(
    this IQueryable<Invoice> invoices, Guid customerId, InvoiceCursor last, int take) =>
    invoices
        .Where(i => i.CustomerId == customerId
            && i.IssuedAt <= last.IssuedAt
            && (i.IssuedAt < last.IssuedAt || i.Id < last.Id))
        .OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
        .Take(take);
```

With the bound, one seek into the index `(customer_id, issued_at DESC, id DESC)` finds the page. Without it the server seeks twice: 6 pages read against 3, on 200,000 rows in SQL Server 2022. The caller limits `take` and projects, as in the PostgreSQL sample.

`ToQueryString()` shows the SQL without a connection:

```sql
WHERE [i].[customer_id] = @customerId AND [i].[issued_at] <= @last_IssuedAt AND ([i].[issued_at] < @last_IssuedAt OR [i].[id] < @last_Id)
```

## Indexes

`IncludeProperties`, `HasFilter` and `IsUnique` are the same calls as in [`query-shapes.md`](query-shapes.md). Three differences:

- EF adds `IS NOT NULL` as filter to a unique index with a nullable column, so several rows may hold `NULL`. `HasFilter(null)` removes it
- `IsCreatedOnline()` builds the index without blocking writes, where the edition supports it (`data/sqlserver/references/indexing.md`)
- A query with a parameter in place of the filter's constant does not use a filtered index

## Bulk load

`SqlBulkCopy` is the counterpart of `COPY`. It takes a `DbDataReader`, or a `DataTable`:

```csharp
await using var connection = new SqlConnection(db.Database.GetConnectionString());
await connection.OpenAsync(ct);
using var copy = new SqlBulkCopy(
    connection, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.UseInternalTransaction, null);
copy.DestinationTableName = "invoices";
copy.ColumnMappings.Add("id", "id");
copy.ColumnMappings.Add("customer_id", "customer_id");
copy.ColumnMappings.Add("issued_at", "issued_at");
await copy.WriteToServerAsync(rows, ct);
```

- **Check and foreign key constraints are skipped unless `CheckConstraints` is set**
- `UseInternalTransaction` stores all rows or none, as long as `BatchSize` is not set
- Name the columns: without mappings they are matched by position
- It bypasses EF, so the rows carry their ids
