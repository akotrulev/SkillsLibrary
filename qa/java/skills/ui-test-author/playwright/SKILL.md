---
name: ui-tests-playwright
description: Use when scaffolding Playwright UI tests in Java/TestNG (specs, page objects, signed-in state, web-first assertions). Triggers "write a Playwright test for X". Not for Selenium (ui-tests-selenium).
disable-model-invocation: true
---

# QA — Playwright Test & Page Object Generator (Java)

Scaffolds Playwright for Java tests and page objects on **Java 21 + Gradle (Kotlin DSL) + TestNG**, with the
sync API. Every test class extends **one `BaseTest`** that is safe under TestNG `parallel="classes"`,
locators climb **one ladder** with `data-testid` first, and every check is a **web-first assertion**. The
code lives in `assets/`; the mechanics live in `references/`.

## Versions

These are the only Playwright pins in this skill. Every other file links here.

| Artifact | Version | Note |
|---|---|---|
| `com.microsoft.playwright:playwright` | **1.63.0** | Java 1.64 is not on Maven yet; stay on 1.63 until it is |
| Docker image | `mcr.microsoft.com/playwright/java:v1.63.0-noble` | The tag always equals the package version |
| `io.qameta.allure:allure-testng` | 3.0.0 | Java 17+ test JVM; `Allure.attachment(..., AttachmentOptions)` |
| `io.qameta.allure` Gradle plugin | 4.3.0 | First release that supports allure-java 3 (`allureJavaVersion.set("3.0.0")`) |
| Allure report generator | `allure-commandline` 2.46.1 | `allure.version` in the build; the cross-stack pin in `qa/cicd/ci-conventions` |
| `org.testng:testng` | 7.12.0 | allure-testng 3 needs TestNG ≥ 7.10. Stay on it: 7.13.0 deprecates `Assert` |
| `com.fasterxml.jackson.core:jackson-databind`, `…datatype:jackson-datatype-jsr310` | 2.22.4 | The clients' strict parsing; the pin of `api-project-setup` |
| `com.deque.html.axe-core:playwright` | 4.13.0 | Owned by `accessibility-testing` |

**Version lane.** Detect the project's Playwright version first and keep it — never up-level a project as a
side effect. A 1.64-only API does not compile on 1.63, and playwright.dev's Java pages already list some of
them (`setFps`, `recordVideoFps`, `getByRef`), so trust the installed version over the docs page. The 1.63
forms: **from 1.64: `child.within(parent)`** — on 1.63 write `parent.locator(child)`; `getByRef`, video fps
and screencast style have no 1.63 form. Each reference tags an API with the version it shipped in.

## Stack and layout

- Java 21 toolchain, Gradle Kotlin DSL (Maven only where the project already uses it), TestNG and its `Assert`
  for non-locator values, Allure through `allure-testng`.

```
ui-tests/
├── build.gradle.kts         settings.gradle.kts     testng.xml
└── src/test/java/com/example/uitests/
    ├── support/   BaseTest.java (the one lifecycle), TeardownRegistry.java, AuthSetup.java
    ├── pages/     LoginPage.java, HomePage.java, OrdersPage.java; region components beside their page
    ├── components/controls/   DatePicker, Dropdown, Combobox, DataGrid, GridRow — one per design-system widget
    ├── clients/   BaseApiClient.java, OrdersClient.java and its records — what a test seeds and reads back
    └── tests/     LoginTest.java, OrdersTest.java, BookingJourneyTest.java — one test class per feature
```

The assets are flat; each `.java` file goes under `src/test/java` at its package path, and the three build
files go at the project root.

## Inputs needed

1. **Feature or page** under test (`Login`, `CheckoutCart`).
2. **User journey** — the steps and the one user-visible outcome to assert.
3. **Locators** — the test id for each element, or the fallback rung and a `missing-testids.md` row.
4. **Auth** — signed out, or signed in as which role.
5. **Test data** — seeded through the API in the class's `@BeforeMethod`, or a builder.
6. **Devices and media** — which classes run on which emulated device.

