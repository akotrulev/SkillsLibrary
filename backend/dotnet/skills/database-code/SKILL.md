---
name: persistence
description: Use when setting up or refactoring .NET persistence with EF Core (DbContext, migrations, transactions, tuning). Triggers "set up EF Core", "this LINQ query is slow". Not for raw SQL (postgresql).
disable-model-invocation: true
---

# .NET — Persistence with EF Core

The library's default persistence layer for .NET — **.NET 10 LTS / EF Core 10 primary, .NET 11 STS / EF Core 11 supported**.

The samples are for PostgreSQL. **On SQL Server read [`references/sql-server.md`](references/sql-server.md) too**: its concurrency token, keyset paging and ids differ. **Several tenants in one database, or a record of who changed what:** [`references/tenancy-and-audit.md`](references/tenancy-and-audit.md).

## Version policy

**First act: detect the project's `<TargetFramework>`** and match the corresponding EF Core major (EF Core 10 ↔ net10.0, EF Core 11 ↔ net11.0). .NET 8 and 9, and EF Core 8 and 9 with them, are out of support since 2026-11-10: match the project's framework, report it as a finding, never start new work on it, never raise it unasked, and never flag the project for lacking a net10-only EF Core feature.

`Guid.CreateVersion7` exists from .NET 9; on .NET 8 use a database identity.

## Stack

- **EF Core 10 primary, EF Core 11 supported** — match the package major to the project's TFM
- Provider: `Npgsql.EntityFrameworkCore.PostgreSQL` (default per `data/postgresql`) or `Microsoft.EntityFrameworkCore.SqlServer` (per `data/sqlserver`)
- `Microsoft.EntityFrameworkCore.Design` for `dotnet ef` tooling
- Migrations via `dotnet ef migrations` (preferred) or DbUp for raw SQL projects

## DbContext design

```csharp
public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(OrdersDbContext).Assembly,
            type => type.Namespace == typeof(OrdersDbContext).Namespace);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<string>().HaveMaxLength(255);
}
```

- One `DbContext` per **bounded context**, sealed, with a primary constructor
- `OnModelCreating` only applies configurations. The namespace filter keeps out those of another context in the same assembly
- **No default precision for `decimal`.** A default of `(19, 4)` rounds 1.08765432 to 1.0877 without an error. Each property states its own (see Configurations)

## Entity types

```csharp
public sealed class Order
{
    private readonly List<OrderLine> _lines = [];

    private Order() { }

    public required Guid Id { get; init; }
    public required Guid CustomerId { get; init; }
    public required string Currency { get; init; }
    public required decimal ExchangeRate { get; init; }
    public required long TotalMinor { get; init; }
    public required DateTimeOffset PlacedAt { get; init; }
    public OrderStatus Status { get; private set; } = OrderStatus.Pending;
    public uint Version { get; private set; }
    public IReadOnlyList<OrderLine> Lines => _lines;

    public static Order Place(
        Guid customerId, string currency, decimal exchangeRate, IReadOnlyCollection<NewOrderLine> lines, DateTimeOffset now)
    {
        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            CustomerId = customerId,
            Currency = currency,
            ExchangeRate = exchangeRate,
            TotalMinor = lines.Sum(line => checked(line.UnitPriceMinor * line.Quantity)),
            PlacedAt = now,
        };
        order._lines.AddRange(lines.Select(line => new OrderLine
        {
            Id = Guid.CreateVersion7(now),
            ProductId = line.ProductId,
            Quantity = line.Quantity,
            UnitPriceMinor = line.UnitPriceMinor,
        }));
        return order;
    }

    public bool TryCancel()
    {
        if (Status != OrderStatus.Pending) return false;
        Status = OrderStatus.Cancelled;
        return true;
    }
}
```

- `required` + `init` for what is set once; a private setter and a method for what changes
- **Private parameterless constructor** for EF, a factory for everyone else
- **Private collection field** behind `IReadOnlyList<>`; never expose `List<T>`
- **Version 7 ids** grow with time, so inserts land at the end of the index; random ids scatter over it. A database identity is the other choice
- The caller passes `timeProvider.GetUtcNow()` as `now`; an entity never reads the clock

## Configurations

