---
paths:
  - "**/{uitests,ui-tests,mobiletests,mobile-tests,e2e,e2e-tests}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/{pages,pageobjects,screens,components,flows}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/*{Page,Screen}.java"
  - "**/pom/**/*.java"
---

<!-- qa-java rules v3 (2026-12-26): UI and mobile. Installed by /qa-java:rules; fit the paths above to the project. -->

# Java UI and mobile test standards

Severity tags as in the core rules. The codebase wins where it consistently differs. Page, component and flow objects are `qa-java-page-objects.md`. Playwright for Java is 1.63: no 1.64-only API.

- Test id first: Playwright test id → role → label → text → CSS; Selenium `data-test` → id → CSS → XPath; Appium id → native → XPath. Ids are static: no index, key or state. *major*
- A fallback locator is a `missing-testids.md` row; no locator is invented. *minor*
- Scope instead of picking; `nth()` / `first()` only where order is the behaviour. Never assert on an `or()` locator. *major*
- Tests never call `driver.findElement`, `page.locator` or `page.navigate`. *major*
- Drivers come from the base or factory, never `new ChromeDriver()`, `Playwright.create()` or `new AndroidDriver()` in a test. Playwright and Appium: instance fields, no `ThreadLocal`, no `@DataProvider(parallel = true)`; suite parallelism is `qa-java-suite.md`. Selenium: a `ThreadLocal<WebDriver>` factory. *blocker*
- Explicit waits only, never mixed with an implicit wait; no forced click (`setForce(true)`, `JavascriptExecutor`). Playwright: web-first assertions, no `NETWORKIDLE`, `waitForNavigation` or page-level selector API. *major*
- On a server-rendered page the page object waits for the app's `data-hydrated="true"` (on `<body>`, or on the island's root) before the first interaction; never visibility. No signal is a `missing-testids.md` row for `fe-*`. *major*
- Server-rendered content and `Cache-Control` are asserted on the raw HTML fetched through a `PageHtmlClient`, per `rendering_plan` route; a test never calls `page.request().get`. *major*
- Sign in once per role per run; reuse the storage state. *major*
- Evidence comes from the base class. *minor*
- Appium: platform differences live in the finder, not an `if`; app state reset per test; OS dialogs go through `mobile:` commands; no `TouchAction`, `resetApp`, `@AndroidFindBy` or `PageFactory`. *major; blocker for leaked state*
