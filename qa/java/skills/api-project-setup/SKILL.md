---
name: api-project-setup
description: Use when starting a RestAssured + TestNG API test project from zero in Java (Gradle, pins, Env, fat jar). Triggers "scaffold an API test project". Not for adding tests (api-tests).
disable-model-invocation: true
---

# API Test Project Scaffold (Java 21)

This skill stands up a **runnable, empty API test project from zero**: the Gradle Kotlin DSL build with the exact pins, the layout, the `Env` config loader with its override order, the base client and base test, one smoke test that proves the wiring, the style check, a README, a fat test jar and a container. It owns the **project shell**. DTOs, clients and test classes are authored with `api-models`, `api-client-writer` and `api-test-author/writer`; this skill copies its own `assets/` into the layout and points at those skills for everything after the smoke test.

**Version rule:** new projects use Java 21 (17 is the minimum) and Gradle with the Kotlin DSL. An existing Maven project stays on Maven with the same coordinates; an existing suite is authored into, never re-scaffolded.

## Tooling & versions

`assets/build.gradle.kts` holds exactly these pins. The Allure rows are the one pin set of `qa/reporting/java/skills/test-reports`; TestNG matches the other Java scaffolds.

| Concern | Package / tool | Version | Notes |
|---|---|---|---|
| Language | Java toolchain | **21** | `languageVersion.set(JavaLanguageVersion.of(21))`; 17 minimum on a down-level repo |
| Build | Gradle (wrapper) | **9.6** | Kotlin DSL; the wrapper pins it for every machine and the image |
| HTTP client | `io.rest-assured:rest-assured` | **6.3.0** | Java 17+, Groovy 5. Verified on Maven Central 2026-11-17; 7.0.0 is a release candidate, not used |
| JSON | `com.fasterxml.jackson.core:jackson-databind` | **2.22.4** | RestAssured 6.3.0 is built on Jackson 2.22 and does not pull it in (optional dependency): declare it |
| Dates | `com.fasterxml.jackson.datatype:jackson-datatype-jsr310` | **2.22.4** | `JavaTimeModule` for `OffsetDateTime` |
| Test runner | `org.testng:testng` | **7.12.0** | allure-testng 3 needs TestNG ≥ 7.10. It is the assertion library too: `Assert`, and `SoftAssert` with `assertAll()`. Stay on it: 7.13.0 deprecates `Assert` |
| Style check | Checkstyle | **14.5.0** | The config and the Gradle block are [`references/lint.md`](references/lint.md); a fixed wait or an AssertJ import fails the build |
| Reporting | `io.qameta.allure:allure-testng`, `allure-rest-assured` | **3.0.0** | Gradle plugin `io.qameta.allure` **4.3.0** with `allureJavaVersion.set("3.0.0")` |
| Report generator | `allure-commandline` | **2.46.1** | `allure.version` in the build; the CLI pin on a runner and in the image |
| Status constants | `org.apache.http.HttpStatus` | from RestAssured | httpcore 4.4.16 arrives with RestAssured's `httpclient` 4.5.14 |

## Prerequisites & local setup

```bash
java --version
docker --version
```

