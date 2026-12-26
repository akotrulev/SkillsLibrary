---
name: load-testing
description: Use when designing or writing Gatling load/performance tests in Java (average, spike, ramp). Triggers "write a Gatling test for endpoint X". Not for fault injection (failure-injection-testing).
disable-model-invocation: true
---

# QA — Performance Testing with Gatling (Java 21)

Authors Gatling 3.11+ simulations using the **Java DSL** against deployed services. Gatling is the right tool when the team strongly prefers a JVM-native author experience (shared DTOs / clients with the production Spring Boot project) and wants Gatling's expressive injection / scenario combinators. For all other cases default to k6 (`qa/typescript/skills/load-testing`).

## Stack

- **Runtime**: Java 21
- **Gatling**: 3.11+ Java DSL (`io.gatling.javaapi.*`) — modern Java-first; Scala remains supported but is no longer the default.
- **Build**: Gradle (Kotlin DSL) with `io.gatling.gradle` plugin.
- **Layout**: simulations live in `src/gatling/java/` (Gradle plugin convention); resources (feeder CSVs, request bodies) in `src/gatling/resources/`.

```
perf-tests/
├── build.gradle.kts            ← applies io.gatling.gradle
└── src/
    └── gatling/
        ├── java/
        │   └── com/example/orders/
        │       ├── OrdersSmokeSimulation.java
        │       ├── OrdersAverageSimulation.java
        │       ├── OrdersSpikeSimulation.java
        │       └── OrdersSoakSimulation.java
        └── resources/
            ├── feeders/
            │   └── order-ids.csv
            └── bodies/
                └── checkout.json
```

### Gradle Kotlin DSL

```kotlin
plugins {
    java
    id("io.gatling.gradle") version "3.16.1"
}

repositories { mavenCentral() }

gatling {
    systemProperties = mapOf(
        "baseUrl" to (System.getenv("BASE_URL") ?: "https://api-staging.yourco.com"),
        "authToken" to (System.getenv("AUTH_TOKEN") ?: "")
    )
}
```

Run: `./gradlew gatlingRun --simulation com.example.orders.OrdersAverageSimulation`.

- The `java` plugin is required: without it the Gatling plugin refuses to apply.
- There is one task, `gatlingRun`, and `--simulation` names the class. With several simulations and none named it asks on a terminal and **fails in CI** (`CI=true` or `--non-interactive`). `--all` runs every one of them, the soak included.
- 3.11.5 does not run on Gradle 9. From 3.17 `assertions(...)` is deprecated for `slos(...)`: it still works, and the run logs the replacement to paste.

## Average-load simulation

`src/gatling/java/com/example/orders/OrdersAverageSimulation.java`:

```java
package com.example.orders;

import io.gatling.javaapi.core.Simulation;
import io.gatling.javaapi.core.ScenarioBuilder;
import io.gatling.javaapi.http.HttpProtocolBuilder;

import java.time.Duration;
import java.util.concurrent.ThreadLocalRandom;

import static io.gatling.javaapi.core.CoreDsl.constantUsersPerSec;
import static io.gatling.javaapi.core.CoreDsl.details;
import static io.gatling.javaapi.core.CoreDsl.exec;
import static io.gatling.javaapi.core.CoreDsl.global;
import static io.gatling.javaapi.core.CoreDsl.rampUsersPerSec;
import static io.gatling.javaapi.core.CoreDsl.scenario;
import static io.gatling.javaapi.http.HttpDsl.http;
import static io.gatling.javaapi.http.HttpDsl.status;
import static java.net.HttpURLConnection.HTTP_OK;

public class OrdersAverageSimulation extends Simulation {

    private final HttpProtocolBuilder httpProtocol = http
        .baseUrl(System.getProperty("baseUrl"))
        .acceptHeader("application/json")
        .authorizationHeader("Bearer " + System.getProperty("authToken"));

    private final ScenarioBuilder ordersAverage = scenario("orders_average")
        .exec(session -> {
            int id = ThreadLocalRandom.current().nextInt(1, 6);
            return session.set("orderId", String.format("o-%03d", id));
        })
        .group("GET /orders/{id}").on(
            exec(http("get order")
                .get("/orders/#{orderId}")
                .check(status().is(HTTP_OK)))
        );

    {
        setUp(
            ordersAverage.injectOpen(
                rampUsersPerSec(5).to(50).during(Duration.ofMinutes(1)),
                constantUsersPerSec(50).during(Duration.ofMinutes(5)),
                rampUsersPerSec(50).to(0).during(Duration.ofSeconds(30))
            )
        )
        .protocols(httpProtocol)
        .assertions(
            details("GET /orders/{id}").responseTime().percentile(95.0).lt(300),
            details("GET /orders/{id}").responseTime().percentile(99.0).lt(800),
            global().failedRequests().percent().lt(0.5)
        );
    }
}
```

