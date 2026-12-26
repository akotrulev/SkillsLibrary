---
name: api-tests-playwright
description: Use when writing .NET API tests via Playwright's APIRequestContext, when the suite already runs Playwright. Triggers "write API tests with Playwright". Not for plain API suites (api-tests).
disable-model-invocation: true
---

# QA — API Test Writer (.NET / Playwright IAPIRequestContext + NUnit)

Authors NUnit fixtures that test a REST backend through **Microsoft.Playwright's HTTP client** —
`IAPIRequestContext` — instead of RestSharp. What is tested and how it reads do not change: the list of rules
and access decisions comes first, as in the RestSharp sibling (`qa-dotnet:api-tests`), and the tests take the shapes of
[`test-shapes`](../../test-shapes/SKILL.md). DTOs come from `qa/dotnet/skills/api-models`, and a `{Resource}Client` has
raw and typed overloads. Only the HTTP transport differs.

> **The discipline this skill encodes** — four ideas that separate a correct Playwright .NET API suite from a
> RestSharp reflex ported onto the wrong client:
>
> 1. **The `IAPIRequestContext` is the auth boundary, not the call site.** Base URL and the `Authorization`
>    header are set **once, at context creation** (`playwright.APIRequest.NewContextAsync(new() { BaseURL,
>    ExtraHTTPHeaders })`). One context per identity — standard, admin, anonymous — never a token argument
>    threaded through every call.
> 2. **Contexts are resources with an async lifecycle, and `PlaywrightTest` owns the driver.** The base fixture
>    derives from `Microsoft.Playwright.NUnit`'s `PlaywrightTest`, which provides the process-wide `Playwright`
>    in its own `[SetUp]` — no `Playwright.CreateAsync()` in a fixture. Each test builds the identity contexts
>    it needs in `[SetUp]`, and the base `[TearDown]` disposes every one. Everything is `async Task` — never
>    `.Result` / `.Wait()`.
> 3. **You are here for one dependency and one report.** A project already running Microsoft.Playwright for UI
>    gets API tests with no extra HTTP stack, the same NUnit + Allure wiring and — for cookie-authenticated
>    apps — a shared **storage state**. Without a Playwright UI suite, the default is RestSharp
>    (`api-test-author/writer`).
> 4. **The layering survives the client swap.** `{Resource}Client` wraps the context; its raw overload returns
>    `IAPIResponse` unasserted, its typed overload asserts the **exact** status and deserializes the body. The
>    constructor takes an **`IAPIRequestContext`**, because the context now carries the identity.

## Stack

- .NET 10 (8/9 supported — match the TFM), nullable reference types enabled
- **NUnit** — the global default runner (same as the UI suite); `Assert.That` / `Assert.Multiple` only, no FluentAssertions
- **Microsoft.Playwright.NUnit** at the pins in the **Versions** table of `qa/dotnet/skills/ui-test-author/playwright/SKILL.md` (this skill pins nothing) — `PlaywrightTest`, `IAPIRequestContext` / `IAPIResponse`; no RestSharp dependency in a Playwright-first project. API fixtures launch no browser, so they need no browser install
- **System.Text.Json** — deserialization lives in the base client's `ReadAsync<T>`, never in a test
- **Allure NUnit**; `HttpStatusCode` constants
- Layout mirrors the RestSharp sibling: `ApiTests/Models/`, `ApiTests/Clients/`, `ApiTests/Tests/`,
  `ApiTests/Access/`, `ApiTests/Base/BasePlaywrightApiTest.cs`

## Layering contract — who does what

| Layer | Owner skill | Responsibility |
|-------|-------------|----------------|
| `Models/{Resource}Dto.cs` | `qa/dotnet/skills/api-models` | Body shapes, `JsonPropertyName` mapping, `ProblemDto` |
| `Clients/BaseApiClient.cs`, `Clients/{Resource}Client.cs` — constructor takes `IAPIRequestContext` | `qa/dotnet/skills/api-client-writer` conventions, context-based variant in [`references/templates.md`](references/templates.md) | Request building on the context; raw `IAPIResponse` overload + typed overload (asserts exact status, deserializes strictly) |
| `Base/BasePlaywrightApiTest.cs` | **this skill** | `PlaywrightTest` base, per-test identity contexts (`NewContextAsync(token)`), the teardown registry, `ParallelScope.Self` |
| `Access/` | `test-shapes`, with the context as its transport | The route walk and `route-access.json` |
| `Tests/{Resource}{Rule}Tests.cs` | **this skill** | One test per rule of the list, test data, cleanup |

If a DTO or client a test needs is missing, run the owner skill first — never call `context.GetAsync(...)`
inline in a test to avoid creating a client.

## Base class template — the lifecycle lives here once

