---
name: api-tests-review
description: Use when reviewing existing .NET API test code (NUnit + RestSharp) for quality. Triggers "review this API test". Not for writing new tests (api-tests).
disable-model-invocation: true
---

# QA — API Test Reviewer (.NET / NUnit + RestSharp)

Reviews .NET API test code (tests, clients, DTOs) against the qa-dotnet rule files. Produces a findings table in the `CLAUDE.md` review format. Does **not** rewrite — points to the fix and lets the human apply it.

## Inputs needed

1. **Files** under review — test fixture, RestSharp client, DTO
2. **Endpoint contract** if available (OpenAPI snippet, sample 4xx body) — needed to grade `ProblemDetails` / error-body assertions
3. **Project conventions** that override defaults (e.g. project standardized on `ErrorDto` rather than `ProblemDto`)

## The checklist is the rule file

Every check, and the severity it reports, lives in one place: the qa-dotnet rule files `automation.md` (core), `api.md`, and `test-data.md`, `db-verification.md`, `suite-config.md` or `analyzers.md` when the files under review match their `paths:`. What a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

1. **The project's copies first**: `.claude/rules/qa-dotnet/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `qa/dotnet/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/qa-dotnet:rules` installs them.

Read `automation.md` and `api.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. A rule loaded on its own by the session is not enough: a review needs every file that applies. Never review from memory of the rules, and never add a check the files do not contain; propose it as a rule change instead.

## Version policy

Detect the TFM, NUnit major and client library first (`RestSharp`, `Microsoft.Playwright`, `HttpClient`). The rule file's "the codebase wins" line applies: a convention the suite follows consistently (an established naming shape, an `ErrorDto` in place of `ProblemDto`) is not a finding. It never makes an extra field or `401` test welcome.

## Procedure

1. Read the rule files, then the whole of each file under review (test, client and DTO together); cross-file issues are usually the real bugs.
2. Read every test against `automation.md` twice. **"What is automated":** a test that proves no rule and no access decision (a field's own
   validation, a `401` or `403` per endpoint, the `404` for an unknown id, a create or update that only echoes, one test per changed
   field, page size or sort order, one screen's rendering) is one *minor* row per family, "candidate to delete", with its sites and where
   it is proven instead (`qa/_shared/test-audit`). Never ask for more of them, whatever the suite's habit. Where a candidate carries a case id, name
   the id: the user decides whether that case becomes manual before its test goes.
   **"How a test reads":** the name (one outcome, one condition, 70 characters), the attributes, comments, written types, and each
   assertion as one named value against one literal. A sum, query or cast inside an assertion, and an expected value computed in
   the test, are easy to pass over: look for them.
3. Walk the other rules in this order: exact status and the reason of a refusal, errors and cleanup, async and waiting, then the rest. Most blockers live there. An API with no route walk is one *major* row.
4. Per finding: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment.
5. **Do not rewrite the code.** Hand off to `qa/dotnet/skills/api-test-author/writer` (or `playwright`) if the user wants the rewrite.

## Output format

```
| Severity | Location                                          | Issue                                                       | Suggested fix                                                          |
|----------|---------------------------------------------------|-------------------------------------------------------------|------------------------------------------------------------------------|
| blocker  | ApiTests/Tests/OrderTests.cs:67                   | `Thread.Sleep(2000)` between create and read                | Remove — the create is synchronous; rely on response body              |
| major    | ApiTests/Tests/OrderTests.cs:88                   | The cap's refusal asserts only `422`                        | Assert the reason `quantity-cap` and read the order back unchanged     |
| major    | ApiTests/Tests/OrderTests.cs:103                  | `orders.Sum(o => o.Total)` inside the assertion             | Move it to `OrderClient.GetCustomerTotalAsync`, assert `120.50m`       |
| minor    | ApiTests/Clients/OrderClient.cs:42                | Raw integer `200` in expected status                        | Use `HttpStatusCode.OK`                                                |
| minor    | ApiTests/Tests/OrderTests.cs:14                   | Test name `Test1`                                           | Rename to its rule: `Should_ChargeTheTierPrice_When_QuantityReachesTheTier` |
| minor    | ApiTests/Tests/OrderTests.cs:120, 131, 142        | Candidate to delete: a `401` test per endpoint              | The route walk covers them; delete once it is green                    |
```

End with one line: `Rules: project .claude/rules/qa-dotnet/ | plugin copy (not installed)`.
