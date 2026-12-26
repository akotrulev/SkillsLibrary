---
name: patterns-apply
description: Use when scaffolding a design pattern into a C#/.NET repo (strategy, decorator, repository, command handler). Triggers "scaffold strategy in C#". Not for explanations (patterns).
disable-model-invocation: true
---

# .NET Design Patterns — Generator

Scaffolds pattern implementations into a .NET codebase. Each lands as constructor-injected services with nullable reference types on, immutable records where they fit, and tests beside the implementation. Hooks into the project's DI container.

## Version policy

**First act: detect the target project's `<TargetFramework>`** and key the generated code to it. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. The recipes use nothing newer than .NET 8, except the ids inside `Order.Place` (`Guid.CreateVersion7` is .NET 9+).

## Inputs needed

1. **Pattern** to scaffold (Strategy, Decorator, Repository, Specification, Factory, Handler, Options, Pipeline)
2. **Domain** + **concrete variants** (for Strategy: which algorithms; for Decorator: which behavior)
3. **Target project** and folder layout (`Application/` vs `Domain/` vs `Infrastructure/` — Onion / Clean Arch boundaries)
4. **DI container** in use (`Microsoft.Extensions.DependencyInjection`, Autofac, etc.) — Microsoft default unless told otherwise
5. **Existing call site** to refactor (paste or path) — anchors the rename / extraction

## Generation steps (per pattern)

### Strategy

1. Define the interface: the key each strategy answers to, and one operation. Make the operation async only when a strategy does I/O
2. One file per strategy, beside the consumer
3. Register each under the same interface
4. Replace the `switch` at the call site with the consumer below; inject it, never `IServiceProvider`
5. Test each strategy, and the consumer with a key nobody registered — conventions in `backend/dotnet/skills/unit-testing`

```csharp
services.AddSingleton<IShippingStrategy, StandardShipping>();
services.AddSingleton<IShippingStrategy, ExpressShipping>();
services.AddSingleton<ShippingQuotes>();
```

```csharp
public sealed class ShippingQuotes(IEnumerable<IShippingStrategy> strategies)
{
    private readonly Dictionary<ShippingMethod, IShippingStrategy> _byMethod = strategies.ToDictionary(s => s.Method);

    public long FeeMinor(ShippingMethod method, Parcel parcel) =>
        _byMethod.TryGetValue(method, out var strategy)
            ? strategy.FeeMinor(parcel)
            : throw new ArgumentOutOfRangeException(nameof(method), method, "No strategy is registered for this method.");
}
```

Two strategies with one key throw when the consumer is built. A strategy that needs a `DbContext` makes the whole family scoped, the consumer included.

### Decorator

1. The decorator implements the same interface and takes the inner instance through the constructor
2. Register the inner class as itself and the decorator as the interface, by hand as below. `Scrutor` (`services.Decorate<IFoo, LoggingFoo>()`, MIT) pays off once several are stacked
3. One concern per decorator: logging, retry, caching, validation or metrics
4. State the order. From the outside in: cache → retry → logging → the real one, so a hit skips the retries and every attempt is logged

```csharp
public sealed class RetryingPriceCatalog(
    IPriceCatalog inner, [FromKeyedServices("price-reads")] ResiliencePipeline retry) : IPriceCatalog
{
    public async Task<long?> FindPriceMinorAsync(Guid productId, CancellationToken ct) =>
        await retry.ExecuteAsync(async token => await inner.FindPriceMinorAsync(productId, token), ct);

    public Task ChangePriceAsync(Guid productId, long priceMinor, CancellationToken ct) =>
        inner.ChangePriceAsync(productId, priceMinor, ct);
}
```

```csharp
public static IServiceCollection AddPriceCatalog<TCatalog>(this IServiceCollection services)
    where TCatalog : class, IPriceCatalog
{
    services.AddResiliencePipeline("price-reads", pipeline => pipeline.AddRetry(new RetryStrategyOptions
    {
        ShouldHandle = new PredicateBuilder().Handle<TimeoutException>(),
        MaxRetryAttempts = 2,
        Delay = TimeSpan.FromMilliseconds(100),
        BackoffType = DelayBackoffType.Exponential,
        UseJitter = true,
    }));
    services.AddScoped<TCatalog>();
    services.AddScoped<IPriceCatalog>(provider =>
        ActivatorUtilities.CreateInstance<RetryingPriceCatalog>(provider, provider.GetRequiredService<TCatalog>()));
    return services;
}
```

