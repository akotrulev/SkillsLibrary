---
name: db-verification-queries
description: Use when writing or reviewing safe verification SQL in .NET tests (row exists, COUNT, polling). Triggers "review my test SQL". Not for seeding or cleanup (db-connection).
disable-model-invocation: true
---

# QA — DB Testing Query Author (.NET 8)

Guardrails for the **SQL string itself** when a .NET 8 integration test reaches into the database to verify behaviour. The connection, seeder, and probe scaffolding live in `qa/dotnet/skills/db-testing/connection`; this skill owns *what the SQL is allowed to look like* — parameter-only binding, explicit column lists, safe `LIKE`, type-correct parsing, exists / not-exists / count assertions, a poller that re-runs the same safe query, and a hard refusal list for destructive verbs outside cleanup.

## First: does the API show this?

The API is the evidence, the database the exception. When a call can show the fact, the test reads it through the client and there is no SQL to
write. When none can, the project's own rule file names the case and its reason before the probe exists; without that line, propose it to the
user and write no query yet. In a review, a probe of something the API shows is a *major* finding.

The samples below stand on one such line: `refunds` is read because the finance export works from that table and no API returns it.

## Inputs needed (≤2 questions)

1. **Engine + client**: Postgres + Dapper/Npgsql (default), SQL Server + Dapper/`Microsoft.Data.SqlClient`, or SQLite?
2. **Assertion shape**: exists / not-exists / single-row projection / count / poll-until-row-appears?

## Decision matrix

| Need | Use | Notes |
|---|---|---|
| "Row exists with these columns" | `QuerySingleOrDefaultAsync<TRow>` + record projection | Returns `null` if missing; compare the row with one literal record, which fails on `null` too. |
| "Exactly one row matches" | `QuerySingleAsync<TRow>` | Throws if zero or > 1 — surfaces fixture leaks immediately. |
| "No row matches" | `ExecuteScalarAsync<bool>` over `EXISTS (...)` | Cheaper than `COUNT(*)`; short-circuits. |
| "How many rows match" | `ExecuteScalarAsync<long>` over `SELECT COUNT(*)` | Always `long` (Postgres `bigint`); never `int`. |
| "Wait until row appears" | `WaitFor.Async` (below) | Re-runs the same parameterized query; never `Task.Delay` as the assertion. |
| Free-text contains | `LIKE @pattern ESCAPE '\'` + manual escape of `% _ \` | Treat user input as data; see `EscapeLike` below. |
| `IN (...)` of N values | `WHERE col = ANY(@ids)` (Postgres) / table-valued parameter (SQL Server) | Never interpolate the list. |
| Soft-delete check | Explicit `WHERE deleted_at IS NULL` | Don't rely on a view abstraction in tests. |

## Stack

- **Runtime**: .NET 8, NUnit 4.x
- **Clients**: Dapper (default), `Npgsql` / `Microsoft.Data.SqlClient` for raw `DbCommand` when Dapper is overkill
- **Connection**: shared `DbConnectionFactory` from `qa/dotnet/skills/db-testing/connection` — never `new NpgsqlConnection(...)` in the probe
- **Logging**: `Microsoft.Extensions.Logging` with structured templates — log the query *name*, not the query text with parameter values

## Parameterized read — the only allowed shape

```csharp
public sealed record RefundRow(Guid OrderId, long AmountMinor, string Currency);

public sealed class RefundDbProbe(DbConnectionFactory connections, ILogger<RefundDbProbe> logger)
{
    private const string FindSql =
        """
        SELECT order_id     AS OrderId,
               amount_minor AS AmountMinor,
               currency     AS Currency
        FROM   refunds
        WHERE  order_id = @orderId
        """;

