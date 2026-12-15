---
paths:
  - "**/*.test.ts"
  - "**/*.spec.ts"
  - "**/tests/**/*.ts"
  - "**/__tests__/**/*.ts"
---

<!-- ai-typescript rules v1 (2026-12-15): tests. Installed by /ai-typescript:rules; edit to fit this project. -->

# TypeScript AI test standards (Vitest)

Severity tags as in the core file. The codebase wins where it consistently differs. The recipes are in the `unit-testing` skill, loaded by the `ai-typescript` agent.

- No test reaches a model vendor: the no-spend guard is registered in `test.setupFiles`, and one test proves it rejects a vendor call. *blocker*
- The loop is driven by a scripted model passed as a parameter; never `vi.mock` the module under test or a vendor SDK. *major*
- Names read `should <outcome> when <condition>`; Arrange / Act / Assert is the explanation, no comments. *minor*
- Each assertion expects one value, never an `||` or an `oneOf`; a run's outcome is asserted against its named value. *major*
- No `try`/`catch`, `if`, `for` or ternary in a test body: `await expect(...).rejects`, and `it.each` for variation. *major*
- Time is the fake clock (`vi.useFakeTimers`, `vi.setSystemTime`); no real sleep, no `setTimeout` wait. *major*
- A test goes through the loop's or tool's public entry and asserts what comes out: the outcome, the result envelope, the approval request. No call assertion on a collaborator the unit owns. *major*
- Every budget, approval, abort and repair branch has a test that reaches it. *major*
- Test data comes from builders; expected values are literals from the case, never recomputed. *minor*
- Tests are independent and keep no state across files; globals stubbed in a test are restored in `afterEach`. *major*
- New code ships with tests covering at least 80% of the branches it wrote, measured as `covered ÷ total` branches over the changed files with the `v8` provider; only an asserting test counts. *major*
