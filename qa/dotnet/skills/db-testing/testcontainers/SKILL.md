---
name: db-testcontainers
description: Use when scaffolding .NET integration tests on a real database via Testcontainers. Triggers "spin up Postgres for these tests". Not for an existing DB (db-connection).
disable-model-invocation: true
---

# QA — DB Testing with Testcontainers (.NET)

Scaffolds NUnit fixtures that boot a real database container per fixture (or per assembly), run schema migrations once on startup, and reset row data between tests with Respawn. Optimised for `dotnet test` locally and in Azure Pipelines.

**The container is what the rule runs on, not what the test looks into.** The API is the evidence, the database the exception: a test here acts
and reads through the API. A seeder or probe is written only for a fact no API shows, named with its reason in the project's own rule file.
`qa/dotnet/skills/db-testing/connection` opens with that question.

## Inputs needed

Ask at most 2 questions; infer the rest.

1. Which engine? (Postgres / SQL Server / MongoDB / Redis — default Postgres)
2. Schema source: EF Core `DbContext` + migrations, FluentMigrator, raw SQL bootstrap, or Flyway image init?

Infer the rest from project layout: test framework (NUnit per global default), namespace, whether a `WebApplicationFactory` is already in use.

## Decision matrix

| Question | Default | Override when |
|---|---|---|
| Container scope | **Per fixture** (`[OneTimeSetUp]`) | Per-test only if tests cannot share an instance and Respawn cannot clean (e.g. schema mutation tests) |
| Image tag | **Pinned** (`postgres:17.2`, `mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04`) | Never `latest` — pin to the production version |
| Schema lifecycle | **Migrate once** in `[OneTimeSetUp]` | Re-migrate per test only when validating migration rollback |
| Row reset | **Respawn** between tests | Transactional rollback when the SUT can run inside one ambient TX; truncate when Respawn is unavailable (Mongo, Redis) |
| Connection string | **Injected** via `WebApplicationFactory.UseSetting` / `IConfiguration` | Never hardcoded; never echoed into logs |
| Parallelism | NUnit `LevelOfParallelism = 1` at fixture level | Higher parallelism only with one container per fixture *and* Respawn proven idempotent |

## Templates

### Fixture base — `IntegrationTests/Fixtures/PostgresFixture.cs`

NUnit lacks `IAsyncLifetime`, so use `[OneTimeSetUp]` + `[OneTimeTearDown]` with `ValueTask`/`Task`. Inherit fixtures from a common base.

```csharp
using IntegrationTests.DbClients;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NUnit.Framework;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;

namespace IntegrationTests.Fixtures;

public abstract class PostgresFixture
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17.2")
        .WithDatabase("appdb")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    private Respawner _respawner = null!;

    protected string ConnectionString => _container.GetConnectionString();
    protected DbConnectionFactory Connections { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartDatabaseAsync()
    {
        await _container.StartAsync();
        Connections = new DbConnectionFactory(ConnectionString);

        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        await using AppDbContext db = new(options);
        await db.Database.MigrateAsync();

        await using NpgsqlConnection connection = await Connections.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore = [new Table("__EFMigrationsHistory")],
        });
    }

    [SetUp]
    public async Task ResetRowsAsync()
    {
        await using NpgsqlConnection connection = await Connections.OpenAsync();
        await _respawner.ResetAsync(connection);
    }

    [OneTimeTearDown]
    public async Task StopDatabaseAsync()
    {
        await Connections.DisposeAsync();
        await _container.DisposeAsync();
    }
}
```

- **The container is an instance field.** NUnit makes one instance per fixture class, so each class gets its own database. A `static` one in this
  base is shared by every class that inherits it, and the first class to finish disposes it under the others.
- `DbConnectionFactory` is the one from `qa/dotnet/skills/db-testing/connection`, for the seeders and probes of a fixture that needs them.

Testcontainers 4.10+ takes the image in the builder's constructor; the parameterless constructor (and `.WithImage` after it) is `[Obsolete]`. Pin `Testcontainers.*` packages to one 4.x version (4.16.0 verified 2026-11).

### Assembly setup — `IntegrationTests/TestAssemblySetup.cs`

Every in-process host (`WebApplicationFactory`, `Host.CreateApplicationBuilder`) watches `appsettings*.json` for changes by default, and each watcher costs an inotify instance; on Linux CI agents a suite that starts dozens of hosts exhausts the per-user limit and fails with `The configured user limit (128) on the number of inotify instances has been reached`. Turn reload off once, before any host starts:

```csharp
using System.Runtime.CompilerServices;

namespace IntegrationTests;

internal static class TestAssemblySetup
{
    [ModuleInitializer]
    internal static void DisableConfigReload()
    {
        Environment.SetEnvironmentVariable("DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE", "false");
    }
}
```

The host reads `hostBuilder:reloadConfigOnChange` from its `DOTNET_`-prefixed environment, so this one variable covers every host the assembly creates; tests never edit config files at run time, so nothing is lost.

### Fixture that consumes the SUT via `WebApplicationFactory`

When the test exercises the HTTP surface, inject the container connection string into the SUT through `IConfiguration` — never mutate the service collection by hand.

```csharp
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace IntegrationTests.Fixtures;

public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:AppDb", connectionString);
        builder.UseEnvironment("Test");
    }
}
```