    public async Task<RefundRow?> FindAsync(Guid orderId, CancellationToken ct = default)
    {
        await using NpgsqlConnection connection = await connections.OpenAsync(ct);
        logger.LogDebug("Probe {Probe} running for {OrderId}", nameof(FindAsync), orderId);

        return await connection.QuerySingleOrDefaultAsync<RefundRow>(
            new CommandDefinition(FindSql, new { orderId }, cancellationToken: ct));
    }
}
```

Rules baked in:
- Explicit column list — every column is named and aliased to the record property.
- Single parameter `@orderId`, bound through Dapper's anonymous object — no interpolation, no `+ orderId.ToString() +`.
- `Guid` stays a `Guid` end-to-end; never `.ToString()` it into SQL.
- `CommandDefinition` carries the `CancellationToken` — async all the way.

## Exists / not-exists assertions

A boolean fact is a probe method of its own, over `EXISTS`:

```csharp
public async Task<bool> HasRefundAsync(Guid orderId, CancellationToken ct = default)
{
    const string sql = "SELECT EXISTS (SELECT 1 FROM refunds WHERE order_id = @orderId)";

    await using NpgsqlConnection connection = await connections.OpenAsync(ct);
    return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { orderId }, cancellationToken: ct));
}
```

Not one `ExistsAsync(table, whereClause, parameters)` for every table: it takes SQL as strings, so the next caller can pass a value in them, and
the test then reads as SQL in place of a fact.

## `COUNT(*)` patterns

```csharp
public async Task<long> CountBookedAsync(Guid orderId, CancellationToken ct = default)
{
    const string sql =
        """
        SELECT COUNT(*)
        FROM   refunds
        WHERE  order_id = @orderId
          AND  status   = ANY (@bookedStatuses)
        """;

    await using NpgsqlConnection connection = await connections.OpenAsync(ct);
    return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
        sql,
        new { orderId, bookedStatuses = new[] { "BOOKED", "EXPORTED" } },
        cancellationToken: ct));
}
```

- Return type is `long` — Postgres `COUNT(*)` is `bigint`. Don't cast to `int`.
- Status list is bound as a parameter (`ANY (@bookedStatuses)`), never string-joined.

## Safe `LIKE` escaping

```csharp
public async Task<long> CountWithReferenceContainingAsync(string fragment, CancellationToken ct = default)
{
    const string sql =
        """
        SELECT COUNT(*)
        FROM   refunds
        WHERE  reference LIKE @pattern ESCAPE '\'
        """;
    string pattern = $"%{EscapeLike(fragment)}%";

    await using NpgsqlConnection connection = await connections.OpenAsync(ct);
    return await connection.ExecuteScalarAsync<long>(new CommandDefinition(sql, new { pattern }, cancellationToken: ct));
}

private static string EscapeLike(string raw) =>
    raw.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
```

The pattern is built in C# and then bound as one value. `%`, `_`, and `\` are escaped before binding so a fragment of `100%` doesn't accidentally match every row.

## Integer / `Guid` parsing

- `Guid orderId` flows as `Guid` — Npgsql maps to `uuid` natively. No `Guid.Parse` on values returned from the DB unless the column is `text` (smell — fix the schema).
- `long` for `bigint` columns. `int` for `integer`. On a positional record a mismatched type throws at materialisation, which is what we want.
- `DateTimeOffset` for `timestamptz`. `DateTime` is forbidden in probe records — the timezone ambiguity bites later. Npgsql hands Dapper a
  `DateTime`, so a positional record with a `DateTimeOffset` throws ("a constructor matching signature … is required"). Give a row with a timestamp
  `init` properties (`public DateTimeOffset RefundedAt { get; init; }`), where Dapper converts it.

## Wait-for-eventual-consistency poller

`WaitFor.Async`, from `qa/dotnet/skills/db-testing/connection`, is given the **same** safe probe method; the poller never builds SQL itself:

```csharp
RefundRow refund = await WaitFor.Async(
    ct => _refundDbProbe.FindAsync(order.Id, ct),
    row => row.OrderId == order.Id,
    timeout:  TimeSpan.FromSeconds(5),
    interval: TimeSpan.FromMilliseconds(100));