`injectOpen` with `constantUsersPerSec` / `rampUsersPerSec` is the **open-loop** profile — right for "we want N RPS regardless of VU performance". `injectClosed` is closed-loop (concurrency-targeted) — only use for fixed-concurrency models.

`group("…")` is the equivalent of k6's route tag — assertions targeted at `details("group name")` give per-route SLO gates.

## Smoke (1-minute PR gate)

```java
setUp(
    ordersSmoke.injectOpen(constantUsersPerSec(5).during(Duration.ofMinutes(1)))
)
.protocols(httpProtocol)
.assertions(
    details("GET /orders/{id}").responseTime().percentile(95.0).lt(400),
    global().failedRequests().percent().lt(0.1)
);
```

## Spike

```java
setUp(
    ordersSpike.injectOpen(
        constantUsersPerSec(10).during(Duration.ofMinutes(1)),
        rampUsersPerSec(10).to(500).during(Duration.ofSeconds(10)),
        constantUsersPerSec(500).during(Duration.ofMinutes(1)),
        rampUsersPerSec(500).to(10).during(Duration.ofMinutes(1))
    )
)
.protocols(httpProtocol)
.assertions(
    details("GET /orders/{id}").responseTime().percentile(95.0).lt(1500),
    global().failedRequests().percent().lt(1.0)
);
```

The four steps are the baseline, the spike, the hold and the recovery. The thresholds are looser than the average load's, and they are the promise made for a spike: a simulation without `assertions` cannot fail.

## Soak (4-hour endurance)

```java
setUp(
    ordersSoak.injectOpen(constantUsersPerSec(100).during(Duration.ofHours(4)))
)
.protocols(httpProtocol)
.assertions(
    details("GET /orders/{id}").responseTime().percentile(95.0).lt(300),
    global().failedRequests().percent().lt(1.0)
);
```

Watch the **slope** in the Gatling report — latency drifting upward over the 4 hours is the leak the soak is meant to catch.

## SLO-shaped assertions

Gatling's `assertions(...)` block is what fails the build:

| SLO | Assertion |
|---|---|
| p95 latency ≤ 300ms on a route | `details("group").responseTime().percentile(95.0).lt(300)` |
| Error rate < 0.5% overall | `global().failedRequests().percent().lt(0.5)` |
| Throughput ≥ 100 RPS on a route | `details("group").requestsPerSec().gt(100)` |

When any assertion fails, Gatling exits non-zero — the CI step fails the build automatically.

## Feeders (parameterized data)

```java
private final FeederBuilder<String> orderIds = csv("feeders/order-ids.csv").random();

private final ScenarioBuilder ordersAverage = scenario("orders_average")
    .feed(orderIds)
    .group("GET /orders/{id}").on(
        exec(http("get order").get("/orders/#{orderId}").check(status().is(HTTP_OK)))
    );
```

CSV at `src/gatling/resources/feeders/order-ids.csv`:

```csv
orderId
o-001
o-002
o-003
```

Use `.circular()` / `.random()` / `.shuffle()` depending on the desired access pattern.

## Multi-step scenarios

```java
private final ScenarioBuilder checkout = scenario("checkout")
    .exec(session -> session.set("password", System.getProperty("perfPassword")))
    .group("auth").on(
        exec(http("login").post("/auth/login")
            .body(StringBody("""
                {"user":"perf-001","pwd":"#{password}"}"""))
            .asJson()
            .check(status().is(HTTP_OK))
            .check(jsonPath("$.token").saveAs("token")))
    )
    .group("checkout").on(
        exec(http("post checkout").post("/checkout")
            .header("Authorization", "Bearer #{token}")
            .body(RawFileBody("bodies/checkout.json"))
            .asJson()
            .check(status().is(HTTP_CREATED)))
    );
```

The password is one more line in `systemProperties`, read from the environment. This scenario's protocol sets no `authorizationHeader`: the header is the session's own token.

Per-group latencies appear in the HTML report — diagnose where the time goes.

## Seeded fixtures

Gatling has no `setup/teardown` lifecycle equivalent to k6's. Use a small **bootstrap class** invoked via Gradle `dependsOn` before the simulation runs, and a **cleanup task** after, in `build.gradle.kts`:

