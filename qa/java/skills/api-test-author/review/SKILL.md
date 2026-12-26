---
name: api-tests-review
description: Use when reviewing existing Java API test code (RestAssured + TestNG) for quality. Triggers "review this API test". Not for writing new tests (api-tests).
disable-model-invocation: true
---

# QA — API Test Reviewer (Java / RestAssured + TestNG)

Reviews Java API test code (tests, clients, DTOs) against the qa-java rule files. Produces a findings table in the `CLAUDE.md` review format. Does **not** rewrite — points to the fix and lets the human apply it.

## Inputs needed

1. **Files** under review — TestNG test class, `{Resource}Client`, record DTOs
2. **Endpoint contract** if available (OpenAPI snippet, sample 4xx body) — needed to grade error-body assertions
3. **Project conventions** that override defaults (e.g. project standardized on `ProblemDetailsDto` rather than `ErrorDto`)

## The checklist is the rule file

Every check, and the severity it reports, lives in one place: the qa-java rule files `qa-java.md` (core), `qa-java-api.md`, and `qa-java-data.md`, `qa-java-suite.md` or `qa-java-lint.md` when the files under review match their `paths:`. What a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

1. **The project's copies first**: `.claude/rules/qa-java/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `qa/java/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/qa-java:rules` installs them.

Read `qa-java.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. A rule loaded on its own by the session is not enough: a review needs every file that applies, not just the ones the session happened to open. Never review from memory of the rules, and never add a check the files do not contain; propose it as a rule change instead. A clock, race or duplicate-delivery test is also held to the hard rules of `qa/java/skills/time-and-concurrency-testing`.

**Version policy.** Detect TestNG, RestAssured or Playwright Java, and allure-java first; the rule files' "the codebase wins" line applies, so a convention the suite follows consistently (its casing, its error DTO) is not a finding. It never makes an extra field or `401` test welcome.

## Procedure

1. Confirm the runner and the HTTP client from the imports (TestNG; RestAssured or Playwright's `APIRequestContext`), read the rule files, then
   the whole vertical slice (test, client and DTOs together): cross-file issues are usually the real bugs.
2. Read every test against `qa-java.md` twice. **"What is automated":** a test that proves no rule and no access decision (a field's own
   validation, a `401` or `403` per endpoint, the `404` for an unknown id, a create or update that only echoes, one test per changed
   field, page size or sort order, one screen's rendering) is one *minor* row per family, "candidate to delete", with its sites and where
   it is proven instead (`qa/_shared/test-audit`). Never ask for more of them, whatever the suite's habit. Where a candidate carries a case id, name
   the id: the user decides whether that case becomes manual before its test goes.
   **"How a test reads":** the name (one outcome, one condition, 70 characters), the annotations, comments, and each
   assertion as one named value against one literal. A stream, sum or cast inside an assertion, a `SoftAssert` without `assertAll()`, and an
   expected value computed in the test are easy to pass over: look for them.
3. Walk the other rules in this order: exact status and the reason of a refusal, errors and cleanup, hooks and waiting, then the rest. Most blockers live there. An API with no route walk is one *major* row.
4. Per finding: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment.
5. **Do not rewrite the code.** Hand off to `qa/java/skills/api-test-author/writer` (or `playwright`) if the user wants the rewrite.

## Output format

```
| Severity | Location                       | Issue                                             | Suggested fix                                                               |
|----------|--------------------------------|---------------------------------------------------|-----------------------------------------------------------------------------|
| blocker  | tests/OrderRuleTest.java:67    | `Thread.sleep(2000)` between create and read      | Remove — the create is synchronous; rely on the response body               |
| major    | tests/OrderRuleTest.java:88    | The cap's refusal asserts only `422`              | Assert the reason `quantity-cap` and read the order back unchanged          |
| major    | tests/OrderRuleTest.java:103   | A stream sums `total` inside the assertion        | Move it to `OrderClient.totalOf`, assert `new BigDecimal("120.50")`         |
| major    | clients/OrderClient.java:55    | Raw `getById` deserializes and returns `OrderDto` | Return `Response`; deserialization belongs in the typed overload            |
| minor    | tests/OrderRuleTest.java:14    | Test name `test1`                                 | Rename to its rule: `Should_ChargeTheTierPrice_When_QuantityReachesTheTier` |
| minor    | tests/OrderTest.java:120, 131  | Candidate to delete: a `401` test per endpoint    | The route walk covers them; delete once it is green                         |
```

End with one line: `Rules: project .claude/rules/qa-java/ | plugin copy (not installed)`.