Assert.That(refund, Is.EqualTo(new RefundRow(order.Id, 15_000, "EUR")), "refund booked for the cancelled order");
```

It returns as soon as the row is there, and otherwise ends in a `TimeoutException` that names the row type, the window and the last row seen.
`Thread.Sleep` is forbidden; `Task.Delay` is only the pace of the poll, never the wait before an assertion.

## Refusal patterns — destructive verbs

If a generated or reviewed query contains any of the following **outside** the teardown registry, refuse and require an explicit cleanup path:

| Verb | Refused when | Allowed only in |
|---|---|---|
| `DROP TABLE` / `DROP SCHEMA` | Ever, in a test body | Never. Migrations own schema. |
| `TRUNCATE` | Inside a `[Test]` method | `[TearDown]` / `[OneTimeTearDown]` teardown registry; or Respawn from `qa/dotnet/skills/db-testing/connection`. |
| `DELETE` without `WHERE` | Anywhere | Never. `TRUNCATE` is the right primitive. |
| `UPDATE` without `WHERE` | Anywhere | Never. |
| `ALTER TABLE` | Test body | Migration only. |

The reviewer should produce the standard finding table (from `CLAUDE.md`) and mark these **blocker**.

## Examples

### Example 1 — one row, with these values

```csharp
[Test]
public async Task Should_BookTheFullRefund_When_APaidOrderIsCancelled()
{
    Order order = Orders.Paid().WithTotal(15_000, "EUR").Build();
    await _orderSeeder.SeedAsync(order);

    await _orderClient.CancelAsync(order.Id, HttpStatusCode.NoContent);

    RefundRow? refund = await _refundDbProbe.FindAsync(order.Id);
    Assert.That(refund, Is.EqualTo(new RefundRow(order.Id, 15_000, "EUR")), "refund booked for the cancelled order");
}
```

### Example 2 — no row

```csharp
[Test]
public async Task Should_BookNoRefund_When_TheOrderHasShipped()
{
    Order order = Orders.Shipped().Build();
    await _orderSeeder.SeedAsync(order);

    await _orderClient.CancelAsync(order.Id, HttpStatusCode.Conflict);

    bool hasRefund = await _refundDbProbe.HasRefundAsync(order.Id);
    Assert.That(hasRefund, Is.False, $"refund booked for shipped order {order.Id}");
}
```

### Example 3 — exactly N rows

```csharp
[Test]
public async Task Should_BookOneRefund_When_TheCancellationIsRepeated()
{
    Order order = Orders.Paid().Build();
    await _orderSeeder.SeedAsync(order);

    await _orderClient.CancelAsync(order.Id, HttpStatusCode.NoContent);
    await _orderClient.CancelAsync(order.Id, HttpStatusCode.NoContent);

    long bookedRefunds = await _refundDbProbe.CountBookedAsync(order.Id);
    Assert.That(bookedRefunds, Is.EqualTo(1), $"refunds booked for order {order.Id}");
}
```

## Anti-examples

**Blocker:** a value interpolated into the SQL, with no parameter.

```csharp bad
RefundRow refund = await connection.QuerySingleAsync<RefundRow>(
    $"SELECT * FROM refunds WHERE order_id = '{orderId}'");
```

**Blocker:** `DELETE` without `WHERE` in a test body.

```csharp bad
await connection.ExecuteAsync("DELETE FROM orders");
```

**Major:** `SELECT *` into `dynamic` hides what the assertion depends on.

```csharp bad
dynamic row = await connection.QuerySingleAsync<dynamic>("SELECT * FROM refunds WHERE order_id = @orderId", new { orderId });
```

**Major:** `int` for `COUNT(*)`.

```csharp bad
int count = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM refunds");
```

**Major:** a fixed wait before the assertion.

```csharp bad
await Task.Delay(5000);
RefundRow? refund = await _refundDbProbe.FindAsync(orderId);
```

**Blocker:** an `IN` list built with `string.Join`, which interpolates every value.

```csharp bad
string ids = string.Join(",", orderIds.Select(id => $"'{id}'"));
IEnumerable<RefundRow> rows = await connection.QueryAsync<RefundRow>($"SELECT order_id FROM refunds WHERE order_id IN ({ids})");
```

**Major:** a lazy load inside the assertion runs a second query nobody sees.

```csharp bad
Order order = await _db.Orders.FirstAsync(o => o.Id == orderId);
Assert.That(order.Customer.Name, Is.EqualTo("Alice"));
```

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `db-verification.md` and `automation.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- `LIKE` patterns are built in C# with `EscapeLike` before binding, with `ESCAPE '\'`; an `IN` list binds an array (`ANY (@ids)` on Postgres, a TVP on SQL Server).
- Probe classes take `ILogger<T>` by constructor; log the probe name and ids already trusted, with message templates (`{OrderId}`), and thread a `CancellationToken` through every call.
