---
name: api-tests-playwright
description: Use when writing Java API tests via Playwright's APIRequestContext, when the suite already runs Playwright. Triggers "write API tests with Playwright". Not for plain API suites (api-tests).
disable-model-invocation: true
---

# QA — API Test Writer (Java / Playwright APIRequestContext + TestNG)

Authors TestNG classes that test a REST backend through **playwright-java's HTTP client** — `APIRequestContext` —
instead of RestAssured. What is tested and how it reads do not change: the list of rules and access decisions comes
first, as in the RestAssured sibling (`qa-java:api-tests`), and the tests take the shapes of
[`test-shapes`](../../test-shapes/SKILL.md). DTOs come from `qa/java/skills/api-models`, and a `{Resource}Client` has raw and
typed overloads. Only the HTTP transport differs.

> **The discipline this skill encodes** — four ideas that separate a correct Playwright-Java API suite from a
> RestAssured reflex ported onto the wrong client:
>
> 1. **The `APIRequestContext` is the auth boundary, not the call site.** Base URL and the `Authorization`
>    header are set **once, at context creation** (`playwright.request().newContext(new
>    APIRequest.NewContextOptions().setBaseURL(...).setExtraHTTPHeaders(...))`). One context per identity —
>    standard, admin, anonymous — never a token argument threaded through every call.
> 2. **Contexts and `Playwright` are resources with a lifecycle.** One `Playwright.create()` per class, one context per
>    identity beside it, every context disposed and `playwright.close()` in `@AfterClass(alwaysRun = true)`. A leaked
>    context is a leaked driver process.
> 3. **You are here for one dependency and one report.** A project already running Playwright-Java for UI gets API
>    tests with no extra HTTP stack, the same TestNG + Allure wiring, and — for cookie-authenticated apps — a
>    **`storageState`** shared with a signed-in browser context. Without a Playwright UI suite, the default is
>    RestAssured (`api-test-author/writer`).
> 4. **The layering survives the client swap.** `{Resource}Client` wraps the context; its raw overload returns
>    `APIResponse` unasserted, its typed overload asserts the **exact** status and deserializes the body. The
>    constructor takes an **`APIRequestContext`**, because the context, not a token string, now carries the identity.

## Stack

- Java 21, Gradle (Kotlin DSL)
- **TestNG** — the global default runner (same as the UI suite); its `Assert` and `SoftAssert`
- **playwright-java** (`com.microsoft.playwright:playwright`, at the pin in the **Versions** table of
  `qa/java/skills/ui-test-author/playwright/SKILL.md`; this skill pins nothing) — `APIRequest` /
  `APIRequestContext` / `APIResponse`; no RestAssured dependency in a Playwright-first project
- **Jackson** (`jackson-databind` + `jackson-datatype-jsr310`) with **record DTOs** — the base client reads and writes
  every body with the one mapper, never a test
- **Allure TestNG** 3.0; status constants from `java.net.HttpURLConnection`, so no HttpComponents on the classpath for them
- Layout mirrors the shapes, all under `src/test/java`: `models/`, `clients/`, `access/`, `support/`, `tests/`

## Layering contract — who does what

| Layer | Owner skill | Responsibility |
|-------|-------------|----------------|
| `models/{Resource}Dto.java` (records) | `qa/java/skills/api-models` | Body shapes, `@JsonProperty` mapping, `ErrorDto` |
| `clients/BaseApiClient.java`, `clients/{Resource}Client.java` — constructor takes `APIRequestContext` | `qa/java/skills/api-client-writer` conventions, context-based variant in [`references/templates.md`](references/templates.md) | Request building on the context; raw `APIResponse` overload + typed overload (asserts exact status, deserializes strictly) |
| `support/BaseApiTest.java` | **this skill** | The `Playwright` and context lifecycle, `newContext(token)`, the teardown registry |
| `access/` | `test-shapes`, with the context as its transport | The route walk and `route-access.json` |
| `tests/{Resource}{Rule}Test.java` | **this skill** | One test per rule of the list, test data, cleanup |

If a DTO or client a test needs is missing, run the owner skill first — never call `context.get(...)` inline in a
test to avoid creating a client.

## Base class template — the lifecycle lives here once

API-only classes drive no browser, so they do not extend the UI suite's `BaseTest`; `BaseApiTest` keeps its lifecycle
rules (`ui-test-author/playwright/references/lifecycle.md` §1): instance fields, `alwaysRun` hooks,
`parallel="classes"`, no `@DataProvider(parallel = true)`. A UI test seeds data with `page.request()` inside
`BaseTest` (`lifecycle.md` §7).