```csharp
using System.Net;
using IntegrationTests.Builders;
using IntegrationTests.Clients;
using IntegrationTests.Fixtures;
using IntegrationTests.Models;
using NUnit.Framework;

namespace IntegrationTests;

public sealed class TransactionTests : PostgresFixture
{
    private ApiFactory _factory = null!;
    private TransactionClient _transactionClient = null!;

    [OneTimeSetUp]
    public void StartApi()
    {
        _factory = new ApiFactory(ConnectionString);
        _transactionClient = new TransactionClient(_factory.CreateClient());
    }

    [OneTimeTearDown]
    public void StopApi()
    {
        _transactionClient.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task Should_BookTheTransactionOnce_When_TheRequestIsRepeated()
    {
        NewTransactionDto transaction = new TransactionBuilder().WithAmount(12.50m).Build();

        await _transactionClient.CreateAsync(transaction, HttpStatusCode.Created);
        await _transactionClient.CreateAsync(transaction, HttpStatusCode.OK);

        decimal balance = await _transactionClient.GetBalanceAsync(transaction.AccountId, HttpStatusCode.OK);
        Assert.That(balance, Is.EqualTo(12.50m), $"balance of account {transaction.AccountId}");
    }
}
```

- `TransactionClient` is the suite's typed client (`api-client-writer`) over the factory's in-memory `HttpClient`: RestSharp takes it in
  `new RestClient(httpClient)`.
- **The balance is read through the API**, although the database is one connection away.

### A service that is not .NET

There is no `WebApplicationFactory` for a service in another language: the service runs as a container on one network with its database, receives the connection string as an environment variable, and the suite reaches the database through the container's mapped port. The fixture, the migration and readiness waits and the log attachment are in [`api-project-setup/references/non-dotnet-service.md`](../../api-project-setup/references/non-dotnet-service.md).

### SQL Server variant

```csharp
private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
    .WithPassword("Str0ng!Passw0rd")
    .Build();
```

Use `DbAdapter.SqlServer` in `RespawnerOptions` and `SchemasToInclude = ["dbo"]`.

### MongoDB / Redis (no Respawn — clean explicitly)

```csharp
private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7.0").Build();

[SetUp]
public async Task EmptyCollectionsAsync()
{
    IMongoDatabase db = _mongoClient.GetDatabase("appdb");
    List<string> names = await (await db.ListCollectionNamesAsync()).ToListAsync();
    foreach (string name in names)
    {
        await db.GetCollection<BsonDocument>(name).DeleteManyAsync(FilterDefinition<BsonDocument>.Empty);
    }
}
```

`_mongoClient` is built once in `[OneTimeSetUp]`. The rows go, the collections stay: dropping a collection drops its unique indexes too.

Redis: `await redis.GetServer(...).FlushDatabaseAsync()` in `[SetUp]`.

### Custom wait strategy (only when the built-in module doesn't cover it)

```csharp
new ContainerBuilder("ghcr.io/myco/legacy-app:1.4.0")
    .WithPortBinding(8080, true)
    .WithWaitStrategy(Wait.ForUnixContainer()
        .UntilHttpRequestIsSucceeded(req => req.ForPort(8080).ForPath("/health")))
    .Build();
```

**Never** `Task.Delay` to wait for readiness — every Testcontainers module ships a correct wait strategy. Reach for a custom strategy only on a generic container.

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `db-verification.md` and `automation.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- One fixture base per engine; concrete `[TestFixture]` classes inherit it. The container is an instance field of the base: one per fixture class. One per assembly is acceptable when a `[SetUpFixture]` starts and disposes it, never a `static` field that a fixture disposes.
- Record the production version the tag is pinned to, with the date, and bump the tag in a dedicated PR.
- Migrate once in `[OneTimeSetUp]` with the same `DbContext` / Flyway / FluentMigrator that production runs; seed data every test needs after the migrations and exclude those tables from Respawn (`TablesToIgnore`).
- Respawn by default; transactional rollback only when the whole test, SUT included, runs in one ambient `TransactionScope`. Mongo / Redis: empty the collections or flush in `[SetUp]`.
- The connection string is read from `_container.GetConnectionString()` and injected with `WebApplicationFactory.UseSetting("ConnectionStrings:AppDb", ...)`.
- Default to serial fixtures (`[assembly: LevelOfParallelism(1)]`); to parallelize, one container per fixture, and prove Respawn isolation by running the suite twice in a row.
- On failure attach `await _container.GetLogsAsync()` to Allure (`postgres.log`); the publish step is `qa/reporting/dotnet/skills/test-reports`.
- Wait for the database with the module's built-in wait strategy; never mix in-memory and Testcontainers providers in one fixture.

## Generation steps

1. Read existing fixtures under `IntegrationTests/Fixtures/` (or equivalent) to match the project's namespace and base-class conventions.
2. Confirm the production schema source (EF Core `DbContext` path, FluentMigrator assembly, or raw SQL folder).
3. Generate:
   - `IntegrationTests/Fixtures/{Engine}Fixture.cs` (base class) — only if a sibling base doesn't already exist.
   - `IntegrationTests/Fixtures/{Resource}IntegrationTests.cs` (concrete fixture) inheriting from the base.
   - `IntegrationTests/IntegrationTests.csproj` updates: add `Testcontainers.PostgreSql` / `.MsSql` / `.MongoDb`, `Respawn`, `Microsoft.AspNetCore.Mvc.Testing` if HTTP surface is exercised.
4. Run `dotnet test IntegrationTests/IntegrationTests.csproj --filter "FullyQualifiedName~{Resource}IntegrationTests"` — expect green or a real assertion failure (not a setup crash).
5. Report the fixture, the pinned image tag and any fact that no API shows. A query for one follows `qa/dotnet/skills/db-testing/verification-queries`; its seed objects come from `qa/dotnet/skills/test-data-builder`.
