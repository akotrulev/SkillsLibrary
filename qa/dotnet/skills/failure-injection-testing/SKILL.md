---
name: failure-injection-testing
description: Use when writing fault-injection tests in .NET/NUnit with Toxiproxy via Testcontainers to assert graceful degradation. Triggers "survive a slow database". Not for load (load-testing).
disable-model-invocation: true
---

# QA — Chaos / Fault-Injection Testing (.NET 10 / Toxiproxy + Testcontainers + NUnit)

Scaffolds **fault-injection resilience tests** in .NET against a deployed service and its dependencies, using
[**Toxiproxy**](https://github.com/Shopify/toxiproxy) — Shopify's TCP fault-injection proxy — stood up via the
`Testcontainers.Toxiproxy` `ToxiproxyContainer` and driven by the `ToxiproxyNetCore` client. It is the **inverse** of
every happy-path skill in this library: the REST/gRPC authors assert *the dependency answered correctly*; a chaos
test **breaks the dependency on purpose and asserts the app under test copes**.

> **The discipline this skill encodes** — four ideas that separate a correct chaos test from a happy-path reflex:
>
> 1. **A chaos test does NOT assert the dependency works — it INJECTS a fault and asserts the app DEGRADES
>    GRACEFULLY.** The happy-path reflex "assert the call succeeded" is *exactly wrong* here. You add a **toxic**
>    (latency, bandwidth cap, `Timeout`, `ResetPeer`, sliced/partial response) to the dependency connection and
>    assert the app **retries / trips a circuit breaker / honors a timeout / serves a fallback** — the
>    failure-handling path normal tests never exercise.
> 2. **The proxy sits BETWEEN the app and the dependency — point the app at the proxy port, not the real
>    dependency.** Toxiproxy is a TCP proxy with a *listen* side (the app connects here) and an *upstream* side (the
>    real DB/API/broker). The app's connection string / base URL is rewired to `container.Host:mappedPort` so
>    **all** its traffic to that dependency flows through a fault point you control.
> 3. **Toxics are added and removed at runtime over the REST API — every test is a lifecycle.** `steady-state →
>    inject → assert degraded → remove → assert recovery.` Toxiproxy's control API (port 8474) lets you mutate the
>    fault mid-test via `proxy.AddAsync(...)` / `client.ResetAsync()`, so one test proves **both** that the app
>    degrades under fault **and** that it heals once the fault clears.
> 4. **Assert the resilience PATTERN, not the fault.** Assert the **behaviour it provokes**: the retry count, the
>    Polly circuit-breaker state transition (Closed → Open → HalfOpen → Closed), the honored timeout (fails *fast*,
>    not hangs), the fallback payload served. This is what `qa-dotnet:network-mocking` can *observe* but
>    never *inject* — observe vs break.

## Decision matrix — fault scenario → toxic → what you assert

| You want to prove | Inject (toxic) | Assert (the resilience pattern) |
|---|---|---|
| **App survives a slow dependency** | `Latency` (+ `Jitter`), Downstream | the call completes within the app's timeout via retry/fallback, OR fails *fast* — never hangs |
| **A timeout is honored (no hang)** | `Timeout` (ms) or large `Latency` > the app's deadline | the call fails as a *timeout* inside the budget; the path returns an error/fallback, not a 30s hang |
| **A circuit breaker opens under sustained failure** | `Timeout` / `ResetPeer` held across N calls | the Polly breaker goes **Closed → Open**; later calls short-circuit (`BrokenCircuitException`) without hitting the dependency |
| **The breaker recovers when the dependency heals** | inject, drive calls to Open, then **heal** | after the break duration the breaker goes **Open → HalfOpen → Closed**; calls succeed again (lifecycle) |
| **Retry-with-backoff fires the contracted number of times** | `ResetPeer` / `Timeout` on the first N attempts | the app makes exactly 1 + `MaxRetryAttempts` attempts, then succeeds or falls back |
| **A fallback is served, not an error page** | `Timeout` / connection cut | the degraded response is the contracted fallback (cached value, default, friendly message) |
| **A partial / garbled response is handled** | `Slicer` (fragment) or `LimitData` (cut after N bytes) | the app surfaces a parse/IO error and recovers — does NOT persist a truncated record or corrupt state |
| **Bandwidth starvation degrades, not crashes** | `Bandwidth` (KB/s) Downstream | the app stays responsive (timeout/fallback) under a throttled backend (distinct from device-network conditioning) |
| **Probabilistic / flappy faults** | any toxic with `Toxicity` below 1 | an invariant that holds whichever connections fail: no order is lost, none is stored twice |

## Stack

- .NET 10 (8/9 supported — match the project's TFM), **NUnit** + **Allure.NUnit**
- **Testcontainers .NET** — `Testcontainers.Toxiproxy` (the `ToxiproxyContainer`) + the dependency module (e.g.
  `Testcontainers.PostgreSql`)
- **ToxiproxyNetCore** — the async client the Testcontainers module is tested with: `Connection`, `Client`, `Proxy`, the
  typed toxics (`LatencyToxic`, `TimeoutToxic`, `ResetPeerToxic`, `BandwidthToxic`, `LimitDataToxic`, `SlicerToxic`),
  `ToxicDirection`, all in the namespace `Toxiproxy.Net`. The package *named* `Toxiproxy.Net` targets .NET Framework only.
- **Polly 8** (`Polly` / `Microsoft.Extensions.Http.Resilience`) — the resilience patterns under test, in the application
- Layout: `Tests/<Dep>/` (the fault tests), `Tests/Support/Chaos/` (the `ChaosProxy` fault injector + `BaseChaosTest`
  container lifecycle)

```xml
<!-- Tests.csproj (excerpt) -->
<ItemGroup>
  <PackageReference Include="Testcontainers.Toxiproxy" Version="4.17.0" />
  <PackageReference Include="Testcontainers.PostgreSql" Version="4.17.0" />
  <PackageReference Include="ToxiproxyNetCore" Version="1.0.50" />
  <PackageReference Include="Npgsql" Version="10.0.4" />
  <PackageReference Include="NUnit" Version="4.6.1" />
</ItemGroup>
```

> **Why a proxy and not a mock?** A mock (e.g. WireMock.Net) returns a canned error at the application layer; a toxic
> faults the *transport* (latency, a dropped connection, a half-sent response), which exercises socket timeouts,
> connection pools and Polly's pipelines. Mock when you want a specific status; **fault-inject to prove the app survives
> the network misbehaving**. They compose.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **The fault injector — `Support/Chaos/ChaosProxy.cs`**; **The mechanism — proxy BETWEEN app and dependency (idea #2)**; **Partial / garbled response — `Slicer` / `LimitData`**.

The samples test an `OrderService` that waits at most 2 s for its database, retries three times behind a breaker, and
queues an order it cannot store. The contracted fallback is therefore a receipt that says `Queued`.

## Inject-a-fault, assert-degradation (idea #1)

With no toxic the order is confirmed; **with the toxic injected the app must fail fast or fall back — never hang**.
Inject more latency than the app's own deadline (5 s against 2 s), and assert the *degraded behaviour*, not the fault.

```csharp
using System.Diagnostics;
using NUnit.Framework;
using Tests.Support.Chaos;

namespace Tests.Db;

[TestFixture]
public sealed class SlowDatabaseTests : BaseChaosTest
{
    private OrderService _orderService = null!;

    [SetUp]
    public void StartApplication() => _orderService = new OrderService(ProxiedConnectionString);

    [Test]
    public async Task Should_QueueTheOrder_When_TheDatabaseIsTooSlow()
    {
        await Chaos.InjectLatencyAsync(millis: 5_000);
        Stopwatch wait = Stopwatch.StartNew();

        OrderReceipt receipt = await _orderService.PlaceAsync("sku-1");

        Assert.Multiple(() =>
        {
            Assert.That(receipt.Status, Is.EqualTo(OrderStatus.Queued), "order placed while the database is slow");
            Assert.That(wait.Elapsed, Is.LessThan(TimeSpan.FromSeconds(3)), "time the customer waited");
        });
    }
}
```

> The assertions are on the **timeout being honored + a fallback served**, not on the 5s delay: "the call took 5s" asserts
> the *fault*. Polly's timeout is cooperative, so a driver that ignores the cancellation token overruns it, and the second
> assertion is what catches that.

## The full lifecycle — inject → degraded → heal → recovered (idea #3)

```csharp
[Test]
public async Task Should_ConfirmOrdersAgain_When_TheConnectionIsRestored()
{
    await Chaos.CutConnectionAsync();
    OrderReceipt duringTheCut = await _orderService.PlaceAsync("sku-1");
    Assert.That(duringTheCut.Status, Is.EqualTo(OrderStatus.Queued), "order placed during the cut");

    await Chaos.HealAsync();

    await Assert.ThatAsync(
        async () => (await _orderService.PlaceAsync("sku-1")).Status,
        Is.EqualTo(OrderStatus.Confirmed).After(10).Seconds.PollEvery(1).Seconds,
        "order placed after the connection is back");
}
```

- The first assertion proves the fault reached the app. Without it a proxy nobody connects to passes the test.
- Recovery takes as long as Polly's break duration, so it is awaited with NUnit's delayed constraint: it polls until the
  condition holds or the 10 s are over. A `Task.Delay` would guess.

## Assert the resilience PATTERN — circuit breaker via Polly (idea #4)

Hold a fault across several calls and assert the **circuit-breaker state machine**, not the fault. The state is read from
Polly's `CircuitBreakerStateProvider`, which the app sets on `CircuitBreakerStrategyOptions.StateProvider`. The calls that
drive the breaker past its threshold live in a flow, so no test holds a loop:

```csharp
public sealed class OrderFlow(OrderService orderService)
{
    public async Task PlaceManyAsync(string sku, int count)
    {
        for (int placed = 0; placed < count; placed++)
        {
            await orderService.PlaceAsync(sku);
        }
    }
}
```

```csharp
using NUnit.Framework;
using Polly.CircuitBreaker;
using Tests.Support.Chaos;

namespace Tests.Db;

[TestFixture]
public sealed class CircuitBreakerTests : BaseChaosTest
{
    private CircuitBreakerStateProvider _breaker = null!;
    private OrderService _orderService = null!;
    private OrderFlow _orderFlow = null!;

    [SetUp]
    public void StartApplication()
    {
        _breaker = new CircuitBreakerStateProvider();
        _orderService = new OrderService(ProxiedConnectionString, _breaker);
        _orderFlow = new OrderFlow(_orderService);
    }

    [Test]
    public async Task Should_StopCallingTheDatabase_When_ItKeepsFailing()
    {
        await Chaos.CutConnectionAsync();
        await _orderFlow.PlaceManyAsync("sku-1", count: 10);

        OrderReceipt receipt = await _orderService.PlaceAsync("sku-1");

        Assert.Multiple(() =>
        {
            Assert.That(_breaker.CircuitState, Is.EqualTo(CircuitState.Open), "breaker after ten failed orders");
            Assert.That(receipt.Attempts, Is.Zero, "database calls made for an order placed while the breaker is open");
        });
    }

    [Test]
    public async Task Should_CloseTheBreaker_When_TheDatabaseHeals()
    {
        await Chaos.CutConnectionAsync();
        await _orderFlow.PlaceManyAsync("sku-1", count: 10);
        Assert.That(_breaker.CircuitState, Is.EqualTo(CircuitState.Open), "breaker during the cut");

        await Chaos.HealAsync();

        await Assert.ThatAsync(
            async () => (await _orderService.PlaceAsync("sku-1")).Status,
            Is.EqualTo(OrderStatus.Confirmed).After(15).Seconds.PollEvery(1).Seconds,
            "order placed after the database is back");
        Assert.That(_breaker.CircuitState, Is.EqualTo(CircuitState.Closed), "breaker after the first good order");
    }
}
```

> The contract is the **state transition** (Closed → Open → HalfOpen → Closed) and the **short-circuit**: in Open the
> call never reaches the proxy. A breaker leaves Open only when a call arrives after the break duration, so the poll
> places orders; reading the state alone would wait for ever.

## Retry count — assert exactly the contracted attempts

`MaxRetryAttempts` counts the retries **after** the first call, so 3 means four attempts. The number comes from what the
app reports (here its receipt), or from Polly's `resilience.polly.strategy.attempt.duration` metric.

```csharp
[Test]
public async Task Should_QueueTheOrderAfterThreeRetries_When_ConnectionsAreReset()
{
    await Chaos.CutConnectionAsync();

    OrderReceipt receipt = await _orderService.PlaceAsync("sku-1");

    Assert.That(receipt, Is.EqualTo(new OrderReceipt(OrderStatus.Queued, Attempts: 4)), "receipt after every attempt was reset");
}
```

## Probabilistic faults — `Toxicity` for flappy dependencies

Toxiproxy throws the dice once per connection, so "every order is confirmed" is a flaky assertion at any toxicity. Assert
what must hold **whichever** connections fail. At 70% and four attempts about one order in four fails every attempt, so a
batch of 20 exercises both the retries and the queue:

```csharp
[Test]
public async Task Should_StoreEveryOrderOnce_When_TheConnectionFlaps()
{
    await Chaos.CutConnectionAsync(toxicity: 0.7);
    await _orderFlow.PlaceManyAsync("sku-flappy", count: 20);
    await Chaos.HealAsync();

    await _orderService.StoreQueuedOrdersAsync();

    Assert.That(await _orderService.CountStoredAsync("sku-flappy"), Is.EqualTo(20), "stored orders after 20 were placed");
}
```

> A pooled connection keeps its throw for many calls, and a driver's silent reconnect throws twice:
> `ProxiedConnectionString` turns both off.

## The boundary — functional fault-injection vs production chaos engineering

This skill is **functional fault-injection inside a test**: a deterministic toxic on a dependency connection,
asserted against the app's Polly resilience pipelines, in CI. It is **not production chaos engineering** (Gremlin /
Litmus / Chaos Mesh injecting faults into a *live* cluster, with blast-radius control). "Run a GameDay on prod" or "kill
pods in the cluster" is out of scope — flag it and point at those platforms.

## Anti-patterns

- **Asserting the dependency works (or asserting the fault).** "The call succeeded" / "the call took 5s" proves
  nothing about resilience. *Fix:* assert the app's **degraded behaviour** — retry count, breaker state, honored
  timeout, fallback content.
- **Pointing the app at the real dependency instead of the proxy.** No proxy in the path → the toxic reaches
  nothing. *Fix:* rewire the app's connection string / base URL / bootstrap server to `Chaos.Host:Chaos.Port`, and assert the degraded state once.
- **Injecting a toxic and never removing it.** You prove degradation but not **recovery**, and you leak the fault
  into the next test. *Fix:* run the full lifecycle — `HealAsync()` then assert recovery; `BaseChaosTest` heals in `[TearDown]`.
- **`Task.Delay` / `Thread.Sleep` to wait for the breaker to open/close.** Banned by CLAUDE.md and flaky. *Fix:* a
  bounded condition-poll (`.After(10).Seconds.PollEvery(1).Seconds`) on the real state.
- **A `Latency` so small it doesn't exceed the app's timeout** (or so large the suite hangs). *Fix:* inject latency
  *deliberately past* the app's deadline; bound the test with the app's own timeout + a condition-poll.
- **Faulting the wrong direction.** `DownStream` faults dependency→app responses; `UpStream` faults app→dependency
  requests. *Fix:* pick the `ToxicDirection` that matches the failure you mean to simulate.
- **One Toxiproxy/dependency per `[Test]`.** Slow and churns ports. *Fix:* stand them up once in `[OneTimeSetUp]` on
  a shared network; reset toxics (`HealAsync()`) between tests, not the containers.
- **Raw `proxy.AddAsync(new TimeoutToxic …)` in a `[Test]`.** *Fix:* wrap all toxic wiring in `ChaosProxy` with intent names.
- **Treating this as production chaos engineering.** *Fix:* deterministic toxic in a test ≠ GameDay on a live
  cluster — route prod-chaos requests to Gremlin/Litmus/Chaos Mesh.