```csharp
using Allure.NUnit;
using Example.ApiTests.Configuration;
using Example.ApiTests.Support;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace Example.ApiTests.Base;

[AllureNUnit]
[Parallelizable(ParallelScope.Self)]
public abstract class BasePlaywrightApiTest : PlaywrightTest
{
    private readonly List<IAPIRequestContext> _contexts = [];

    protected TeardownRegistry Cleanup { get; } = new();

    [TearDown]
    public async Task DeleteTestDataAndDisposeContexts()
    {
        try
        {
            await Cleanup.RunAsync();
        }
        finally
        {
            foreach (IAPIRequestContext context in _contexts)
            {
                await context.DisposeAsync();
            }

            _contexts.Clear();
        }
    }

    protected async Task<IAPIRequestContext> NewContextAsync(string token)
    {
        Dictionary<string, string> headers = [];
        if (token.Length > 0)
        {
            headers["Authorization"] = $"Bearer {token}";
        }

        IAPIRequestContext context = await Playwright.APIRequest.NewContextAsync(new()
        {
            BaseURL = Env.ApiBaseUrl.ToString(),
            ExtraHTTPHeaders = headers,
            MaxRedirects = 0,
        });
        _contexts.Add(context);
        return context;
    }
}
```

- `PlaywrightTest` sets `Playwright` in its own `[SetUp]`, before the fixture's, so a fixture's `[SetUp]` can open
  contexts. The registered deletions run before the contexts they use are disposed; `TeardownRegistry` is the shapes' own.
- **Contexts are per test**, from a cached token (`qa/dotnet/skills/test-login-tokens`) — cheap. In
  `[OneTimeSetUp]` there is no `Playwright` yet, and a shared context would couple the tests.
- **`ParallelScope.Self`**: the contexts are instance fields on the one fixture instance. `string.Empty` as the
  token sends no `Authorization` header.

## Fixture template

[`references/templates.md`](references/templates.md) holds the base client, a client, a fixture (a refusal that changes
nothing, another customer's order) and what the route walk changes. No `try`/`catch`/`finally` in a test or a fixture's hook.

## Request-context options

| Option | Use | Since |
|---|---|---|
| `BaseURL`, `ExtraHTTPHeaders` | the identity, set once at creation | — |
| `FailOnStatusCode` | stays **off** (the default): the test asserts the exact status with the body; a throw would hide both | 1.51 |
| `MaxRedirects` | `0` in the base class: a `3xx` is seen as itself, so the route walk is not fooled by a sign-in page | 1.52 |
| `StorageStatePath` | cookie-authenticated apps: share the UI suite's signed-in state | — |

From 1.64: `IAPIRequestContext` cookie methods. On 1.63, cookies come from `StorageStatePath` or from a browser
context (`Page.APIRequest` shares the page's cookies).

## Rule → pattern

| The test proves | Client overload / identity | Assertion |
|---|---|---|
| A limit, fee, tier or state change | **typed**, on the caller's context | the value the rule sets, against a literal; one row per tier |
| A refusal that changes nothing | **raw** | `ReadProblemAsync` with the exact status, the reason, the state read back |
| Whose data | **raw**, on the other customer's context | `404` |
| Who may call a route | the route walk, one context per kind of caller | the list of open routes is empty |
| A rule about the body itself (a signed or malformed payload the API must refuse) | one named client method that sends the raw string | status and reason |
| An eventually consistent state | **typed**, inside a probe's wait condition | poll on the condition with a timeout |

A field's own validation, the `404` for an unknown id and a `401` per endpoint are not in this table: `automation.md` says where each is proven.

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `automation.md` and `api.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win. A finished example of each shape is in [`test-shapes`](../../test-shapes/SKILL.md): read it before the first test.

## Conventions

- `ApiTests/Tests/{Resource}{Rule}Tests.cs`, `[AllureFeature]` on the class; a test carries its tier and one id, `[AllureTms("TC-ORD-002")]`.
- Every fixture extends `BasePlaywrightApiTest`; the clients, one per identity, are built in the fixture's `[SetUp]` from `NewContextAsync(token)`.
- Identity lives in the context (`ExtraHTTPHeaders` at creation), or in a storage state shared with the UI suite for a cookie-auth app (`APIRequestNewContextOptions.StorageStatePath`); a token is never threaded through each call.
- The status is read as `(HttpStatusCode)response.Status`; DTOs go out through `DataObject` (`Context.PostAsync(path, new() { DataObject = dto })`), never hand-built JSON.
- A suite already on RestSharp stays on `qa/dotnet/skills/api-test-author/writer`; one client stack per suite.

## Review

Step 4 of `qa-api-dotnet` reviews a suite this skill wrote with `qa/dotnet/skills/api-test-author/review`, which checks against the rule files above; the RestSharp-specific conventions of the `writer` sibling do not apply to an `IAPIRequestContext` client.

## Generation steps

1. Confirm the project uses Microsoft.Playwright (the package reference). If not, stop and route to
   `api-test-author/writer` — say why.
2. Settle the source of truth and write the list of rules and access decisions, with what was left out
   (`api-test-author/writer`, "Source of truth" and "First step"), then the scenario × oracle table
   (`../writer/references/generation-checks.md`). Supplied test cases map one to one.
3. Ensure `BasePlaywrightApiTest` and the base client exist; create them from the templates if missing.
4. Verify the DTOs and the context-based `{Resource}Client` exist; create missing ones via `api-models`, then the client
   following `api-client-writer` conventions with the `(IAPIRequestContext)` constructor.
5. Write or extend the route walk, then one test per rule with its variants as rows.
6. Map every TC-ID to a test or a named deferral; review with § Review.
7. Run `dotnet build ApiTests/ApiTests.csproj` then `dotnet test` — expect 0 errors, 0 failures.
