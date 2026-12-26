---
name: patterns
description: Use when explaining a design pattern in C#/.NET (strategy, repository, command handler, CQRS). Triggers "strategy pattern in C#", "do I need MediatR". Not for scaffolding (patterns-apply).
disable-model-invocation: true
---

# .NET Design Patterns — Reference

What each pattern is for in C# / .NET, when it is earned, and when it is not. Three have a worked card here, each with a recipe in [`pattern-writer`](../pattern-writer/SKILL.md); the rest have one line in the table at the end.

**The answer is often "no pattern".** Name the need that exists in the code now. Without one, write the plain class.

A choice that is not about a pattern (a cache or an index, a queue, raw SQL, an exception, a lock) has its table in [`references/decision-guides.md`](references/decision-guides.md), with a worked decision and a finished report.

## Version policy

Detect the project's `<TargetFramework>` before answering. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. The samples use nothing newer than .NET 8, except the ids inside `Order.Place` (`Guid.CreateVersion7` is .NET 9+).

## Strategy

**Intent**: put interchangeable algorithms behind one interface, so the caller picks one by a key instead of a `switch`.

**When to use**:
- The same `switch` on a type or mode appears in more than one place
- New variants arrive regularly
- Every variant takes the same input and returns the same kind of result

**When NOT to use**:
- Two variants and no third expected: a `bool` or a second method is cheaper
- The variants need different inputs: the shared interface ends up bent to fit them

**Minimal example**: each strategy names its key, and the consumer gets them all and builds the lookup once.

```csharp
public interface IShippingStrategy
{
    ShippingMethod Method { get; }

    long FeeMinor(Parcel parcel);
}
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

A consumer that always wants the same variant takes it as a keyed service instead: `[FromKeyedServices("express")] IShippingStrategy shipping`.

**Common mistakes**:
- Resolving the strategy from `IServiceProvider` in business code. That is a service locator: the constructor no longer says what the class needs.
- An interface that grows. One operation is the norm.
- No defined answer for an unknown key. A variant nobody registered fails at run time, so a test covers it.

---

## Repository

**Intent**: give the application layer a collection-like view of stored data, so it does not know the storage.

**When to use**:
- The application layer may not reference EF Core, by the project's own layering
- One logical store sits over several sources (a database and an external API)

**When NOT to use**:
- To wrap a `DbContext` for tidiness. `DbSet<T>` is already a repository and `DbContext` a unit of work: inject the context.
- To make a query testable without a database. A fake repository says nothing about the SQL; the integration lane runs it on the real engine.

**Minimal example** (the interface is in [`pattern-writer`](../pattern-writer/SKILL.md)):

```csharp
public sealed class OrderRepository(OrdersDbContext db, TimeProvider clock) : IOrderRepository
{
    private const int MaxTake = 100;

    public Task<Order?> FindAsync(Guid id, CancellationToken ct) =>
        db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<Order>> RecentAsync(Guid customerId, int take, CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-30);
        return await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.PlacedAt >= since)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(ct);
    }

    public void Add(Order order) => db.Orders.Add(order);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
```

**Common mistakes**:
- No way to save. `Add` only stages the entity, so the interface carries `SaveAsync` and the handler calls it once at the end.
- Saving inside `Add`: two changes that belong together then commit apart.
- Returning `IQueryable<T>`, which hands EF's rules back to the caller, or an unbounded list.
- A generic `IRepository<T>` with `Find(Expression<...>)`: `DbContext` with extra steps.

---

## Handler

**Intent**: one class per use case, with one public method that takes the request and a `CancellationToken`.

**When to use**:
- An endpoint, controller or service has grown several use cases that share little
- The use case is started from more than one place (HTTP and a queue consumer)

**When NOT to use**:
- The endpoint makes one call. A handler that only forwards is a layer without a job.

**Minimal example**: a plain class, registered with `AddScoped<GetOrderHandler>()`. The endpoint takes it as a parameter, so "go to definition" leads straight to the code that runs.

```csharp
public sealed class GetOrderHandler(OrdersDbContext db)
{
    public Task<OrderListItem?> HandleAsync(GetOrder query, CancellationToken ct) =>
        db.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId && o.CustomerId == query.CustomerId)
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt))
            .FirstOrDefaultAsync(ct);
}
```

**Common mistakes**:
- One handler calling another: the dependency is hidden and the transaction boundary unclear. Extract the shared logic into a class both use.
- Business rules in a decorator. A decorator holds what is the same for every use case: logging, validation, a transaction.

**MediatR.** New work does not add it: an injected class needs no dispatcher. **A project already on MediatR keeps it**, and new handlers there follow its style. Report the licence once: from version 13 it is dual-licensed, RPL-1.5 or commercial, with a free edition for companies under $5M in yearly revenue that still needs a registered key ([announcement](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/)). Version 12.5.0 is Apache-2.0, so a major upgrade is a licence decision for the user, never a side effect.

---

## The other patterns

| Pattern | When it is earned | Where it is taught |
|---|---|---|
| Decorator | One concern (retry, cache, logging) wraps every call of an interface | `pattern-writer`, Decorator |
| Factory | Building the object needs a value known only at run time | `pattern-writer`, Factory |
| Specification | The same query conditions are combined differently in several places | `pattern-writer`, Specification |
| Options | Settings are read in more than one class | `pattern-writer`, Options pattern |
| Chain of Responsibility | Ordered steps that may each stop the request | `pattern-writer`, Pipeline; for HTTP it is middleware |
| CQRS | Reads and writes need different models. Separate handlers over one model are not CQRS | `backend/_shared/pattern-guide`, CQRS |
| Unit of Work | Never as a class of your own over EF Core: `DbContext` is one | `database-code`, transactions |
| Builder | Test data with four or more fields. Production code uses `required` members | `unit-testing`, Test data |
| Adapter | A vendor's types would otherwise spread through your code | `unit-testing`, "never substitute a type you don't own" |
| Observer | A second consumer must react without the publisher knowing it | `pattern-writer`, Module boundaries |
| Outbox | The same, and the event may not be lost in a crash | `concurrency`, `references/outbox-and-messaging.md` |