```java
package com.example.apitests.support;

import com.microsoft.playwright.APIRequest;
import com.microsoft.playwright.APIRequestContext;
import com.microsoft.playwright.Playwright;
import org.testng.ITestResult;
import org.testng.annotations.AfterClass;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeClass;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

public abstract class BaseApiTest {
    protected final TeardownRegistry cleanup = new TeardownRegistry();
    private final List<APIRequestContext> contexts = new ArrayList<>();
    private Playwright playwright;

    @BeforeClass(alwaysRun = true)
    public void startPlaywright() {
        playwright = Playwright.create();
    }

    @AfterMethod(alwaysRun = true)
    public void deleteTestData(ITestResult result) {
        if (result.isSuccess()) {
            cleanup.deleteAll();
        } else {
            cleanup.keepAll();
        }
    }

    @AfterClass(alwaysRun = true)
    public void stopPlaywright() {
        contexts.forEach(APIRequestContext::dispose);
        if (playwright != null) {
            playwright.close();
        }
    }

    protected APIRequestContext newContext(String token) {
        APIRequest.NewContextOptions options = new APIRequest.NewContextOptions()
                .setBaseURL(Env.apiUrl())
                .setMaxRedirects(0);
        if (!token.isEmpty()) {
            options.setExtraHTTPHeaders(Map.of("Authorization", "Bearer " + token));
        }
        APIRequestContext context = playwright.request().newContext(options);
        contexts.add(context);
        return context;
    }
}
```

- A test's registered deletions run in `@AfterMethod`, before `@AfterClass` disposes the contexts they use. `TeardownRegistry` and `Env`
  are the shapes' own.
- An empty token sends no `Authorization` header.
- TestNG runs a superclass's `@BeforeClass` first, so a test class can call `newContext` in its own.

## Test class template

[`references/templates.md`](references/templates.md) holds the base client, a client, a test class (a refusal that changes nothing,
another customer's order) and what the route walk changes. No `try`/`catch`/`finally` in a test or a class's hook.

## Request-context options

| Option | Use |
|---|---|
| `setBaseURL`, `setExtraHTTPHeaders` | the identity, set once at creation |
| `setFailOnStatusCode` | stays **off** (the default): the test asserts the exact status with the body; a throw would hide both |
| `setMaxRedirects` | `0` in the base class: a `3xx` is seen as itself, so the route walk is not fooled by a sign-in page |
| `setStorageStatePath` | cookie-authenticated apps: share the UI suite's signed-in state |

On 1.63 an `APIRequestContext` has no cookie methods: seed cookies with `setStorageStatePath`, or use `page.request()`, which shares the
browser context's cookies (`browserContext.addCookies`). From 1.64: `addCookies` / `cookies` / `clearCookies` on the request context.

## Rule → pattern

| The test proves | Client overload / identity | Assertion |
|---|---|---|
| A limit, fee, tier or state change | **typed**, on the caller's context | the value the rule sets, against a literal; one `@DataProvider` row per tier |
| A refusal that changes nothing | **raw** | `readError` with the exact status, the reason, the state read back |
| Whose data | **raw**, on the other customer's context | `404` |
| Who may call a route | the route walk, one context per kind of caller | the list of open routes is empty |
| A rule about the body itself (a signed payload the API must refuse) | one named client method that sends the text as bytes | status and reason |
| An eventually consistent state | **typed**, inside a probe's Awaitility condition | poll on the condition with a timeout, never a fixed wait |

A field's own validation, the `404` for an unknown id and a `401` per endpoint are not in this table: `qa-java.md` says where each is proven.

## Rules

The standards this skill's output must meet are the qa-java rule files, not a list here: `qa-java.md` (core) and `qa-java-api.md`. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win. A finished example of each shape is in [`test-shapes`](../../test-shapes/SKILL.md): read it before the first test.

## Conventions

- `tests/{Resource}{Rule}Test.java`, `@Feature` on the class; a test carries its area and tier in `groups` and one id, `@TmsLink("TC-ORD-002")`.
- Every class extends `BaseApiTest`; the clients, one per identity, are built in the class's `@BeforeClass(alwaysRun = true)` from
  `newContext(token)`. Never a `Playwright` or a context inside a test method, never a client rebuilt mid-test.
- Identity lives in the context, or in a storage state shared with the UI suite for a cookie-auth app; a token is never threaded through each call.
- No filter attaches the exchange to Allure here, so every status assertion carries the body in its message, as the base client's do.
- JSON bodies are DTOs through the base client's `json(...)`, never hand-built JSON and never `setData(dto)`.
- If RestAssured is already established in the suite, stay on that sibling: one client stack per suite.

## Review

Step 4 of `qa-api-java` reviews a suite this skill wrote with `qa/java/skills/api-test-author/review`, which checks against the rule files
above; the RestAssured-specific conventions of the `writer` sibling do not apply to an `APIRequestContext` client.

## Generation steps

1. Confirm the project uses playwright-java (the `com.microsoft.playwright:playwright` dependency). If not,
   stop and route to `api-test-author/writer` — say why.
2. Settle the source of truth and write the list of rules and access decisions, with what was left out
   (`api-test-author/writer`, "Source of truth" and "First step"), then the scenario × oracle table
   (`../writer/references/generation-checks.md`). Supplied test cases map one to one.
3. Ensure `BaseApiTest` and the base client exist; create them from the templates if missing.
4. Verify the DTOs and the context-based `{Resource}Client` exist; create missing ones via `api-models`, then the client
   following `api-client-writer` conventions with the `(APIRequestContext)` constructor.
5. Write or extend the route walk, then one test per rule with its variants as rows.
6. Map every TC-ID to a test or a named deferral; review with § Review.
7. Run `./gradlew compileTestJava`, then the new classes with `--tests` — expect 0 failures.