## What ships with this skill

| File | Holds |
|---|---|
| [`references/lifecycle.md`](references/lifecycle.md) | Why instance fields plus `parallel="classes"`, the hook order, the hooks, environment, failure evidence, signed-in state, API seeding, install / codegen / show-trace / headed commands |
| [`references/locators.md`](references/locators.md) | The ladder, `getBy*`, `filter` / `and` / `or`, chaining from a component root, `parent.locator(child)` and the 1.64 `within()` line, `visible()`, frames, strictness, `describe()`, `addLocatorHandler`, the test-id attribute, agent-facing locators |
| [`references/components.md`](references/components.md) | The control catalogue: DatePicker, Dropdown, Combobox, DataGrid + GridRow, Pagination, Modal, Toast, Tabs, FileUpload — each one's root, intent methods and Playwright API; picking a row by content; a date without a branch |
| [`references/assertions.md`](references/assertions.md) | The web-first set (accessible name, role, `containsClass`, URL, aria snapshots), one expected condition, the one-shot-read ban, timeouts, `waitForCondition`, subject naming without a message parameter, HTTP responses |
| [`references/emulation-and-mobile-web.md`](references/emulation-and-mobile-web.md) | Explicit device options, touch, viewport, media features, locale and geolocation, `page.clock()`, offline, and why emulation is not a device |
| [`references/server-rendered-pages.md`](references/server-rendered-pages.md) | SSR / SSG / streamed pages: wait for the `data-hydrated` signal before the first interaction, `PageHtmlClient` raw-HTML and `Cache-Control` tests per `rendering_plan` route, deferred-section and CSR deep-link tests |
| [`references/trace-correlation.md`](references/trace-correlation.md) | One `traceparent` trace id per test on app-origin requests only (a scoped context route, never `extraHTTPHeaders`), and the failure link to the backend trace |
| [`qa/java/skills/api-test-author/writer/references/generation-checks.md`](../../api-test-author/writer/references/generation-checks.md) | The scenario × oracle table before any code, and the hallucination gate that reports every test id missing from the app source as `MISSING` |
| [`assets/build.gradle.kts`](assets/build.gradle.kts) | The pins, Allure 3, TestNG with `testng.xml` and the tier of `-Ptier`, `PLAYWRIGHT_JAVA_SRC`, `installPlaywrightBrowsers` and a `playwright` CLI task |
| [`assets/settings.gradle.kts`](assets/settings.gradle.kts), [`assets/testng.xml`](assets/testng.xml) | The project name; the suite with `parallel="classes"` |
| [`assets/BaseTest.java`](assets/BaseTest.java) | The lifecycle: browser per class, context and page per test, `BASE_URL`, `HEADED`, `launchOptions()` / `contextOptions()`, failure evidence to Allure, and `cleanup`, which deletes a test's registered records on a pass |
| [`assets/TeardownRegistry.java`](assets/TeardownRegistry.java), [`assets/AuthSetup.java`](assets/AuthSetup.java) | The records a test created, deleted or kept; the one sign-in per run that signed-in classes reuse |
| [`assets/LoginPage.java`](assets/LoginPage.java) | A page with intent methods and a `SignInForm` component; the error scoped with `parent.locator(child)` |
| [`assets/HomePage.java`](assets/HomePage.java) | The landing page the journeys assert on |
| [`assets/LoginTest.java`](assets/LoginTest.java) | Tests with `Should_X_When_Y` names, groups, and pages built per test |
| [`assets/DatePicker.java`](assets/DatePicker.java), [`Dropdown.java`](assets/Dropdown.java), [`Combobox.java`](assets/Combobox.java), [`DataGrid.java`](assets/DataGrid.java), [`GridRow.java`](assets/GridRow.java) | Control components in `components.controls`: a root `Locator`, intent methods, assertion targets only as described locators |
| [`assets/OrdersPage.java`](assets/OrdersPage.java), [`assets/OrdersTest.java`](assets/OrdersTest.java) | A page composing a `DataGrid` and a `DatePicker`; a test that seeds its order through a client in `@BeforeMethod`, registers its deletion, and keeps the body to the action and its outcome |
| [`assets/BaseApiClient.java`](assets/BaseApiClient.java), [`OrdersClient.java`](assets/OrdersClient.java), [`NewOrder.java`](assets/NewOrder.java) | Clients on `page.request()`: the exact status asserted, a body that does not fit names its path |
| [`references/journey-tests.md`](references/journey-tests.md) | A journey (a backlog row `E2E-<nnn>` or a *Journeys* case) as one test: setup through a client, the steps in the body, the business effect on the screen and read back, the tier; [`assets/BookingJourneyTest.java`](assets/BookingJourneyTest.java) with its client and pages |
| [`assets/PageHtmlClient.java`](assets/PageHtmlClient.java), [`assets/RenderingTest.java`](assets/RenderingTest.java) | The raw-HTML client; tests that assert a server-rendered route's content and `Cache-Control` on its raw HTML ([`references/server-rendered-pages.md`](references/server-rendered-pages.md)) |

