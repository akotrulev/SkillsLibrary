---
name: caching
description: Use when a .NET service caches data or responses (HybridCache, output caching, ETag, Redis as second level). Triggers "cache this query", "the cache is stale". Not for query tuning (persistence).
disable-model-invocation: true
---

# .NET — Caching

A cache trades freshness for speed, and every cached value is a second copy that can be wrong. **Prove the read is worth it, state how old it may be, then build the key, the lifetime and the invalidation together.** Strategies for any database are in `data/_shared/caching-patterns/SKILL.md`; Redis itself (memory, eviction, data types) is `data/redis`.

## Version policy

Read the target framework and the package versions already in the project. `HybridCache` is the package `Microsoft.Extensions.Caching.Hybrid`; the samples use 10.11.1 on .NET 10. A project that caches with `IMemoryCache`, `IDistributedCache` or FusionCache keeps doing so: add what it lacks from this page, and propose a move as its own change.

## Cache at all?

All three must hold. Otherwise do not cache, and say so in the report:

1. **The read repeats** with the same key within the lifetime
2. **Its cost is measured**, and it stays high after the query has its index. A slow query gets its index first: `../database-code/SKILL.md`, "Every new query names its index". A cache only hides it until the next miss
3. **Someone accepts a stated age**: "a price on screen may be 30 seconds old". No one to ask: take the shortest lifetime that still helps, and report it as an assumption

**Never cached:**

- a balance, a stock level or a price **used to decide a write**: read it from the database, in the transaction that writes
- an authorization decision, beyond a short lifetime stated next to it. Check access before the cache is read, never inside the fill
- secrets and access tokens: the token providers in the `auth0` and `cognito` skills keep theirs in memory
- an EF entity: cache a DTO. The JSON serializer drops what has no public setter, and nothing tracks the copy

## Which layer

| What repeats | Use | Note |
|---|---|---|
| Data read by many requests | **`HybridCache`** (default) | Local memory, plus Redis when configured |
| A whole response, equal for every caller | Output caching | The handler does not run on a hit |
| One client that polls | `ETag` / `If-None-Match` | Saves the body, not the query |
| A public file or response behind a CDN | `Cache-Control: public, max-age=…` | You cannot take it back: only for what may be old |
| The same call twice in one request | A field in a scoped service | No cache needed |

`IMemoryCache.GetOrCreateAsync` runs the fill once for **each** concurrent caller. `IDistributedCache` stores bytes and leaves that problem to you.

**Redis is the second level only when more than one replica runs**, or when a cold start is too expensive. It costs a network call, a serializer and a dependency that can fail.

## Data: `HybridCache`

```csharp
/// <summary>
/// Prices for display: up to 30 seconds old on another replica, and never older than 5 minutes.
/// An order reads its price from the database.
/// </summary>
public sealed class CachedPriceList(
    IPriceListSource source, HybridCache cache, CacheMetrics metrics, ILogger<CachedPriceList> logger)
{
    private static readonly HybridCacheEntryOptions Lifetime = new()
    {
        Expiration = TimeSpan.FromMinutes(5),
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    public async Task<PriceList> GetAsync(Guid tenantId, CancellationToken ct)
    {
        metrics.Read("price-list");
        return await cache.GetOrCreateAsync(
            Key(tenantId),
            async token =>
            {
                metrics.Filled("price-list");
                return await source.LoadAsync(tenantId, token);
            },
            Lifetime,
            cancellationToken: ct);
    }

    public async Task ForgetAsync(Guid tenantId)
    {
        try
        {
            await cache.RemoveAsync(Key(tenantId), CancellationToken.None);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogWarning(ex, "The price list of tenant {TenantId} may stay cached until it expires", tenantId);
        }
    }

    private static string Key(Guid tenantId) => $"v1:tenant:{tenantId}:price-list";
}
```

One class owns the key, the lifetime, the read and the removal of one cached value. Nobody else writes the key.

### Key

- **It names everything the value depends on**: the tenant always, the user when the value differs per user, the culture when text or format does. Without the tenant, one tenant's data answers another's request, and no query filter sees it
- **`v1` is the version of the value's shape.** Raise it when a property changes: Redis outlives the deployment, and old and new replicas run side by side
- Ids the system made, joined with a delimiter. No free text from a request: each new text is a new entry, and local memory has no limit by default
- A key over 1,024 characters or holding a control character is not cached: each call runs the fill, and only a log line says so

