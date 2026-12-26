---
name: failure-injection-testing
description: Use when writing fault-injection tests in Java/TestNG with Toxiproxy via Testcontainers to assert graceful degradation. Triggers "survive a slow database". Not for load (load-testing).
disable-model-invocation: true
---

# QA — Chaos / Fault-Injection Testing (Java 21 / Toxiproxy + Testcontainers + TestNG)

Scaffolds **fault-injection resilience tests** in Java against a deployed service and its dependencies, using
[**Toxiproxy**](https://github.com/Shopify/toxiproxy) — Shopify's TCP fault-injection proxy — stood up via the
Testcontainers `ToxiproxyContainer` and driven by the `toxiproxy-java` client. It is the **inverse** of every
happy-path skill in this library: the REST/gRPC authors assert *the dependency answered correctly*; a chaos test
**breaks the dependency on purpose and asserts the app under test copes**.

> **The discipline this skill encodes** — four ideas that separate a correct chaos test from a happy-path reflex:
>
> 1. **A chaos test does NOT assert the dependency works — it INJECTS a fault and asserts the app DEGRADES
>    GRACEFULLY.** The happy-path reflex "assert the call succeeded" is *exactly wrong* here. You add a
>    **toxic** (latency, bandwidth cap, `timeout`, `reset_peer`, sliced/partial response) to the dependency
>    connection and assert the app **retries / trips a circuit breaker / honors a timeout / serves a fallback** —
>    the failure-handling path normal tests never exercise.
> 2. **The proxy sits BETWEEN the app and the dependency — point the app at the proxy port, not the real
>    dependency.** This is the whole mechanism. Toxiproxy is a TCP proxy with a *listen* side (the app connects
>    here) and an *upstream* side (the real DB/API/broker). The app's connection string / base URL is rewired to
>    `toxiproxy.getHost():mappedPort` so **all** its traffic to that dependency flows through a fault point you
>    control. No proxy in the path → nothing to fault.
> 3. **Toxics are added and removed at runtime over the REST API — every test is a lifecycle.** `steady-state →
>    inject the toxic → assert degraded → remove the toxic → assert recovery.` Toxiproxy's control API (port 8474)
>    lets you mutate the fault mid-test via `proxy.toxics().latency(...)` / `.timeout(...)` and `toxic.remove()`, so
>    one test proves **both** that the app degrades under fault **and** that it heals once the fault clears (the
>    drain-then-assert lifecycle of `qa-java:realtime-stream-testing`, applied to faults).
> 4. **Assert the resilience PATTERN, not the fault.** The toxic is the *given*, not the assertion. Assert the
>    **behaviour it provokes**: the retry count, the circuit-breaker state transition (closed → open → half-open →
>    closed via resilience4j), the honored timeout (fails *fast*, not hangs), the fallback payload served. This is
>    what `qa-java:network-mocking` can *observe* but never *inject* — observe vs break.

## Decision matrix — fault scenario → toxic → what you assert

| You want to prove | Inject (toxic) | Assert (the resilience pattern) |
|---|---|---|
| **App survives a slow dependency** | `latency` (+ `jitter`), DOWNSTREAM | the call completes within the app's timeout via retry/fallback, OR fails *fast* — never hangs the request thread |
| **A timeout is honored (no hang)** | `timeout` (ms) or large `latency` > the app's deadline | the call fails as a *timeout* inside the app's budget; the user-facing path returns an error/fallback, not a 30s hang |
| **A circuit breaker opens under sustained failure** | `timeout` / `reset_peer` held across N calls | resilience4j breaker goes **CLOSED → OPEN**; subsequent calls short-circuit (`CallNotPermittedException`) without hitting the dependency |
| **The breaker recovers when the dependency heals** | inject, drive calls to OPEN, then **`toxic.remove()`** | after the wait window the breaker goes **OPEN → HALF_OPEN → CLOSED**; calls succeed again (idea #3 lifecycle) |
| **Retry-with-backoff fires the contracted number of times** | `reset_peer` / `timeout` on the first N attempts | the app makes exactly `maxAttempts` attempts (the first call counts), then succeeds or falls back |
| **A fallback is served, not an error page** | `timeout` / connection cut | the degraded response is the contracted fallback (cached value, default, friendly message) — assert its content |
| **A partial / garbled response is handled** | `slicer` (fragment the stream) or `limitData` (cut after N bytes) | the app surfaces a parse/IO error and recovers — does NOT persist a truncated record or corrupt state |
| **Bandwidth starvation degrades, not crashes** | `bandwidth` (KB/s) DOWNSTREAM | the app stays responsive (timeout/fallback) under a throttled backend dependency (distinct from device-network conditioning) |
| **Probabilistic / flappy faults** | any toxic with `setToxicity` below 1 | an invariant that holds whichever connections fail: no order is lost, none is stored twice |

## Stack

- Java 21, Gradle (Kotlin DSL), **TestNG** (the global default Java runner) + **Allure TestNG**
- **Testcontainers 2** — `org.testcontainers:testcontainers-toxiproxy` (the `ToxiproxyContainer` module) + the dependency
  module (e.g. `testcontainers-postgresql`, `testcontainers-kafka`). On 1.x the artifacts are `org.testcontainers:toxiproxy` and
  `:postgresql`, and both classes are in `org.testcontainers.containers`
- **toxiproxy-java** (`eu.rekawek.toxiproxy:toxiproxy-java`) — `ToxiproxyClient`, `Proxy`, `proxy.toxics()`,
  `ToxicDirection`
- **resilience4j** (`io.github.resilience4j:resilience4j-circuitbreaker` / `-retry` / `-timelimiter`) — the
  resilience patterns under test; assert their state/metrics (or assert your own retry/circuit code's effects)
- Layout: `src/test/java/<dep>/` (the fault tests), `src/test/java/support/chaos/` (the `ChaosProxy` fixture +
  `BaseChaosTest` container lifecycle)

```kotlin
dependencies {
    testImplementation(platform("org.testcontainers:testcontainers-bom:2.0.5"))
    testImplementation("org.testcontainers:testcontainers-toxiproxy")
    testImplementation("org.testcontainers:testcontainers-postgresql")
    testImplementation("eu.rekawek.toxiproxy:toxiproxy-java:2.1.11")
    testImplementation("io.github.resilience4j:resilience4j-circuitbreaker:2.4.0")
    testImplementation("org.testng:testng:7.12.0")
    testImplementation("org.awaitility:awaitility:4.4.1")
    testImplementation("io.qameta.allure:allure-testng:3.0.0")
}
```

> **Why a proxy and not a mock?** A mock (e.g. WireMock) makes the *dependency* return a canned
> error at the application layer; a Toxiproxy toxic faults the *transport* — latency, a dropped TCP connection, a
> half-sent response — the failures that exercise socket timeouts, connection pools, and retry/circuit code. Mock
> when you control the contract and want a specific status; **fault-inject when you want to prove the app survives
> the network/dependency misbehaving**. They compose: a WireMock upstream behind a Toxiproxy listener faults the
> transport to a controllable contract.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **The fault injector — `support/chaos/ChaosProxy.java`**; **The mechanism — proxy BETWEEN app and dependency (idea #2)**; **Retry count**; **Probabilistic faults — `toxicity`**; **Partial / garbled response — `slicer` / `limitData`**.

The samples test an `OrderService` that waits at most 2 s for its database, makes four attempts behind a breaker, and
queues an order it cannot store. The contracted fallback is therefore a receipt that says `QUEUED`.

## Inject-a-fault, assert-degradation (idea #1)

With no toxic the order is confirmed; **with the toxic injected the app must fail fast or fall back — never hang**.
Inject more latency than the app's own deadline (5 s against 2 s), and assert the *degraded behaviour*, not the fault.

```java
package db;

import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;
import support.chaos.BaseChaosTest;

import java.time.Duration;
import java.time.Instant;

public class SlowDatabaseTest extends BaseChaosTest {
    private OrderService orderService;

    @BeforeMethod(alwaysRun = true)
    public void startApplication() {
        orderService = new OrderService(proxiedJdbcUrl());
    }

    @Test(groups = {"resilience", "critical"})
    public void Should_QueueTheOrder_When_TheDatabaseIsTooSlow() throws Exception {
        CHAOS.injectLatency(5_000);
        Instant start = Instant.now();

        OrderReceipt receipt = orderService.place("sku-1");

        Duration wait = Duration.between(start, Instant.now());
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(receipt.status(), OrderStatus.QUEUED, "order placed while the database is slow");
        softly.assertTrue(wait.toMillis() < 3_000, "the customer waited under 3 s, was " + wait);
        softly.assertAll();
    }
}
```

> The assertions are on the **timeout being honored + a fallback served**, not on the 5 s delay: "the call took 5 s" asserts
> the *fault*. A `TimeLimiter` stops waiting without stopping a blocked JDBC call, so the driver needs a socket timeout of its
> own, or slow calls pile up threads.

## The full lifecycle — inject → degraded → heal → recovered (idea #3)

```java
@Test(groups = {"resilience", "critical"})
public void Should_ConfirmOrdersAgain_When_TheConnectionIsRestored() throws Exception {
    CHAOS.cutConnection();
    OrderReceipt duringTheCut = orderService.place("sku-1");
    Assert.assertEquals(duringTheCut.status(), OrderStatus.QUEUED, "order placed during the cut");

    CHAOS.heal();

    await("orders are confirmed again").atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofSeconds(1))
        .untilAsserted(() -> Assert.assertEquals(orderService.place("sku-1").status(), OrderStatus.CONFIRMED,
            "order placed after the connection is back"));
}
```

- The first assertion proves the fault reached the app. Without it a proxy nobody connects to passes the test.
- Recovery takes as long as the breaker's wait duration, so it is awaited on the real state; a failed wait prints the last
  status it saw. A `Thread.sleep` would guess.

## Assert the resilience PATTERN — circuit breaker via resilience4j (idea #4)

Hold a fault across several calls and assert the **circuit-breaker state machine**, not the fault. The test builds the
`CircuitBreaker` and hands it to the app's constructor. The calls that drive it past its threshold live in a flow, so no test
holds a loop:

```java
public final class OrderFlow {
    private final OrderService orderService;

    public OrderFlow(OrderService orderService) {
        this.orderService = orderService;
    }

    public void placeMany(String sku, int count) {
        for (int placed = 0; placed < count; placed++) {
            orderService.place(sku);
        }
    }
}
```

```java
package db;

import static org.awaitility.Awaitility.await;

import io.github.resilience4j.circuitbreaker.CircuitBreaker;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;
import support.chaos.BaseChaosTest;

import java.time.Duration;

public class CircuitBreakerTest extends BaseChaosTest {
    private CircuitBreaker breaker;
    private OrderService orderService;
    private OrderFlow orderFlow;

    @BeforeMethod(alwaysRun = true)
    public void startApplication() {
        breaker = CircuitBreaker.of("orders-db", OrderService.breakerConfig());
        orderService = new OrderService(proxiedJdbcUrl(), breaker);
        orderFlow = new OrderFlow(orderService);
    }

    @Test(groups = {"resilience", "critical"})
    public void Should_StopCallingTheDatabase_When_ItKeepsFailing() throws Exception {
        CHAOS.cutConnection();
        orderFlow.placeMany("sku-1", 10);

        OrderReceipt receipt = orderService.place("sku-1");

        SoftAssert softly = new SoftAssert();
        softly.assertEquals(breaker.getState(), CircuitBreaker.State.OPEN, "breaker after ten failed orders");
        softly.assertEquals(receipt.attempts(), 0, "database calls made for an order placed while the breaker is open");
        softly.assertAll();
    }

    @Test(groups = {"resilience", "critical"})
    public void Should_CloseTheBreaker_When_TheDatabaseHeals() throws Exception {
        CHAOS.cutConnection();
        orderFlow.placeMany("sku-1", 10);
        Assert.assertEquals(breaker.getState(), CircuitBreaker.State.OPEN, "breaker during the cut");

        CHAOS.heal();

        await("orders are confirmed again").atMost(Duration.ofSeconds(15)).pollInterval(Duration.ofSeconds(1))
            .untilAsserted(() -> Assert.assertEquals(orderService.place("sku-1").status(), OrderStatus.CONFIRMED,
                "order placed after the database is back"));
        Assert.assertEquals(breaker.getState(), CircuitBreaker.State.CLOSED, "breaker after the first good order");
    }
}
```

> The contract is the **state transition** (CLOSED → OPEN → HALF_OPEN → CLOSED) and the **short-circuit**: in OPEN the
> call never reaches the proxy. By default a breaker leaves OPEN only when a call arrives after the wait duration, so the poll
> places orders; reading the state alone would wait for ever. HALF_OPEN closes after
> `permittedNumberOfCallsInHalfOpenState` calls (10 by default); this app sets 1.

## The boundary — functional fault-injection vs production chaos engineering

A deterministic toxic on a dependency connection, asserted against the app's resilience code, in CI. Faults in a **live** cluster
(pod kills, node drain, a GameDay on prod) are chaos engineering, out of scope: flag it and point at Gremlin, Litmus or Chaos Mesh.

## Anti-patterns

- **Asserting the dependency works (or asserting the fault).** "The call succeeded" / "the call took 5s" proves
  nothing about resilience. *Fix:* assert the app's **degraded behaviour** — retry count, breaker state, honored
  timeout, fallback content.
- **Pointing the app at the real dependency instead of the proxy.** No proxy in the path → the toxic reaches
  nothing. *Fix:* rewire the app's connection string / base URL / bootstrap server to `CHAOS.host():CHAOS.port()`, and assert the degraded state once.
- **Injecting a toxic and never removing it.** You prove degradation but not **recovery**, and you leak the fault
  into the next test. *Fix:* run the full lifecycle — `heal()` then assert recovery; `BaseChaosTest` heals in an `@AfterMethod(alwaysRun = true)`.
- **`Thread.sleep` to wait for the breaker to open/close or the dependency to "settle".** Banned by CLAUDE.md and
  flaky. *Fix:* **Awaitility** `await().atMost(...).untilAsserted(...)` on the real state (breaker state, a
  successful call).
- **A `latency` so small it doesn't exceed the app's timeout** (or so large the suite hangs). *Fix:* inject a
  latency *deliberately past* the app's deadline; bound the test with the app's own timeout + Awaitility, never an
  open-ended wait.
- **Faulting the wrong direction.** `DOWNSTREAM` faults dependency→app responses; `UPSTREAM` faults app→dependency
  requests. *Fix:* pick the `ToxicDirection` that matches the failure you mean to simulate.
- **One Toxiproxy/dependency per `@Test` method.** Slow and churns ports. *Fix:* `static final` containers on
  one `Network`, which nothing stops by hand; reset toxics (`heal()`) between tests, not the containers.
- **Raw `proxy.toxics().timeout(...)` in a `@Test`.** *Fix:* wrap all toxic wiring in `ChaosProxy` with intent names.

## Examples

**Composing with the dependency families.** The thing you fault is stood up by Testcontainers
(`ToxiproxyContainer` next to a `PostgreSQLContainer` / `KafkaContainer` on a shared `Network`); the dependency
itself is exercised happy-path by `qa-java:db-testcontainers` / `qa-java:messaging-testing`. Chaos adds the proxy in
front and asserts the resilience layer. A data-driven fault matrix (toxic × parameter) binds cleanly via `qa-java:data-driven-testing`.
