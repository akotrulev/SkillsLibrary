---
name: ui-tests-review
description: Use when reviewing existing .NET UI test code or page objects (Playwright, Selenium, Appium). Triggers "review this Playwright spec". Not for writing new tests (ui-tests-playwright).
disable-model-invocation: true
---

# QA — UI Test & Page Object Reviewer (.NET / C#)

Reviews .NET UI test code (Playwright .NET, Selenium .NET, Appium .NET) and its page objects against the qa-dotnet rule files. Produces a findings table in the format defined in `CLAUDE.md`. **Does not rewrite the code** — points to the fix and lets the human apply it.

## Inputs needed

1. **Stack** — Playwright .NET, Selenium .NET, or Appium .NET
2. **Files** to review (page objects, `[Test]` classes, fixtures, `BaseTest`/`BasePage`, `.runsettings`, `.csproj`)
3. **Context** — new feature, refactor, or bug fix?
4. **Project conventions** — anything overriding the stack defaults (a different test-id attribute, banned XPath, required `[AllureStep]`)

## Output format

```
| Severity | Location                | Issue                                  | Suggested fix                                               |
|----------|-------------------------|----------------------------------------|-------------------------------------------------------------|
| blocker  | Pages/LoginPage.cs:42   | `Task.Delay(2000)` used as UI sync     | Replace with `Expect(locator).ToBeVisibleAsync()` auto-wait |
| major    | Pages/ProductPage.cs:18 | XPath where a `data-testid` exists     | Switch to `GetByTestId("Inventory.Item")`                   |
| minor    | Pages/CartPage.cs:55    | Inline `Page.Locator("...")` repeated  | Promote to `private readonly ILocator _summary` field       |
| minor    | Tests/OrdersTests.cs:61 | Candidate to delete: asserts the page's headings and columns | A manual case; the journey already passes through the screen |
```

The severity is the tag on the rule broken. End with one line: `Rules: project .claude/rules/qa-dotnet/ | plugin copy (not installed)`.

**Do not rewrite the code during review.** If the user wants a rewrite, hand off to the matching generator skill.

## The checklist is the rule file

Every check, and the severity it reports, lives in one place: the qa-dotnet rule files `automation.md` (core, including roles and comments), `page-objects.md` (pages, components, flows), `web-ui.md` (Playwright, Selenium), `mobile-ui.md` (Appium), `suite-config.md` for a `.runsettings`, `.csproj` or `appsettings*.json` under review, and `analyzers.md` for an `.editorconfig`, `Directory.Build.props` or `BannedSymbols.txt`. What a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

1. **The project's copies first**: `.claude/rules/qa-dotnet/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `qa/dotnet/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/qa-dotnet:rules` installs them.

Read `automation.md`, `page-objects.md` and the stack's file, plus each other file whose `paths:` match a file under review, in full before the first finding. A rule loaded on its own by the session is not enough: a review needs every file that applies. Never review from memory of the rules, and never add a check the files do not contain; propose it as a rule change instead. The mechanics behind the Playwright rules are in `qa/dotnet/skills/ui-test-author/playwright` (`references/lifecycle.md`, `locators.md`, `assertions.md`).

## Version policy

Detect the TFM, NUnit major, `Microsoft.Playwright` (1.63 lane) or `Selenium.WebDriver`, and `Appium.WebDriver` (9 for Appium 3, 8.x for an Appium 2 cloud) first. Code that calls an API the pinned version lacks (`GetPathAsync`, `Within`, `GetByRef` on 1.63; `ILocator.Text`) does not compile: report it as a **blocker**. The rule file's "the codebase wins" line applies: a convention the suite follows consistently is not a finding.

## Procedure

1. Identify the stack from imports and file location; read the rule files, then each file under review end to end.
2. Read every test against `automation.md` twice. **"What is automated":** a test that proves no rule and no access decision (a field's own
   validation, a `401` or `403` per endpoint, the `404` for an unknown id, a create or update that only echoes, one test per changed
   field, page size or sort order, one screen's rendering) is one *minor* row per family, "candidate to delete", with its sites and where
   it is proven instead (`qa/_shared/test-audit`). Never ask for more of them, whatever the suite's habit. Where a candidate carries a case id, name
   the id: the user decides whether that case becomes manual before its test goes.
   **"How a test reads":** the name (one outcome, one condition, 70 characters), the attributes, comments, written types, and each
   assertion as one named value against one literal. A sum, query or cast inside an assertion, and an expected value computed in
   the test, are easy to pass over: look for them.
3. Walk the other rules in this order: async and waiting, errors and cleanup, web-first assertions, lifecycle (`BaseTest`, driver, parallelism), locators, then the rest. Most blockers live there.
4. Per finding: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment. **Do not rewrite the code**; hand off to the matching generator.