```csharp
public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table =>
            table.HasCheckConstraint("ck_orders_status", "status IN ('Pending', 'Paid', 'Cancelled')"));

        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.CustomerId).HasColumnName("customer_id");
        builder.Property(o => o.Currency).HasColumnName("currency").HasMaxLength(3);
        builder.Property(o => o.ExchangeRate).HasColumnName("exchange_rate").HasPrecision(18, 8);
        builder.Property(o => o.TotalMinor).HasColumnName("total_minor");
        builder.Property(o => o.PlacedAt).HasColumnName("placed_at");
        builder.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Version).IsRowVersion();

        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.CustomerId, o.PlacedAt, o.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("idx_orders_customer_id_placed_at_id");
    }
}
```

- **Snake_case columns, named indexes**, as in `data/_shared/schema-design`; check constraints for value sets
- **Concurrency token:** a `uint` with `IsRowVersion()` maps to PostgreSQL's `xmin` system column, which changes on every update. Give it no column name and no `byte[]` type: neither works
- **The index follows the query**: the equality column, then the sort columns in the query's direction, then the key as tie-breaker. It serves both pages below

Without a stated precision, SQL Server stores `decimal(18,2)`. One test covers the whole model. It needs no database; `UseNpgsql("Host=unused")` is enough to build the model:

```csharp
public void Should_state_a_precision_When_a_property_is_decimal()
{
    using var db = NewOfflineContext();

    var decimals = db.Model.GetEntityTypes()
        .SelectMany(entity => entity.GetFlattenedProperties())
        .Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(decimal))
        .ToList();

    Assert.That(decimals, Is.Not.Empty);
    Assert.That(decimals.Where(p => p.GetPrecision() is null), Is.Empty);
}
```

## Every new query names its index

1. **State the access path**: filter columns, sort, rows it matches, rows it returns
2. **Name the index that serves it, in the configuration and in your report**: equality columns, then the sort columns ending in the key, then a range on any other column. A foreign key that is filtered or cascaded on needs one; EF adds it for a relationship, not for a bare id column. Add no index that no query needs: each one slows every write
3. **Read the SQL** with `ToQueryString()`. It opens no connection and throws when EF cannot translate the query. Where the shape is easy to break, a unit test asserts the text
4. **Read the plan** when the table is large or the query hot: `EXPLAIN (ANALYZE, BUFFERS)` on a local database with realistic volume. Look for a sort, or many rows removed by a filter
5. **Build it without blocking writes**: see Migrations

Covering, filtered and unique indexes, and a measured example: [`references/query-shapes.md`](references/query-shapes.md). Theory: `data/postgresql/references/indexing.md`, `data/sqlserver/references/indexing.md`.

## Query patterns

Reads are untracked, project to a DTO and have a limit. Track only what you intend to save.

### Keyset pagination

The first page is the same query without the `LessThan` condition:

```csharp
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
```

- The caller runs `db.Orders.AsNoTracking().NextPage(...).ToListAsync(ct)`; a test calls `ToQueryString()` on the same method
- PostgreSQL compares `(placed_at, id) < (@p, @i)` as one row value and starts reading at that point of the index. `a < x OR (a = x AND b < y)` returns the same rows but reads and discards all earlier ones
- `ValueTuple.Create` is required: a tuple literal does not compile in an expression tree
- The sort ends in a unique column, or rows with equal times are skipped or repeated

### Other shapes

**Never query inside a loop** (N+1): project the children in the parent's query, or `Include` them to change an aggregate. In a trace N+1 is a fan of short identical spans under one parent.

[`references/query-shapes.md`](references/query-shapes.md) has the samples: children, split queries, tags, streaming, bulk load, parallel reads, query filters, raw SQL, compiled queries.

## Writes & concurrency

```csharp
public async Task<CancelOrderResult> CancelAsync(Guid id, CancellationToken ct)
{
    var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
    if (order is null) return CancelOrderResult.NotFound;
    if (!order.TryCancel()) return CancelOrderResult.NotPending;

    try
    {
        await db.SaveChangesAsync(ct);
        return CancelOrderResult.Cancelled;
    }
    catch (DbUpdateConcurrencyException)
    {
        return CancelOrderResult.Conflict;
    }
}
```

The token makes the save check that the row is unchanged since it was read; if not, EF throws `DbUpdateConcurrencyException`. The caller answers a conflict (409, or re-read and decide again); it never saves again blindly. This covers one request. When a person edits what an earlier request showed, that request returns `Version` and the write compares it, as below.