Start from the assets: copy them, rename, and keep their shape.

## Rules

The standards this skill's output must meet are the qa-java rule files, not a list here: `qa-java.md` (core), `qa-java-ui.md` and `qa-java-page-objects.md`. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win. A finished example of each shape is in [`test-shapes`](../../test-shapes/SKILL.md): read it before the first test.

## Conventions

### Lifecycle

- Every test class extends the one `BaseTest`. A role, a device or a launch flag is an override of `contextOptions()` or `launchOptions()` on the class that needs it, never a second base class. Playwright Java is not thread-safe, and TestNG runs all of a class's methods on one thread under `parallel="classes"`.
- `BASE_URL` is required: `page.navigate("/login")` and `page.request()` resolve against it. `HEADED=1` runs headed. Read required variables with `requiredEnv(name)`; credentials are `E2E_USER` and `E2E_PASSWORD`.
- Failure evidence is `BaseTest`'s: screenshot, trace and video kept only on failure, in `build/playwright-artifacts/<Class>.<method>.{png,zip,webm}`, attached to Allure. The order is evidence, then `context.close()`, then `video.saveAs`; Java's `saveAs` throws before the close.

### Locators and page objects

- The ladder: `getByTestId` → `getByRole` → `getByLabel` → `getByPlaceholder` → `getByText` → `getByAltText` / `getByTitle` → CSS. Test ids are PascalCase dot-separated (`Login.Submit`, `OrderRow.Title`), the format `fe-react` and `fe-blazor` generate; a row is picked by its content.
- `visible()` (1.63) instead of `:visible`; `frameLocator` / `contentFrame()` for iframes; `addLocatorHandler` for overlays that may appear; `describe()` on every locator a test asserts on, because Java's `assertThat(locator)` has no message parameter.
- Locators are `private final Locator` fields built in the constructor; a test reaches one only as an assertion target (`error()`), never to act on it. A page takes `(Page page)`; a component takes its root `Locator`, as `SignInForm` does. A design-system widget is a control component at first use (`references/components.md`), held as a field and exposed as intent (`ordersPage.placedOn().select(date)`). The page owns its URL in `goTo()`. Pages are built in the test class, never as fields of `BaseTest`.

### Tests and waiting

- One test class per feature; `@Test(groups = {"login", "smoke"})`: the area and the one tier (`qa/manual/suite-tiers`), and the case id in `@TmsLink`; `@Feature("Login")` on the class where the project uses Allure. A journey is one test shaped by `references/journey-tests.md`.
- Web-first assertions only (`references/assertions.md`); `Locator` has no `getText()`. A longer wait is a longer assertion timeout (`new LocatorAssertions.IsVisibleOptions().setTimeout(...)`; there is no `AssertOptions`), or `page.waitForCondition(...)` for a non-DOM condition.
- Navigate, then assert a landmark. `waitForURL` or `assertThat(page).hasURL(...)` replace `waitForNavigation`.
- The app's own busy signal (loading bar, snackbar) is a named wait on the page or shell component (`waitUntilLoadingBarGone()`, a `waitFor(setState(HIDDEN))` inside), called by the action that triggers it, never by the test.
- `page.waitForResponse(predicate, action)` returns **`Response`**: start the wait and the action in one call, match on URL and method, then assert the status. API responses assert the exact status with the body, inside the client: `Assert.assertEquals(response.status(), HttpURLConnection.HTTP_CREATED, response.text())`.