```kotlin
val seedPerfFixtures = tasks.register<JavaExec>("seedPerfFixtures") {
    mainClass.set("com.example.orders.SeedFixtures")
    classpath = sourceSets["gatling"].runtimeClasspath
    args("50")
}

val cleanupPerfFixtures = tasks.register<JavaExec>("cleanupPerfFixtures") {
    mainClass.set("com.example.orders.CleanupPerfFixtures")
    classpath = sourceSets["gatling"].runtimeClasspath
}

tasks.gatlingRun {
    dependsOn(seedPerfFixtures)
    finalizedBy(cleanupPerfFixtures)
}
```

Both classes live beside the simulations in `src/gatling/java`, never in the production source set. `SeedFixtures` creates namespaced perf data (`perf-<uuid>` ids) through the service's API and `CleanupPerfFixtures` deletes them; the cleanup also runs when a threshold is breached. Never share fixture ids across parallel runs.

## Tool version pinning

Pin the Gatling plugin version in `build.gradle.kts`:

```kotlin
plugins {
    id("io.gatling.gradle") version "3.16.1"
}
```

Never use `+` or `latest.release`.

## CI integration

### GitHub Actions

```yaml
perf-smoke:
  runs-on: ubuntu-latest
  if: github.event_name == 'pull_request'
  steps:
    - uses: actions/checkout@v4
    - uses: actions/setup-java@v4
      with: { distribution: temurin, java-version: '21' }
    - name: Gatling smoke
      env:
        BASE_URL:   ${{ secrets.STAGING_URL }}
        AUTH_TOKEN: ${{ secrets.STAGING_TOKEN }}
      run: ./gradlew gatlingRun --simulation com.example.orders.OrdersSmokeSimulation
    - uses: actions/upload-artifact@v4
      if: always()
      with:
        name: gatling-report
        path: build/reports/gatling
```

### Azure Pipelines

```yaml
- task: JavaToolInstaller@0
  inputs: { versionSpec: '21', jdkArchitectureOption: 'x64', jdkSourceOption: 'PreInstalled' }

- task: Gradle@3
  inputs:
    gradleWrapperFile: gradlew
    tasks: gatlingRun
    options: --simulation com.example.orders.OrdersSmokeSimulation
  env:
    BASE_URL:   $(STAGING_URL)
    AUTH_TOKEN: $(STAGING_TOKEN)

- task: PublishBuildArtifacts@1
  condition: always()
  inputs:
    PathtoPublish: build/reports/gatling
    ArtifactName: gatling-report
```

For the HTML report, use the `PublishHtmlReport@1` task pointing at the timestamped subdirectory under `build/reports/gatling/`.

## Gatling Enterprise (formerly FrontLine)

For distributed runs, dashboards, history, and trends. The tasks come with `io.gatling.gradle`; there is no second plugin.

- `./gradlew gatlingEnterpriseDeploy` creates or updates the package and its simulations from `.gatling/package.conf`.
- `./gradlew gatlingEnterpriseStart -Dgatling.enterprise.simulationName="<name>" -Dgatling.enterprise.waitForRunEnd=true` starts one and waits for its result.
- The token is `GATLING_ENTERPRISE_API_TOKEN`, from the secret store.

Pair with Grafana for service-side correlation (`observability/dashboards`).

## Rules

The standards a simulation must meet are the qa-java rule files, not a list here: `qa-java-perf.md`, plus `qa-java-suite.md` for the build. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- System properties (`System.getProperty("baseUrl")`) are fed from environment variables through the `gatling { systemProperties = ... }` block.
- `exec(session -> ...)` mutates the session map; URLs and bodies reference it through `#{key}` placeholders, which keeps simulations DRY.
- Feeders (`csv(...).random()`) carry parameterized data; resources live under `src/gatling/resources/`, which the Gradle plugin puts on the classpath.
- `<Name>Simulation` is the class `--simulation` names; a breached assertion exits non-zero and fails CI.
- Perf runs target staging or a dedicated perf environment, never production.

## Generation steps

1. Confirm tool (Gatling chosen over k6 because team prefers JVM), workload model, SLO targets, target environment. (See `_shared`.)
2. Add `io.gatling.gradle` plugin pinned in `build.gradle.kts`; configure `systemProperties` from env vars.
3. Author `<Name>Simulation.java` under `src/gatling/java/...` with one `HttpProtocolBuilder`, one `ScenarioBuilder`, `group(...)` per route, `injectOpen(...)` profile, and `assertions(...)` per route.
4. Add CSV feeders / body files under `src/gatling/resources/` as needed.
5. Wire seed / cleanup Gradle tasks if the test mutates state; chain via `dependsOn` / `finalizedBy`.
6. Add CI step (smoke on PR; full on release). Publish `build/reports/gatling/` as a CI artifact.
7. Run locally with `./gradlew gatlingRun --simulation <FQN>`; confirm per-route assertions; confirm the test fails when an SLO is breached.
8. Add the report to the release / change notes (see `_shared` template).
