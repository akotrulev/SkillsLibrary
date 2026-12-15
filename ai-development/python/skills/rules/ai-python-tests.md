---
paths:
  - "**/tests/**/*.py"
  - "**/{test_*,*_test,conftest}.py"
---

<!-- ai-python rules v1 (2026-12-15): tests. Installed by /ai-python:rules; edit to fit this project. -->

# Python AI test standards (pytest)

Severity tags as in the core file. The codebase wins where it consistently differs. The recipes are in the `unit-testing` skill, loaded by the `ai-python` agent.

- No test reaches a model vendor: the no-spend guard is an `autouse` fixture in `conftest.py`, and one test proves it rejects a vendor call. *blocker*
- The loop is driven by a scripted model passed as a parameter; never `mock.patch` the module under test or a vendor SDK. *major*
- Names read `test_should_<outcome>_when_<condition>`; Arrange / Act / Assert is the explanation, no comments. *minor*
- Each assertion expects one value, never `in (...)` or `or`; a run's outcome is asserted against its named value. *major*
- No `try`/`except`, `if`, `for` or conditional expression in a test body: `pytest.raises(Type, match=...)`, and `parametrize` with readable `id=`s for variation. *major*
- Time is an injected clock; no `time.sleep`, no `asyncio.sleep` wait on real time. *major*
- A test goes through the loop's or tool's public entry and asserts what comes out: the outcome, the result envelope, the approval request. No `assert_called*` on a collaborator the unit owns, no `_private` name. *major*
- Every budget, approval, cancellation and repair branch has a test that reaches it. *major*
- Test data comes from builders; expected values are literals from the case, never recomputed. *minor*
- Tests are independent and keep no state across files; the environment changes only through `monkeypatch`, which restores it. *major*
- A failed validation asserts `errors()[0]["loc"]` and `["type"]`, never the message. *minor*
- New code ships with tests covering at least 80% of the branches it wrote, measured as `covered_branches ÷ num_branches` from `pytest --cov-branch`, not `percent_covered`; only an asserting test counts. *major*
