---
paths:
  - "**/{apitests,api-tests,uitests,ui-tests,mobiletests,mobile-tests,desktop-tests,e2e,e2e-tests,acceptance-tests,test-automation}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/{tests,pages,screens,components,flows,clients,models,steps,stepdefs,hooks,support,builders,mothers,probes,seeders,llm}/**/*.java"
  - "**/src/{main,test,integrationTest}/java/**/{pom,windows,action*,pojo*,poco*,factory,factories}/**/*.java"
  - "**/src/gatling/**/*.java"
---

<!-- qa-java rules v3 (2026-12-26): core. Installed by /qa-java:rules. -->

# Java test-automation standards

Tags are severities: **blocker** a false result or security hole, **major** design or reliability, **minor** style, **nit** preference. Unit tests: be-java's `java-tests.md`.

**The codebase wins**: do what this suite consistently does, except in the next section. Detect versions first (JDK, TestNG, Playwright 1.63, Selenium, Appium 3, allure-java, Gatling, build tool); use nothing they lack; an old one is no finding.

## What is automated

**A test proves a business rule, or who may do what.** Name it first; if there is none, write no test. Only the project's rule file widens this, never its existing tests. *major*

| Automated | Not automated, and its proof |
|---|---|
| A limit, cap, fee, tier, due date, money gate, rate limit | A field's required, length, format, boundary: unit tests |
| A state change and what it allows next (a delete, then `404`); a refusal that changes nothing | A write that only echoes its input, a test per changed field: seen on the way |
| Access: the route walk (`qa-java-api.md`), a named permission, `404` on another customer's record | A `401` or `403` per endpoint: the route walk. `404` for an unknown id: unit tests |
| The filter people use to find a record | Paging, sort, filter mechanics: manual cases |
| A journey across screens | A screen's rendering, configuration, the harness: manual cases |

- Variants of one rule are `@DataProvider` rows of literals, never a client call or lambda. *major*
- A BDD scenario has no TestNG twin. *major*
- An existing test outside the table is a "candidate to delete" in a review, never deleted. *minor*

## How a test reads

- Name: `Should_<Outcome>_When_<Condition>`, one of each, at most 70 characters, no `_And_`, case id or path; a suite keeps its casing. `Should_RefuseTheOrder_When_QuantityIsAboveTheCap`, not `Should_Return422AndNotCreateTheOrder_When_...`. *minor*
- Body: setup, one action, its assertions. No `if`, `switch`, ternary, loop or `try`; only infrastructure (base test, config, driver factory, finder, teardown, row source) branches. *major*
- No comment in a body or on a test; no banner, commented-out code, `TODO`, plan number or case id in prose. One line on a constant or class may give a value's source or an instructed deviation. *minor; major when wrong*
- An assertion compares a named value with a literal: no query, sum, cast or arithmetic. A client, page or probe method returns the value. *major*

```java bad
assertThat(orders).allSatisfy(o -> assertThat(o.status()).isEqualTo("ACTIVE"));
```

```java
Set<String> statuses = orderClient.statusesFor(ACTIVE_FILTER, HttpStatus.SC_OK);
Assert.assertEquals(statuses, Set.of("ACTIVE"), "statuses of the filtered orders");
```

- TestNG `Assert`, actual value first, with a message naming the subject. Several checks: `SoftAssert` + `assertAll()`. AssertJ is banned; `PlaywrightAssertions.assertThat` stays. Pact and Cucumber on JUnit use its `Assertions`, expected first. *major*
- Every test asserts one behaviour against one expected condition; `||` or an `a|b` regex needs a recorded instruction. *major; blocker for no assertion*
- The literal comes from the case's worked example on staged inputs, a row per tier or boundary; no test copies the formula. *major*
- An expected exception is `Assert.expectThrows`; others reach TestNG. Only a client, seeder, probe or that infrastructure catches: one named exception, logged, no silent default. *major*
- `@Test` holds groups (area, tier) and any case id (`description = "TC-..."`), with at most two annotations beside it. `@Epic`, `@Feature`, `@Story`, `@Owner` go on the class; no `@Severity`. *minor*
- The database is the exception (`qa-java-data.md`). *major*
- A product defect is reported, never greened by a weaker assertion. *blocker*

## Structure

- Test code goes in `src/test/java`; a suite in `src/main/java` stays. *minor*
- No DSL over the runner, driver or HTTP client; no speculative base class. *major*
- Page objects, components, clients, builders and fixtures exist from first use. *major*
- Reusable pieces are named by role (page, client, flow, seeder, probe), never `Helper`, `Util`, `Common`, `Misc`. *major*
- No private method of a test class drives the app or builds data. *major*
- Tests extend one base class that owns setup, not workflow. Constructor injection; no static mutable state. *major; blocker for a shared driver*
- TestNG configuration methods are `alwaysRun = true`. *major*
- Tests run alone, in any order: no `dependsOnMethods` or shared mutable data. *blocker*
- Data a test changes is its own, unique, deleted in `@AfterMethod`, never `finally`. *major*
- An object with 4+ fields comes from a builder; no literal repeats across tests. *minor*

## Waiting, secrets, flakes

- No `Thread.sleep`, `waitForTimeout` or hand-rolled retry: wait on a condition. *blocker*
- A job or cut-off test drives a clock or hook, never the real schedule. *blocker*
- No hard-coded URL or credential: `Env`. One token fetch per identity, in setup. *blocker*
- No secret or personal data in a log, attachment, trace or case; data is synthetic, UI users throwaway. *blocker*
- SLF4J placeholders, no `System.out`; a suppression states its reason. *minor*
- `RetryOnce` only on a documented, dated, linked hotspot. *major*
- A flaky test is quarantined (`groups = "flaky"`, `@Issue`, `@Flaky`); `enabled = false` needs a ticket. A steady failure is a bug. *major*
