---
name: db-connection
description: Use when .NET tests connect to a real database to seed fixtures, run read-only asserts and clean up. Triggers "connect our tests to Postgres". Not for container lifecycle (db-testcontainers).
disable-model-invocation: true
---

# QA — DB Testing Client (.NET 8)

Wires .NET 8 NUnit tests to talk to a **real** database — seed fixtures via builders (no inline raw SQL inserts duplicated across tests), run read-only assertion queries, wait for eventual consistency where it matters, and clean state safely. Pairs with `qa/dotnet/skills/db-testing/testcontainers` for the container lifecycle and `qa/dotnet/skills/db-testing/verification-queries` for SQL safety.

## First: does the API show this?

The API is the evidence, the database the exception. Answer this before writing a seeder or a probe:

1. **Can a call show the fact?** Then the test reads it through the client, and needs nothing from this page.
2. **Can calls bring the system into the state the test needs?** Then the test creates that state through the client.
3. **Neither?** The project's own rule file has to name the case and its reason. When it does not, propose the line to the user and write no
   probe or seeder yet.

The samples on this page stand on this line:

> Database: `refunds` is read by `RefundLedgerTests`. The finance export works from that table, and no API returns it. Those tests seed
> `orders` as `PAID`, because only the payment provider can bring an order there.

## Stack

- **Runtime**: .NET 8
- **Test runner**: NUnit 4.x
- **DB clients**:
  - **Dapper** (`Dapper`) — preferred for assertion queries; tiny surface, parameterized by default.
  - **Npgsql** / `Microsoft.Data.SqlClient` — raw `DbCommand` only when Dapper is overkill.
  - **EF Core read-only** (`AsNoTracking().AsQueryable()`) — when an `IQueryable` reads better than SQL for a specific projection assertion.
  - **`MongoDB.Driver`** — Mongo assertions.
- **Cleanup**: **Respawn** (default) for SQL engines; transactional rollback when the SUT fits in one ambient TX; `TRUNCATE … CASCADE` as a fallback.
- **Migration**: EF Core migrations (`Database.MigrateAsync()`) or FluentMigrator — applied once in `[OneTimeSetUp]` via `qa/dotnet/skills/db-testing/testcontainers`.

```
IntegrationTests/
├── Fixtures/
│   ├── PostgresFixture.cs           ← see qa/dotnet/skills/db-testing/testcontainers
│   └── RefundLedgerTests.cs
├── DbClients/
│   ├── DbConnectionFactory.cs       ← single connection-string source
│   └── RefundDbProbe.cs             ← read-only assertion queries
├── Builders/                         ← test data builders — see qa/dotnet/skills/test-data-builder
└── Seeders/
    └── OrderSeeder.cs                ← writes seeded rows via builders
```

## Connection management

One factory, one source of truth for the connection string. **Never** read the connection string in a test class.

```csharp
public sealed class DbConnectionFactory(string connectionString) : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource = NpgsqlDataSource.Create(connectionString);

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default) =>
        await _dataSource.OpenConnectionAsync(ct);

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();
}
```

Construct once in `[OneTimeSetUp]` (typically inside `PostgresFixture` from `qa/dotnet/skills/db-testing/testcontainers`) and inject into seeders / probes / SUT.

**Never** new `NpgsqlConnection` (or `SqlConnection`) in a `[Test]` method. Always go through the factory so the connection string lives in one place.

## Seeding fixtures via builders

Test data shape comes from `qa/dotnet/skills/test-data-builder`; the DB seeder takes the built shape and persists it. **Shape building and persistence stay separate** (the builder is pure; the seeder writes).

```csharp
public sealed class OrderSeeder(DbConnectionFactory connections)
{
    private const string InsertSql =
        """
        INSERT INTO orders (id, customer_id, status, total_minor, currency, placed_at)
        VALUES (@Id, @CustomerId, @Status, @TotalMinor, @Currency, @PlacedAt)
        """;

    public async Task SeedAsync(Order order)
    {
        await using NpgsqlConnection connection = await connections.OpenAsync();
        await connection.ExecuteAsync(
            InsertSql,
            new { order.Id, order.CustomerId, order.Status, order.TotalMinor, order.Currency, order.PlacedAt });
    }
}
```

The builder shapes the order, the seeder writes it, the system under test acts through its API, and the probe reads the one fact the API
does not show:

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

## Read-only assertion queries — DB probes

A **probe** is a small read-only class with one method per fact a test needs. Its row record holds the columns the test asserts, so a test
compares the whole row with one literal, and a missing row fails the same assertion.

```csharp
public sealed record RefundRow(Guid OrderId, long AmountMinor, string Currency);

public sealed class RefundDbProbe(DbConnectionFactory connections)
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
        return await connection.QuerySingleOrDefaultAsync<RefundRow>(
            new CommandDefinition(FindSql, new { orderId }, cancellationToken: ct));
    }
}
```

Probe rules:
- **Read-only** — probes never write. Writes go through the SUT or a seeder.
- **Project explicit columns** — no `SELECT *`. The probe's record type documents what the test cares about.
- **Parameterized** — every value is a parameter; no string concatenation.
- **One method per fact**, named for it: `FindAsync`, `CountBookedAsync`, `HasAuditEventAsync`.