### Fill

- **One fill per key per process.** `HybridCache` makes concurrent callers wait for the first one. Ten replicas can still run ten fills, with or without Redis. When even that is too many, `data/_shared/caching-patterns` has refresh-ahead and locks
- **The fill serves several requests, so it holds nothing of one request.** It goes on after its first caller has left. A scoped `DbContext` is disposed by then: create one from `IDbContextFactory` inside the fill, and pass the tenant as an argument, not through `HttpContext`
- The fill uses the token it is given, not the caller's
- An exception is not cached; the next caller tries again. **A `null` is cached** like any other value, so a row created a moment later stays "missing" until the entry expires or is removed
- A value over 1 MB is logged and not stored. Cache a smaller projection

### Lifetime

Both values are set for each entry, from the accepted age. The default is 5 minutes for both, which nobody chose.

- **`LocalCacheExpiration`** is how long another replica shows the old value after a removal
- **`Expiration`** is the longest a value can be wrong when a removal is lost or came too early. **This is the age you promise**
- Many entries filled together expire together: where that hurts, vary `Expiration` by up to 20%, below the promised age

### Invalidation

```csharp
await db.SaveChangesAsync(ct);
await prices.ForgetAsync(command.TenantId);
```

- **After the commit, never inside the transaction.** Between an early removal and the commit, a reader puts the old value back. With an explicit transaction that means after `CommitAsync`, outside the execution strategy's block
- Remove; do not write the new value into the cache. Two writers can finish in the other order
- The write has succeeded, so a failed removal is logged, not thrown, and the caller's token is not passed: a client that disconnects must not keep the old value alive
- **It is not exact.** A fill that read the old row before the commit can store it after the removal. Only `Expiration` ends that
- Every path that changes the data removes the entry: jobs, imports and `ExecuteUpdate` too. If you cannot name them all, rely on a short lifetime