### Auth and data

- Sign in once per suite run per role (`AuthSetup`, `references/lifecycle.md` §6), save the storage state under `build/.auth/`, and point signed-in classes at it in `contextOptions()`.
- Records a test needs are created by a client on `page.request()` in the class's `@BeforeMethod` and registered with `cleanup`, which deletes them on a pass and logs them on a failure; builders from `qa/java/skills/test-data-builder`. Read-only reference data and pre-clean: `references/lifecycle.md` §7.

### Build

The build is `assets/build.gradle.kts`: the pins above, Allure on allure-java 3, `useTestNG` with `testng.xml`, `PLAYWRIGHT_JAVA_SRC=src/test/java` for trace sources, `installPlaywrightBrowsers` for CI and a `playwright` task for codegen and show-trace. Extend that file; never start a second one.

## A link that opens a new tab

The page method that clicks also waits for the tab, and returns the page object of the new one. The click runs inside the wait, so the
tab cannot open before anyone listens:

```java
public InvoicePage openInvoice() {
    Page invoiceTab = page.waitForPopup(() -> invoiceLink.click());
    return new InvoicePage(invoiceTab);
}
```

```java
InvoicePage invoicePage = orderPage.openInvoice();

assertThat(invoicePage.number()).hasText("INV-2026-0042");
```

- The test never holds a `Page` of its own and never reads `context.pages().get(1)`.
- Both tabs stay usable: Playwright acts on a page without switching to it. The new tab is in the same context, so it is signed in and
  sees `context.route` mocks; a `page.route` mock belongs to the first tab only.
- On a failure the trace holds both tabs. `BaseTest`'s screenshot and video show the first one only.

## Generation steps

1. Detect the installed Playwright, TestNG and Allure versions and the project layout; match them.
2. Confirm the feature, scenarios, locators, auth, data and devices with the user. Write the scenario ×
   oracle table (generation checks §1) before any code. A journey: read `references/journey-tests.md`.
3. If the project has no `BaseTest`, add `assets/BaseTest.java`, `TeardownRegistry.java`, `AuthSetup.java`, `testng.xml` and the build files. If it has
   one with static Playwright fields or `parallel="methods"`, migrate it to the asset's shape first.
4. List the design-system widgets the screen uses. Reuse the project's control in `components/controls/`
   for each, or add one from the matching asset or `references/components.md` before writing the page.
5. For each screen, write or extend `pages/<Name>Page.java` from `assets/LoginPage.java` or
   `assets/OrdersPage.java`: one `private final Locator` per element on the highest ladder rung, controls
   and region components as fields, `goTo()`, intent methods, `describe()` on asserted locators. Add a
   `missing-testids.md` row for every fallback.
6. Write `tests/<Feature>Test.java` from `assets/LoginTest.java` or `assets/OrdersTest.java`: extends
   `BaseTest`; pages built, data seeded and the screen reached in `@BeforeMethod(alwaysRun = true)`; one
   `@Test` per scenario with a `Should_X_When_Y` name and groups, its body only the action and outcome.
7. For signed-in classes, override `contextOptions()` with `AuthSetup.USER_STATE`; for devices, override it with the
   device's options.
8. Run the hallucination gate (generation checks §2) and report every `MISSING` test id. Run `./gradlew installPlaywrightBrowsers test` (0 failures) and debug with `HEADED=1` or
   `PWDEBUG=1`.