## Waiting for eventual consistency

Async write flows (CDC, outbox → projection, message queue) don't surface the new row instantly. Poll the probe until the row is there:

```csharp
public static class WaitFor
{
    public static async Task<T> Async<T>(
        Func<CancellationToken, Task<T?>> probe,
        Func<T, bool>                     predicate,
        TimeSpan                          timeout,
        TimeSpan                          interval,
        CancellationToken                 ct = default) where T : class
    {
        T? last = null;
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            last = await probe(ct);
            if (last is not null && predicate(last)) return last;
            await Task.Delay(interval, ct);
        }
        throw new TimeoutException($"No {typeof(T).Name} met the condition within {timeout}. Last seen: {last}");
    }
}
```

```csharp
RefundRow refund = await WaitFor.Async(
    ct => _refundDbProbe.FindAsync(order.Id, ct),
    row => row.OrderId == order.Id,
    timeout:  TimeSpan.FromSeconds(5),
    interval: TimeSpan.FromMilliseconds(100));
Assert.That(refund, Is.EqualTo(new RefundRow(order.Id, 15_000, "EUR")), "refund booked for the cancelled order");
```

- **The condition is "the row is there", not "the amount is right"**: a wrong amount then fails the assertion at once, with both rows in the
  message, in place of a timeout.
- Five seconds suit projection lag in a local environment; raise it in CI if needed. `Task.Delay` is only the pace of the poll. A bare
  `Task.Delay(5000)` before the assertion is a fixed wait.

## Cleanup strategies

| Strategy | When | Notes |
|---|---|---|
| **Respawn** | Default for SQL engines | `await _respawner.ResetAsync(connection)` in `[TearDown]`. Keeps the schema, deletes every row, so only on a database the suite owns. |
| **Transactional rollback** | SUT runs inside one ambient transaction (e.g. `TransactionScope`) | `[TearDown]` rolls back; fastest. Doesn't work across HTTP boundaries. |
| **`TRUNCATE … CASCADE`** | Respawn unavailable (e.g. specific Mongo / Redis flows) | Targeted, fast, explicit. List tables in dependency order. |
| **Per-test database** | Cross-test mutation is unavoidable (schema migrations, multi-tenant) | Slowest; reserve for the few tests that need it. |

```csharp
private Respawner _respawner = null!;

[OneTimeSetUp]
public async Task CreateRespawner()
{
    await using NpgsqlConnection connection = await _connections.OpenAsync();
    _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
    {
        DbAdapter = DbAdapter.Postgres,
        SchemasToInclude = ["public"],
        TablesToIgnore = [new Table("__EFMigrationsHistory")],
    });
}

[TearDown]
public async Task ResetRows()
{
    await using NpgsqlConnection connection = await _connections.OpenAsync();
    await _respawner.ResetAsync(connection);
}
```

`Respawner.CreateAsync` reads the tables, so it runs after the migrations: on an empty schema it throws. `Table` is `Respawn.Graph.Table`.

Respawn keeps the schema; it just deletes rows. Schema migrations stay alive for the whole fixture.

## Mongo / Redis

Mongo: empty each collection in `[TearDown]`. Dropping the database or a collection takes its indexes with it, and a unique index is part of
what the tests prove.

```csharp
[TearDown]
public async Task EmptyCollections()
{
    List<string> names = await (await _mongo.ListCollectionNamesAsync()).ToListAsync();
    foreach (string name in names)
    {
        await _mongo.GetCollection<BsonDocument>(name).DeleteManyAsync(FilterDefinition<BsonDocument>.Empty);
    }
}
```

Redis: `FLUSHDB` is fine in test mode; never in shared environments.

## Connection-string secrets

- Connection string lives in `DbConnectionFactory`, sourced from the `WebApplicationFactory.UseSetting(...)` override (`qa/dotnet/skills/db-testing/testcontainers`) or `IConfiguration`.
- **Never** log the connection string.
- **Never** check connection strings into `appsettings.Test.json`. Use env vars / per-pipeline secret store.

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `db-verification.md` and `automation.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- `[OneTimeSetUp]` migrates the schema and initializes Respawn; rows are reset between tests.
- Integration fixtures are `[Parallelizable(ParallelScope.None)]` until the suite is verified for per-fixture isolation.
- Factories, seeders and probes are constructor-injected, never resolved from a `ServiceProvider` inside a test; probe rows are `sealed record`s; raw `INSERT`s go through a seeder backed by `qa/dotnet/skills/test-data-builder`.

## Generation steps

1. Ask the question at the top for each fact and each state. What the API shows leaves this list; what it does not needs its line in the project's rule file.
2. Confirm engine (Postgres default), schema-source (EF migrations / FluentMigrator), and which assertion queries each new test needs.
3. Add `DbConnectionFactory` if not present; wire it via DI in the fixture base.
4. For each case named there, scaffold an `<Aggregate>Seeder.cs` (write) and `<Aggregate>DbProbe.cs` (read), reusing builders from `qa/dotnet/skills/test-data-builder`.
5. Add the `WaitFor.Async` wait condition if the SUT involves async projections.
6. Pick a cleanup strategy (Respawn default); wire `[OneTimeSetUp]` / `[TearDown]`.
7. Run `dotnet test` — every test passes; no leaks between fixtures.