**What other replicas see** (the writer's replica sees the change at once):

| Removal | Redis | Other replicas, until |
|---|---|---|
| By key or tag | none | their own copy expires: `LocalCacheExpiration` |
| By key | yes | the same, then they read the new value |
| By tag | yes | **up to `Expiration`**: a replica reads a tag's removal time from Redis once and keeps it, so it takes the old Redis entry as valid |

So remove by key. A tag suits one replica, or a group whose keys cannot be listed when the promised age is `Expiration` anyway. Tags are matched whole: `RemoveByTagAsync("tenant*")` removes nothing, `"*"` removes everything.

### Registration

```csharp
public static IServiceCollection AddCaching(this IServiceCollection services, string? redis)
{
    services.AddMetrics();
    services.AddSingleton<CacheMetrics>();
    services.AddHybridCache();
    if (redis is null) return services;

    var connection = ConfigurationOptions.Parse(redis);
    connection.AbortOnConnectFail = false;
    connection.ConnectTimeout = 1000;
    connection.AsyncTimeout = 500;
    connection.BacklogPolicy = BacklogPolicy.FailFast;
    return services.AddStackExchangeRedisCache(options =>
    {
        options.InstanceName = "pricing:";
        options.ConfigurationOptions = connection;
    });
}
```

- `HybridCache` uses the registered `IDistributedCache` by itself. `AddDistributedMemoryCache` is ignored: it shares nothing
- `InstanceName` separates the services that share one Redis
- **The service works with Redis down, only slower.** `HybridCache` logs a failed read or write and runs the fill; a failed removal throws, which `ForgetAsync` handles
- **The four connection settings decide how much slower.** Measured with an address that does not answer, StackExchange.Redis 2.7.27: with the defaults every miss waited 6 seconds; with these the first waited 3 seconds and the next ones nothing. A Redis that stops answering after it connected cost each miss up to 1 second, so keep `AsyncTimeout` short
- Readiness does not check this Redis: an outage of the cache would become an outage of the service

`HybridCache` gives each caller its own copy, deserialized on each hit. For a large value that is read often, mark the type `sealed` and `[ImmutableObject(true)]` to share one instance; then nobody may change it.

## Responses: output caching

```csharp
services.AddOutputCache(options => options.AddPolicy(Tag, policy => policy
    .Expire(TimeSpan.FromSeconds(60))
    .SetVaryByQuery("currency")
    .Tag(Tag)));
```

- The endpoint takes the policy with `.CacheOutput(name)`; a write calls `IOutputCacheStore.EvictByTagAsync(tag, ct)` after its commit
- **`UseOutputCache()` stands after `UseCors()`, `UseAuthentication()` and `UseAuthorization()`.** Before them it answers without asking who is calling
- By default it stores only `200` answers to `GET` and `HEAD` that set no cookie and come from an anonymous request. Do not override that for signed-in callers: cache the data with `HybridCache` instead
- Name the query parameters that count. By default every one is in the key, so `?x=1`, `?x=2` … each make an entry
- The store is local to each replica. To share it: `Microsoft.AspNetCore.OutputCaching.StackExchangeRedis` with `AddStackExchangeRedisOutputCache`; it does not use `IDistributedCache`
- It answers `If-None-Match` with `304` by itself when the stored response has an `ETag`

## A client that polls: `ETag`

```csharp
public static IResult OkUnlessKnown<T>(this HttpContext http, uint version, T body)
{
    var tag = new EntityTagHeaderValue($"\"{version}\"");
    var response = http.Response.GetTypedHeaders();
    response.ETag = tag;
    response.CacheControl = new CacheControlHeaderValue { Private = true, NoCache = true };

    var known = http.Request.GetTypedHeaders().IfNoneMatch;
    return known.Any(sent => sent.Compare(tag, useStrongComparison: false))
        ? TypedResults.StatusCode(StatusCodes.Status304NotModified)
        : TypedResults.Ok(body);
}
```

- The version is the row's concurrency token. It must cover everything in the body: a token on the order does not change when only a line does
- `private, no-cache` lets the client keep its copy and makes it ask each time. `no-store` would switch the `304` off
- Access is checked first: a `304` also tells that the resource exists and has not changed

## Metrics

```csharp
_reads = meter.CreateCounter<long>("cache.reads", "{read}", "Reads of a cached value");
_fills = meter.CreateCounter<long>("cache.fills", "{fill}", "Reads that went to the source");
```

Both carry the name of the cache, never the key or the tenant. The hit ratio is `1 - fills / reads`. A low one means the key is too narrow, the lifetime too short, or the read does not repeat: remove the cache then. `HybridCache` itself publishes only event counters, for `dotnet-counters` (provider `Microsoft-Extensions-HybridCache`).

## Tests

A unit test uses the real `AddHybridCache()` with a stub source; it needs no Redis. A substitute for `HybridCache` would prove nothing about sharing. Four cases belong to every cached value: one load for concurrent callers, tenants kept apart, a write followed by the new value, a failed load tried again.

```csharp
public async Task Should_LoadOnce_When_ManyCallersArriveTogether()
{
    _source.Hold();
    var reads = Enumerable.Range(0, 50).Select(_ => _replica.PriceAsync(TenantA)).ToArray();
    _source.Answer();

    var prices = await Task.WhenAll(reads);

    Assert.That(prices, Is.All.EqualTo(100));
    Assert.That(_source.Loads, Is.EqualTo(1));
}
```

The stub holds its answer until all callers wait; no sleep. A fake `TimeProvider` alone does not expire the local copy: that follows `MemoryCacheOptions.Clock`. Output caching and `304` over HTTP are the `qa-api-dotnet` peer's.

## Rules

The standards are the be-dotnet rule file `dotnet-caching.md`, plus `dotnet.md`: the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has none (`/be-dotnet:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Answer "Cache at all?" with the measured cost and the accepted age. If one is missing, stop at the index or report the assumption
2. Pick the layer from the table; find out how many replicas run
3. Write the class that owns the value: key, lifetime with its reason, read, removal
4. Call the removal after the commit on every path that changes the data; list those paths in the report
5. Register it, with Redis only where step 2 asks for it
6. Add the two counters and the four tests
7. Report: the promised age, what other replicas see, the paths that invalidate

Read 2026-12-26: Microsoft's pages on `HybridCache`, output caching and in-memory caching; the source of `Microsoft.Extensions.Caching.Hybrid` 10.11.1 for tags, limits and failures; StackExchange.Redis configuration.
