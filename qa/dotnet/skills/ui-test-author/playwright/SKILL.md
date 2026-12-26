---
name: ui-tests-playwright
description: Use when scaffolding Playwright UI tests in .NET/NUnit (specs, page objects, signed-in state, web-first assertions). Triggers "write a Playwright test for X". Not for Selenium (ui-tests-selenium).
disable-model-invocation: true
---

# QA — Playwright Test & Page Object Generator (C# / .NET)

Scaffolds Playwright for .NET tests and page objects on **.NET 10 + NUnit 4** (net8/9 supported — match the
project's TFM). Every test class derives from **one `BaseTest : PageTest`**, which sets the base URL and
keeps failure evidence; the browser, headless mode, assertion timeout and test-id attribute come from one
**`.runsettings`**; locators climb **one ladder** with `data-testid` first; every check is a **web-first
assertion**. The code lives in `assets/`; the mechanics live in `references/`.

## Versions

These are the only Playwright pins in this skill. Every other file links here; `Directory.Packages.props`
in `assets/` carries the same values.

| Package | Version | Note |
|---|---|---|
| `Microsoft.Playwright.NUnit` | **1.63.0** | Pulls in `Microsoft.Playwright` and `Microsoft.Playwright.TestAdapter`; never reference them too. .NET 1.64 is not on NuGet yet |
| Docker image | `mcr.microsoft.com/playwright/dotnet:v1.63.0-noble` | .NET SDK 10, browsers preinstalled; the tag always equals the package version. No `-jammy` since 1.60 |
| `NUnit` | 4.6.1 | Stay on 4.x; NUnit 5 changes `Assert.ThrowsAsync` |
| `NUnit3TestAdapter` / `Microsoft.NET.Test.Sdk` | 6.3.1 / 18.10.1 | Both run NUnit 4 |
| `Allure.NUnit` | 2.15.0 | `[AllureNUnit]` on `BaseTest`; `AllureApi.AddAttachment(name, type, path)` |
| `Deque.AxeCore.Playwright` | 4.13.0 | Owned by `accessibility-testing` |
| `PercyIO.Playwright` / `Eyes.Playwright` | 1.0.4 / 1.37.49 | Owned by `visual-regression` |

**Version lane.** Detect the project's Playwright version and TFM and keep them — never up-level as a side
effect. A 1.64-only API does not compile on 1.63, though playwright.dev's .NET pages already list some; trust
the installed package. **From 1.64: `child.Within(parent)`** — on 1.63 write `parent.Locator(child)`;
`GetByRef`, `RecordVideoFps` and screencast style have no 1.63 form.

## Stack and layout

Nullable reference types on; Central Package Management, so no `Version=` in a `.csproj`.

```
UiTests/
├── UiTests.csproj        ui.runsettings          (Directory.Packages.props at the solution root)
├── AuthSetup.cs          root namespace Example.UiTests — signed-in state, once per run
├── Support/              BaseTest.cs, the one lifecycle; TeardownRegistry.cs
├── Clients/              BaseApiClient.cs, OrdersClient.cs and the records they send and read
├── Pages/                LoginPage.cs, HomePage.cs, OrdersPage.cs; region components beside their page
├── Components/Controls/  DatePicker.cs, Dropdown.cs, Combobox.cs, DataGrid.cs, GridRow.cs
└── Tests/                LoginTests.cs, OrdersTests.cs — one test class per feature
```

Namespaces follow the folders under one root (`Example.UiTests.Pages`, `Example.UiTests.Components.Controls`). `AuthSetup` sits in the root
namespace itself, because NUnit runs a `[SetUpFixture]` only for the namespace it is declared in.

## Inputs needed

1. **Feature or page** under test (`Login`, `CheckoutCart`).
2. **User journey** — the steps and the one user-visible outcome to assert.
3. **Locators** — the test id for each element, or the fallback rung and a `missing-testids.md` row.
4. **Auth** — signed out, or signed in as which role.
5. **Test data** — seeded through the API in the class's `[SetUp]`, or a builder.
6. **Devices and media** — which fixtures run on which emulated device.

## What ships with this skill

| File | Holds |
|---|---|
| [`references/lifecycle.md`](references/lifecycle.md) | The four base classes, the SetUp/TearDown order, `ParallelScope.Self`, `ContextOptions()`, environment and runsettings keys, failure evidence, `AuthSetup`, API seeding, install / codegen / show-trace / headed commands |
| [`references/locators.md`](references/locators.md) | The ladder, `GetBy*`, `Filter` / `And` / `Or`, component roots, `parent.Locator(child)` and the 1.64 `Within()` line, `Visible`, frames, strictness, `Describe()`, overlays, the test-id attribute, agent-facing locators |
| [`references/components.md`](references/components.md) | The control catalogue: DatePicker, Dropdown, Combobox, DataGrid + GridRow, Pagination, Modal, Toast, Tabs, FileUpload — the root each takes, its intent methods, the Playwright API behind them |
| [`references/assertions.md`](references/assertions.md) | The web-first set (accessible name, role, classes, URL, aria snapshots), one expected condition, no one-shot reads, timeouts, `Expect(locator, "message")`, `Assert.ThrowsAsync`, HTTP responses |
| [`references/emulation-and-mobile-web.md`](references/emulation-and-mobile-web.md) | `Playwright.Devices[...]`, touch, viewport, media features, locale, geolocation, `Page.Clock`, offline |
| [`references/blazor.md`](references/blazor.md) | Blazor apps: wait for interactivity on a condition (enabled control or marker attribute, never `NetworkIdle` or polling `Blazor`), assert `#blazor-error-ui` hidden after every journey in a `BlazorTest` base |
| [`references/server-rendered-pages.md`](references/server-rendered-pages.md) | SSR / SSG / streamed pages: wait for the `data-hydrated` signal before the first interaction, `PageHtmlClient` raw-HTML and `Cache-Control` tests per `rendering_plan` route, deferred-section and CSR deep-link tests |
| [`references/journey-tests.md`](references/journey-tests.md) | A journey (a backlog row `E2E-<nnn>` or a *Journeys* case) as one test: setup through a client, the steps in the body, the business effect on the screen and read back, the tier tag; `assets/BookingJourneyTests.cs` with its client and pages |
| [`references/trace-correlation.md`](references/trace-correlation.md) | One `traceparent` trace id per test on app-origin requests only (a scoped context route, never `extraHTTPHeaders`), and the failure link to the backend trace |
| [`qa/dotnet/skills/api-test-author/writer/references/generation-checks.md`](../../api-test-author/writer/references/generation-checks.md) | The scenario × oracle table before any code, and the hallucination gate that reports every test id missing from the app source as `MISSING` |
| [`assets/Directory.Packages.props`](assets/Directory.Packages.props), [`assets/UiTests.csproj`](assets/UiTests.csproj) | The pins in one place; a versionless project that picks up the runsettings |
| [`assets/ui.runsettings`](assets/ui.runsettings) | `BrowserName`, `LaunchOptions` / `Headless`, `ExpectTimeout`, `TestIdAttribute` |
| [`assets/BaseTest.cs`](assets/BaseTest.cs) | `BASE_URL`, `ContextOptions()` amending the base, tracing, failure evidence to NUnit and Allure |
| [`assets/AuthSetup.cs`](assets/AuthSetup.cs) | The root-namespace `[SetUpFixture]` that saves the signed-in state |
| [`assets/LoginPage.cs`](assets/LoginPage.cs), [`assets/HomePage.cs`](assets/HomePage.cs) | Intent methods, a `SignInForm` component, the error scoped with `parent.Locator(child)`; the landing page |
| [`assets/LoginTests.cs`](assets/LoginTests.cs) | `Should_X_When_Y` tests, the tier on the test and the area on the class, pages built per test |
| `assets/Components/Controls/`: [`DatePicker`](assets/Components/Controls/DatePicker.cs), [`Dropdown`](assets/Components/Controls/Dropdown.cs), [`Combobox`](assets/Components/Controls/Combobox.cs), [`DataGrid`](assets/Components/Controls/DataGrid.cs), [`GridRow`](assets/Components/Controls/GridRow.cs) | Control components built from their root, with intent methods |
| [`assets/OrdersPage.cs`](assets/OrdersPage.cs), [`assets/OrdersTests.cs`](assets/OrdersTests.cs) | A page composing a date filter, a status dropdown and a grid; tests that seed an order through `OrdersClient` in `[SetUp]`, delete it in `[TearDown]` and pick its row by content |
| [`assets/TeardownRegistry.cs`](assets/TeardownRegistry.cs) | The records a test created, deleted in its `[TearDown]`; empty when the seed itself failed |
| [`assets/BaseApiClient.cs`](assets/BaseApiClient.cs), [`assets/OrdersClient.cs`](assets/OrdersClient.cs), [`assets/NewOrder.cs`](assets/NewOrder.cs) | The seeding clients built from `Page.APIRequest`: exact status asserted, strict deserializing |
| [`assets/PageHtmlClient.cs`](assets/PageHtmlClient.cs), [`assets/PageHtml.cs`](assets/PageHtml.cs), [`assets/RenderingTests.cs`](assets/RenderingTests.cs) | The raw-HTML client built from `Page.APIRequest`; tests that assert a server-rendered route's content and `Cache-Control` on its raw HTML ([`references/server-rendered-pages.md`](references/server-rendered-pages.md)) |

Start from the assets: copy them, rename the root namespace, and keep their shape.

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `automation.md`, `page-objects.md`, `web-ui.md` and `test-data.md` for seeded and reference data. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win. A finished example of each shape is in [`test-shapes`](../../test-shapes/SKILL.md): read it before the first test.

## Mechanics the rules rely on

- Launch options live in the `.runsettings` (`BrowserName`, `LaunchOptions`, `ExpectTimeout`, `TestIdAttribute`, the only keys the adapter reads). The browser is per worker, so a suite that needs other launch arguments gets its own `.runsettings` and run. `HEADED=1` runs headed; `BROWSER=firefox` switches the browser.
- `BaseTest`'s `[TearDown]` closes the context itself (`PageTest` does so only after a pass), then saves the video; evidence lands in `<WorkDirectory>/playwright-artifacts/<Class>.<Test>.{zip,png,webm}`. The video API is `PathAsync()`; the docs' `GetPathAsync()` does not exist.
- Locators are `private readonly ILocator` fields built in the constructor. A get-only, described property is only for a locator a test asserts on and no action uses (`LoginPage.Error`, `HomePage.Greeting`); a test acts through intent methods, never on an exposed locator. A component takes its root `ILocator` and builds its children from it, as `SignInForm` and the controls do.
- The `Visible` property (1.63) instead of `:visible`; `FrameLocator` / `ContentFrame` for iframes; `AddLocatorHandlerAsync` for overlays that may appear; `Expect(locator, "message")` (1.60) where the record or user matters. `ILocator` has no `.Text`; that is Selenium's `IWebElement`.
- A slow state raises the matcher's timeout (`ToBeVisibleAsync(new() { Timeout = 15_000 })`) or sets `ExpectTimeout` once in the runsettings.
- Categories tag the area and the one tier (`[Category("login")]`, then `smoke`, `critical` or `regression` per `qa/manual/suite-tiers`), `[AllureFeature]` on the class; a journey is one test shaped by `references/journey-tests.md`.
- An API call inside a UI test goes through a client that asserts the exact `HttpStatusCode` with the body as the message (`assets/BaseApiClient.cs`), never `res.Ok` or `ToBeOKAsync()`.

## A link that opens a new tab

The page method that clicks also waits for the tab, and returns the page object of the new one. The click runs inside the wait, so the
tab cannot open before anyone listens:

```csharp
public async Task<InvoicePage> OpenInvoiceAsync()
{
    IPage invoiceTab = await _page.RunAndWaitForPopupAsync(() => _invoiceLink.ClickAsync());
    return new InvoicePage(invoiceTab);
}
```

```csharp
InvoicePage invoicePage = await _orderPage.OpenInvoiceAsync();

await Expect(invoicePage.Number, "number of the invoice").ToHaveTextAsync("INV-2026-0042");
```

- The test never holds an `IPage` of its own and never reads `Context.Pages[1]`.
- Both tabs stay usable: Playwright acts on a page without switching to it. The new tab is in the same context, so it is signed in and
  sees `Context.RouteAsync` mocks; a `Page.RouteAsync` mock belongs to the first tab only.
- On a failure the trace holds both tabs. `BaseTest`'s screenshot and video show the first one only.

## Generation steps

1. Detect the installed Playwright, NUnit and Allure versions, the TFM, CPM and the project layout; match
   them. A Blazor app under test: read `references/blazor.md` and derive the tests from its `BlazorTest`.
2. Confirm the feature, scenarios, locators, auth, data and devices with the user. Write the scenario ×
   oracle table (generation checks §1) before any code. A journey: read `references/journey-tests.md`.
3. No `BaseTest` yet: add `assets/BaseTest.cs`, `ui.runsettings` and `RunSettingsFilePath`. One whose
   `ContextOptions()` returns `new()`, a `[SetUpFixture]` outside the root namespace, or inline `Version=`
   under CPM: fix that first.
4. For each screen, write or extend `Pages/<Name>Page.cs` from `assets/LoginPage.cs`: one locator per element
   on the highest ladder rung, `GoToAsync()`, intent methods, `Describe()` on asserted locators. Each
   design-system widget is a control from `Components/Controls/` (`references/components.md`; write the
   missing one from `assets/Components/Controls/`), exposed as a property (`OrdersPage.PlacedOn`); a repeating
   or shared region is a region component. Add a `missing-testids.md` row for every fallback.
5. Write `Tests/<Feature>Tests.cs` from `assets/LoginTests.cs` (`assets/OrdersTests.cs` when it needs data):
   derives from `BaseTest`; pages built, records seeded and the screen reached in a `[SetUp]`; one linear
   `[Test]` per scenario with a `Should_X_When_Y` name and its tier; the area category sits on the class.
6. For signed-in fixtures, keep `AuthSetup` in the root namespace and amend `ContextOptions()` with
   `StorageStatePath`; for devices, amend it from `Playwright.Devices[...]`.
7. Run the hallucination gate (generation checks §2) and report every `MISSING` test id. Build, install the browser with `pwsh bin/Debug/net10.0/playwright.ps1 install chromium`, and run
   `dotnet test` (0 failures); debug with `HEADED=1` or `PWDEBUG=1`.