## ExecuteUpdate and ExecuteDelete

One SQL statement, nothing loaded: the choice for bulk changes and for a single guarded one. They **bypass the change tracker, `SaveChanges` interceptors and the concurrency token**, so:

- put the version in the `Where` when others write the same row
- check the affected count: 0 means someone else was first
- entities already tracked keep their old values; do not mix both ways on one row

```csharp
public async Task<bool> CancelVersionAsync(Guid id, uint version, CancellationToken ct)
{
    var cancelled = await db.Orders
        .Where(o => o.Id == id && o.Version == version && o.Status == OrderStatus.Pending)
        .ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, OrderStatus.Cancelled), ct);
    return cancelled == 1;
}
```

## Transactions

**One `SaveChangesAsync` is already a transaction.** Open one only when several statements must commit together, such as an `ExecuteUpdate` and a save. With `EnableRetryOnFailure` EF refuses a transaction opened outside its execution strategy, so the strategy runs the whole unit:

```csharp
public async Task<bool> ReplaceAsync(Guid id, uint version, Order replacement, CancellationToken ct)
{
    var strategy = db.Database.CreateExecutionStrategy();
    return await strategy.ExecuteAsync(async token =>
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        if (!await CancelVersionAsync(id, version, token)) return false;

        db.Orders.Add(replacement);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return true;
    }, ct);
}
```

- **The block may run twice.** It holds no email, HTTP call or publish; those go through an outbox (`../concurrency/SKILL.md`)
- Clear the tracker, or create a context, at the start of each attempt: a change the failed attempt saved is marked unchanged and is not written again
- A commit can succeed while its answer is lost. The version check then makes the second run return `false`, a conflict to re-read, instead of writing twice. Without such a check use `ExecuteInTransactionAsync` with `verifySucceeded`

## Migrations

```bash
dotnet ef migrations add AddOrderExchangeRate
dotnet ef migrations script --idempotent --output artifacts/migrations.sql
dotnet ef migrations bundle --output artifacts/efbundle
```

Each takes `--project` (where the `DbContext` is) and `--startup-project` (the API).

- **`dotnet ef database update` is only for a local database this session created.** A shared environment gets the idempotent script (SQL that someone reviews) or the bundle, applied by its pipeline before the deploy. Never run either against it yourself: put the command in the report
- No `Database.Migrate()` at startup
- Under source control, one logical change each, reviewed as SQL
- **An index on a table in use is a migration of its own.** On PostgreSQL `IsCreatedConcurrently()` on the index makes it `CREATE INDEX CONCURRENTLY`, outside the transaction. The idempotent script cannot carry it (`CONCURRENTLY` is refused inside its `DO` blocks): ship the bundle, or a plain script from the last applied migration (`script <from> <to>`). In raw SQL pass `suppressTransaction: true`. A failed build leaves an invalid index: drop it before the rerun. On SQL Server: `IsCreatedOnline()`
- Forward-only in production; a corrective migration beats `Down`

Cross-engine recipes: `data/_shared/migrations`.

## DI registration

```csharp
public static IServiceCollection AddOrdersPersistence(this IServiceCollection services, string connectionString)
{
    services.TryAddSingleton(TimeProvider.System);
    services.AddDbContext<OrdersDbContext>(options =>
        options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3)));
    return services;
}
```

`EnableSensitiveDataLogging` only in Development: it writes parameter values to the log. `AddDbContextPool` only after a measurement shows a gain; a pooled context must hold no state of its own.

## Rules

The standards this skill's output must meet are the be-dotnet rule files, not a list here: `dotnet-persistence.md`, plus `dotnet.md` for DI lifetimes and async. Read the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has not installed them (`/be-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Generation steps

1. Detect the target framework and matching EF Core major; confirm DB engine (Postgres / SQL Server), workload shape.
2. Generate the `DbContext`, the entities with their factories, and one configuration per entity with column names, precision, constraints, concurrency token and the index each query needs.
3. Add the test that every `decimal` states its precision.
4. Wire DI registration with `UseNpgsql` / `UseSqlServer`.
5. Add the first migration; review the SQL it generates.
6. Add the queries: untracked, projected, limited, each with its index named.
