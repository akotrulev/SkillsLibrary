---
paths:
  - "**/*.feature"
  - "**/src/{test,integrationTest}/java/**/{steps,stepdefs,stepdefinitions,glue,hooks}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/*{Steps,Hooks}.java"
---

<!-- qa-java rules v3 (2026-12-26): BDD. Installed by /qa-java:rules; fit the paths above to the project. -->

# Gherkin and Cucumber-JVM standards

Severity tags as in `qa-java.md`; the codebase wins where it consistently does otherwise.

## Feature files

- Steps are declarative: no `click`, CSS or URL unless that is what is tested. One `When` per scenario; no conjunction steps. *major*
- `Background` holds only preconditions every scenario needs, never a `When`, `Then` or data. *major*
- Variants are a `Scenario Outline`; invalid rows in their own table, tagged `@negative`. *minor*
- One phrasing per concept. A feature ahead of its automation carries a skip tag (`@not-automated`) and a ticket. *minor*
- Tags carry priority, tier, type and `@AC-<n>`; every source case maps to a scenario. *minor*
- No `#` comments or commented-out scenarios; explanation goes under `Feature:`. *minor*

## Step definitions and hooks

- One glue class per domain; Cucumber Expressions over regex. *minor*
- Cucumber ignores the keyword when it matches, so one annotation serves a step used as `Given` and `When`; a second is a duplicate. *major*
- A step never calls a step: both call the same flow. *major*
- One binding per field, filter or column, named for it (`I select {string} for Deal Type filter`), never one taking a field name. *major; blocker for an empty body*
- State arrives through a constructor-injected `TestContext` (PicoContainer): no static state, `ThreadLocal`, string-keyed bag, step inheritance or `new LoginPage(page)`. *major*
- A step is one or two page-object calls: no locator, wait or branch. It may act on a control the page exposes (`filterPage.dealType().selectOption(option)`); page methods are for sequences. *major*
- Page objects are the UI suite's own, exist before the step, and take the `Page` or driver, never `TestContext`. *major*
- `Given` / `When` act; only `Then` asserts. *major*
- Browser lifecycle and teardown live in `@Before` / `@After` hooks, never a step or its constructor; a `Given` may delete a leftover. *major; blocker for a leaked browser*
- The runner is the JUnit Platform `@Suite`, not `@RunWith(Cucumber.class)`. *major*