- `java --version` prints 21 (or the repo's 17). Gradle need not be installed once the wrapper is committed; create the wrapper with a local Gradle once (`gradle wrapper --gradle-version 9.6`).
- Docker is needed only for the container run. No browser, emulator or Appium server: the cheapest suite to stand up.

## Project layout

```
api-tests/
├── build.gradle.kts                 # assets/build.gradle.kts: pins, tiers, Allure, -D forwarding, fatJar
├── settings.gradle.kts              # assets/settings.gradle.kts
├── testng.xml                       # assets/testng.xml: parallel="classes"
├── config/checkstyle/checkstyle.xml # references/lint.md
├── README.md                        # assets/README.md: run, tiers, environments, report
├── Dockerfile · run-tests.sh · .dockerignore   # fat-jar-and-container.md
├── gradlew · gradle/wrapper/
├── .gitignore
└── src/test/
    ├── resources/
    │   ├── env.properties           # assets/env.properties: non-secret defaults only
    │   └── allure.properties        # assets/allure.properties: where a case id and a ticket link to
    └── java/com/example/apitests/
        ├── support/
        │   ├── Env.java             # assets/Env.java: the config class
        │   ├── BaseApiTest.java     # assets/BaseApiTest.java: test data teardown, telemetry link on failure
        │   ├── TeardownRegistry.java # test-shapes: records deleted after a pass, kept after a failure
        │   ├── TestTrace.java       # api-client-writer/references/trace-context.md
        │   └── TelemetryLinks.java  # test-reports/references/trace-links.md
        ├── clients/
        │   ├── BaseApiClient.java   # assets/BaseApiClient.java: spec, exact status, strict mapper
        │   ├── TraceparentFilter.java # api-client-writer/references/trace-context.md
        │   └── HealthClient.java    # assets/HealthClient.java: the smoke's client
        ├── models/                  # HealthDto.java (asset), ErrorDto.java (test-shapes)
        └── tests/HealthTest.java    # assets/HealthTest.java: the smoke
```

- Everything lives in the **test source set** and every library is `testImplementation`: a test project has no production code, and the qa-java rule globs expect `src/test/java`. A repo that already keeps clients under `src/main/java` keeps them there.
- Name the folder `api-tests`: the qa-java rule files match that folder name for the build file (`qa-java-suite.md`). As a module of a larger build, include it from the root `settings.gradle.kts` (`include("api-tests")`) and run `./gradlew :api-tests:test`.
- New resources follow `api-client-writer`, `api-models` and `api-test-author/writer`: `clients/{Resource}Client.java`, `models/{Resource}Dto.java`, `tests/{Resource}{Rule}Test.java`. A suite that covers several APIs has one folder per API in each (`clients/billing/`).

## Create from zero

```bash
mkdir api-tests && cd api-tests
git init
gradle wrapper --gradle-version 9.6
mkdir -p config/checkstyle src/test/resources src/test/java/com/example/apitests/{support,clients,models,tests}
```

Copy the assets from `qa/java/skills/api-project-setup/assets/`:

| Asset | Goes to |
|---|---|
| `build.gradle.kts`, `settings.gradle.kts`, `testng.xml`, `README.md` | the project root |
| `env.properties`, `allure.properties` | `src/test/resources/` |
| `Env.java`, `BaseApiTest.java` | `support/` |
| `BaseApiClient.java`, `HealthClient.java` | `clients/` |
| `HealthDto.java` | `models/` |
| `HealthTest.java` | `tests/` |

Then add what the base classes use, and the style check:

| From | Take | Goes to |
|---|---|---|
| [`test-shapes`](../test-shapes/SKILL.md), `assets/src/test/java/com/example/apitests/` | `support/TeardownRegistry.java`, `models/ErrorDto.java` | the same folders |
| `qa/java/skills/api-client-writer/references/trace-context.md` | `TestTrace`, `TraceparentFilter` | `support/`, `clients/` |
| `qa/reporting/java/skills/test-reports/references/trace-links.md` | `TelemetryLinks` | `support/` |
| [`references/lint.md`](references/lint.md) | the config; the `checkstyle` lines | `config/checkstyle/checkstyle.xml`; `build.gradle.kts` |

In the three listings `com.{org}` is the package root. Rename the package root `com.example.apitests` to the project's group in every file and in `testng.xml`, and fit three files to the service:

- `HealthClient`'s path, `HealthDto` and the value `HealthTest` expects: the service's real health contract. Spring Actuator answers `/actuator/health` with `{"status":"UP"}`.
- `ErrorDto`: the error body the service really sends. The mapper is strict, so a field left out fails the parse by name.
- `allure.properties`: the addresses of the test-case tool and the issue tracker. `@TmsLink("TC-ORD-001")` and `@Issue("ORDERS-512")` link through them, and `{}` stands for the id.

```bash
./gradlew compileTestJava checkstyleTest
API_URL=https://api.staging.example.test ./gradlew test
```

The exit gate: it compiles with no warning, Checkstyle reports nothing, and the smoke is green against a reachable service.

## Configuration: `Env`

One config class, one name constant and one typed getter per key; a missing key fails fast naming the key and the three ways to set it. **Precedence, one order everywhere:**

1. the environment variable (`API_URL=… ./gradlew test`, `docker run -e API_URL`, the CI secret store);
2. the JVM system property (`./gradlew test -DAPI_URL=…`, `java -DAPI_URL=… -jar …`);
3. `src/test/resources/env.properties`, read from the classpath, so it works inside the fat jar.

- `env.properties` is committed and holds **non-secret defaults only**, one line per key `Env` reads. A secret (a client secret, a password) has no line in it: the environment is its only source, and `Env` reports it missing by name. Auth0 keys follow `qa/java/skills/test-login-tokens`, which reads them from the environment. `TEST_ENVIRONMENT` has no line either: the route walk must be told where it runs, and it refuses production.
- Gradle runs tests in a forked JVM, so a `-D` given to Gradle does not reach the test by itself. The build forwards exactly the keys `env.properties` declares:

```kotlin
val envKeys: Set<String> = Properties()
    .apply { file("src/test/resources/env.properties").inputStream().use { load(it) } }
    .stringPropertyNames()

tasks.test {
    useTestNG {
        suites("testng.xml")
    }
    envKeys.forEach { key -> System.getProperty(key)?.let { systemProperty(key, it) } }
}
```

`tasks.test` in the asset also picks the tier and turns off the up-to-date check, because the service under test is not one of the task's inputs.

- A key no class reads is not declared. Add a key in three places in one change: the constant and getter in `Env`, the default in `env.properties` (none for a secret), the caller.
- `Env` holds no mutable state: the file is read once into a constant, and nothing writes system properties.

## The base client and the smoke

- `BaseApiClient` is the one HTTP stack, in the form of `test-shapes` with two additions, `TraceparentFilter` and the certificate option below. `spec()` builds a fresh RestAssured request per call (no `RestAssured.baseURI` or other static global) and follows no redirect. `read` asserts the exact status, then parses strictly: an undeclared response field fails, with the raw body attached and the type, the JSON path and the payload in the message. `readError` does the same for an `ErrorDto`.
- A client passes its token, or a header's name and value for an API key, to the constructor; `""` is the anonymous caller. The report hides that header. **A token request goes out with `spec().noFilters()`**, as the `TokenProvider` of `test-shapes` does: otherwise the token in the response lands in the report.
- `BaseApiTest` is the class every test extends. A test registers what it creates with `cleanup`, which deletes it after a pass and logs it after a failure. A failed test also gets the Grafana trace links when `GRAFANA_URL` is set (`test-reports/references/trace-links.md`).
- `HealthTest` makes one anonymous call and asserts its status and body. It reads no environment-owned record, so it runs against any environment. It proves the build, `Env`, the base client, the strict mapper, Allure and the runner; it is not a test of the service.

## An untrusted certificate

A test environment with a self-signed certificate is reached with `ACCEPT_UNTRUSTED_CERTIFICATES=true` and `TEST_ENVIRONMENT` set.

- `Env.acceptsUntrustedCertificates()` is off by default, reads the environment variable only (no file, no `-D`), and throws when `TEST_ENVIRONMENT` starts with `prod` or is missing.
- The base client is its one caller: `spec.relaxedHTTPSValidation()` on each request. Never `RestAssured.useRelaxedHTTPSValidation()`, which is global.
- Where the team has its own certificate authority, trusting it is better: `-Djavax.net.ssl.trustStore=…` in the test task's `jvmArgs`, and the check stays on.

## Run

```bash
./gradlew test
./gradlew test -DAPI_URL=https://api.staging.example.test
API_URL=https://api.staging.example.test ./gradlew test --tests '*HealthTest'
./gradlew test -Ptier=smoke
./gradlew clean test allureReport
./gradlew allureReport --single-file=true
./gradlew fatJar
java -jar build/libs/api-tests.jar -testjar build/libs/api-tests.jar -xmlpathinjar testng.xml -groups smoke
```

- **`-Ptier`** takes `smoke`, `critical` or `regression`, and tiers add up as the lanes do (`qa/manual/suite-tiers`): `critical` includes `smoke`, and `regression`, the default, is everything. The build excludes the groups above the chosen tier instead of including the chosen ones, because TestNG joins included groups with OR and a shard group would let every tier back in. Another name fails the build.
- allure-java 3 no longer cleans its results folder: run `clean` before a local report.
- The fat jar, its exit codes, the classpath rule for data files, the Dockerfile that runs the suite and writes the single-file report to a mounted volume, and the CI container lane: [`qa/cicd/java/skills/ci-pipelines/references/fat-jar-and-container.md`](../../../cicd/java/skills/ci-pipelines/references/fat-jar-and-container.md).
- The single-file report on its own: `qa/reporting/java/skills/test-reports/references/single-file-report.md`.

## `.gitignore`

```
build/
.gradle/
allure-results/
allure-report/
reports/
.env
```

## Conventions (the shell only)

The standards the shell must meet are the qa-java rule files, not a list here: `qa-java.md` (core), `qa-java-api.md` and `qa-java-suite.md`. Tell the user to install them with the shell (`/qa-java:rules` copies them into `.claude/rules/qa-java/`); until then read the plugin's copies in `qa/java/skills/rules/`. Where they and this skill's recipes disagree, the rule files win.

- **Tokens** are fetched once per identity in setup with `qa/java/skills/test-login-tokens` and passed to a client's constructor; never in a test, a client or `Env`.
- **Allure**: the adapter, the HTTP filter and the base test's hook are wired; annotations, categories and publishing are `qa/reporting/java/skills/test-reports`'s.
- **CI**: the host pipelines, their container lane and a private package feed are `qa/cicd/java/skills/ci-pipelines`.
- **Lint**: `qa-java-lint.md` lists the rules Checkstyle enforces; the config file, the Gradle task and what each row misses are in [`references/lint.md`](references/lint.md).

## Setup checklist

- [ ] JDK 21 (or the repo's 17); `gradlew` committed with Gradle 9.6
- [ ] `build.gradle.kts` from the assets: every pin above, no `+` or `latest`, every library `testImplementation`; no AssertJ
- [ ] Framework code under `src/test/java`; package root renamed in code and in `testng.xml`
- [ ] `Env` is the only config reader; `env.properties` holds non-secret defaults, one line per key read; secrets only in the environment
- [ ] `-D` reaches the test JVM through the forwarding block; the environment wins over `-D`, `-D` over the file
- [ ] `BaseApiClient` builds a spec per call, no static RestAssured state; strict `ObjectMapper`
- [ ] `TeardownRegistry`, `ErrorDto`, `TestTrace`, `TraceparentFilter`, `TelemetryLinks` copied from their homes; `ErrorDto` fits the service
- [ ] Checkstyle config and Gradle block in place: an AssertJ import fails `checkstyleTest` with `NoAssertJ`
- [ ] `README.md` in the root with the project's own addresses; `allure.properties` points at the real tools
- [ ] `HealthTest` green against the target environment; `./gradlew compileTestJava checkstyleTest` clean
- [ ] `./gradlew fatJar` produces a jar that runs the smoke with `-groups smoke`