**Only the read is retried.** A timeout does not say whether the work was done: a write that committed just before it would run twice, and an order would be placed twice. A write is retried only when the receiver recognises the repeat, through an idempotency key it stores with the result: `../concurrency/references/outbox-and-messaging.md`, "A create that clients repeat".

The pipeline comes from `Polly.Extensions`. A typed `HttpClient` needs no such decorator: its retries belong to the resilience handler on the client (`../concurrency/SKILL.md`, "Outbound calls"). EF Core has its own retry policy (`database-code`).

### Repository (only when there is a real abstraction need)

Do **not** wrap EF Core just to "have a repository". Only generate when:
- The application layer may not reference EF Core, by the project's own layering, OR
- There are multiple data sources behind one logical store (EF + API)

```csharp
public interface IOrderRepository
{
    Task<Order?> FindAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Order>> RecentAsync(Guid customerId, int take, CancellationToken ct);
    void Add(Order order);
    Task SaveAsync(CancellationToken ct);
}
```

`Add` stages and `SaveAsync` commits; the handler calls it once, at the end. Every list has a limit. The implementation is in [`pattern-guide`](../pattern-guide/SKILL.md).

### Specification

For query conditions combined in non-trivial ways (`active && in-region && not-recently-contacted`), generate `Specification<T>` with `And`/`Or`/`Not` composition over `Expression<Func<T, bool>>`, which EF Core can translate. Two or three fixed combinations are named query methods instead.

### Factory

When building an object needs a value known only at run time, inject a factory that holds the services and takes that value. Choosing between registered variants is Strategy, not Factory.

```csharp
public sealed class CsvExportFactory(TimeProvider clock)
{
    public CsvExport Create(Stream destination) => new(destination, clock);
}
```

Use the platform's own where there is one: `IHttpClientFactory`, `IDbContextFactory<T>`. Add an interface when a test must replace the product.

### Handler

One plain class per use case, injected directly. **It saves what it changed**: `Add` alone stores nothing, and nothing fails to tell you.

```csharp
public sealed class PlaceOrderHandler(OrdersDbContext db, TimeProvider clock)
{
    public async Task<Guid> HandleAsync(PlaceOrder command, CancellationToken ct)
    {
        var order = Order.Place(
            command.CustomerId, command.Currency, command.ExchangeRate, command.Lines, clock.GetUtcNow());
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return order.Id;
    }
}
```

- The command carries every value that changes the result, the currency included. The caller looks up prices and the exchange rate on the server; they are never bound from the request body.
- Register it with `services.AddScoped<PlaceOrderHandler>()`. The endpoint takes the handler as a parameter and passes its `CancellationToken`.

**When a second cross-cutting concern arrives** (logging and validation, say), give the handlers one interface and put each concern in a decorator:

```csharp
public interface ICommandHandler<in TCommand, TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken ct);
}
```

```csharp
services.AddScoped<ICommandHandler<RefundPayment, RefundResult>, RefundPaymentHandler>();
services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingHandler<,>));
```

`Decorate` is Scrutor's. It wraps the handlers registered above it, so it comes last.

**A project on MediatR keeps it:** write an `IRequestHandler<,>` and put cross-cutting work in its `IPipelineBehavior<,>`. Do not add MediatR to a project without it, and do not raise it past 12.x unasked: 13 changed the licence (`pattern-guide`, Handler).

### Options pattern

Replace scattered `IConfiguration["..."]` reads with strongly-typed options, validated at startup.

```csharp
public sealed class OrdersOptions
{
    [Required] public required string SupportEmail { get; init; }
    [Range(1, 1000)] public int MaxLines { get; init; } = 100;
}
```

```csharp
services.AddOptions<OrdersOptions>()
    .BindConfiguration("Orders")
    .ValidateDataAnnotations()
    .ValidateOnStart();
```

Inject `IOptions<OrdersOptions>` by default (one value for the life of the process), `IOptionsSnapshot<>` where each request must see a changed file, or `IOptionsMonitor<>` in a singleton that must.

### Pipeline / Chain of Responsibility

For HTTP (auth → throttle → validate → handle) use ASP.NET Core middleware or endpoint filters. For commands, stack decorators. In-process stages with a fixed order are a list of calls in one method; write a chain only when the stages are chosen at run time.

## Module boundaries

For a modular monolith built to be split later (the system plan skeleton's `Modules:` line) — one folder per module, one schema, one public surface, one architecture test. An existing codebase keeps the architecture it has; apply this to new modules only where the project already has module folders.

- **One public API per module.** `I<Module>Api` and its DTO records live in the module's root namespace (`Shop.Modules.Orders`); an entity never crosses it. Every other type is `internal` and sits in `Shop.Modules.Orders.Internal`. `internal` only stops a reach-in across assemblies, so a single-assembly monolith leans on the architecture test below; split a module into its own project when the compiler should enforce it.
- **One schema and one `DbContext` per module.** `modelBuilder.HasDefaultSchema("orders")` and `o.MigrationsHistoryTable("__EFMigrationsHistory", "orders")`. A module holds another module's id as a plain column — no navigation property to a foreign entity, no foreign key into its schema, no `Include` across modules.
- **A call between modules** is a constructor-injected `I<Other>Api`. **An event** is a record in the publisher's root namespace, raised through a plain in-process dispatcher, and only when a second consumer or "must not fail the publisher" earns it; no message bus. It lives in memory: a crash after the commit loses it. **An event that may not be lost is a row saved with the change**, the outbox: `../concurrency/references/outbox-and-messaging.md`, which also works inside one process.
- **One DI extension per module** (`AddOrdersModule`) and one test folder per module.
- **The architecture test** fails the build on a reach-in. It uses `TngTech.ArchUnitNET` with `TngTech.ArchUnitNET.NUnit`, loads the architecture once, and runs with the unit tests. (NetArchTest.Rules has had no release since 2021 — do not use it.) Match namespaces by pattern: `ResideInNamespace` compares the whole name, so a type in `Shop.Modules.Orders.Internal.Pricing` would pass unseen.

```csharp
public sealed class ModuleBoundaryTests
{
    private static readonly Architecture Architecture =
        new ArchLoader().LoadAssemblies(typeof(IOrdersApi).Assembly).Build();

    [TestCase("Billing", "Orders")]
    [TestCase("Orders", "Billing")]
    public void Should_NotDependOnInternals_When_ModuleCallsAnotherModule(string caller, string owner)
    {
        var callerTypes = Types().That().ResideInNamespaceMatching($@"^Shop\.Modules\.{caller}(\.|$)");
        var ownerInternals = Types().That().ResideInNamespaceMatching($@"^Shop\.Modules\.{owner}\.Internal(\.|$)");

        Types().That().Are(callerTypes).Should().NotDependOnAny(ownerInternals)
            .Because($"{caller} may use {owner} only through its public API")
            .Check(Architecture);
    }
}
```

Add one `TestCase` per ordered module pair when a module is added; the first contract task writes the fixture, and a later task that needs a new dependency calls the owner's public API instead of editing the test. A misspelled caller fails the test; a misspelled owner passes, so copy the names from the folders. The usings are `ArchUnitNET.Domain`, `.Loader`, `.NUnit` and `static ArchUnitNET.Fluent.ArchRuleDefinition`.

## Rules

The standards this skill's output must meet are the be-dotnet rule files, not a list here: `dotnet.md`. Read the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has not installed them (`/be-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Generation outputs

For every pattern, produce:

1. The contract, where the pattern has one, in `Domain/` or `Application/Contracts/`
2. Concrete implementations one per file in the matching `Application/<Pattern>/` or `Infrastructure/`
3. A DI extension `Add<Feature>(this IServiceCollection)` registering all of them
   - **In a modular monolith** the first scaffold also produces the module folders, the `I<Module>Api` per module, a `DbContext` with its schema each, and the architecture-test fixture (Module boundaries)
4. Unit-test fixture(s) for every logic-bearing type produced — **conventions, seams, and doubles policy live in `backend/dotnet/skills/unit-testing`** (NUnit + NSubstitute, `Assert.That` + `Assert.Multiple`). Once the pattern is reachable over HTTP, the contract/integration layer is the **peer** `qa-api-dotnet`'s

## Validation

After scaffolding, run the checks below once:

- `dotnet build` — 0 warnings (treat warnings as errors in `Directory.Build.props`)
- `dotnet test --no-build` — the generated tests must pass
- `dotnet format --include` over the scaffolded files, then `dotnet format --verify-no-changes` — no style drift
- Sweep call sites that the new pattern was supposed to replace; if any old `if`/`else` / `switch` chains remain, finish the refactor
