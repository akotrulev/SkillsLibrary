---
paths:
  - "**/tests/**/*.py"
  - "**/{test_*,*_test,conftest}.py"
---

<!-- be-python rules v3 (2026-12-10): tests. Installed by /be-python:rules; edit to fit this project. -->

# Python test standards (pytest)

Severity tags as in the core Python rules. The codebase wins where it consistently differs.

- In process only: no `docker run`, no HTTP call to the worker, no network; those belong to the container contract suite. *major*
- Names read `test_should_<outcome>_when_<condition>`; Arrange / Act / Assert is the explanation, no comments. *minor*
- Each assertion expects one value (`verdict.reason == "polyglot"`), never `in (…)` or `or`. *major*
- No `try`/`except` in a test body (`pytest.raises(Type, match=…)`), no `if`/`for` driving assertions (`parametrize` with readable `id=`s). *major*
- Fake a collaborator with a plain class implementing its `Protocol`; never `mock.patch` the module under test, expose the seam. *major*
- A test calls public names and asserts the return value or bytes written; never a `_private` name from outside its module, never `assert_called*` on a collaborator the module owns. *major*
- Hostile fixtures come from builders in `tests/fixtures.py`, each with a test proving it is hostile (a strip test on a JPEG with no GPS proves nothing). *major* No checked-in binary fixture. *minor*
- `tmp_path` only; no module-level image or shared `BytesIO`; environment changed only via `monkeypatch`; any order. *major*
- Model tests carry `@pytest.mark.model`, skip (reported) when `U2NET_HOME` is unset, and assert one geometric fact, never a pixel-exact mask. *major*
- Every new test is seen red (break the guarded line, then restore it); a fix ships a regression test that fails without it. *major*
- No unseeded randomness or locale-dependent formatting in a test. *minor*
- Every `Rejected.reason` literal is some test's expected value. *minor*
- A failed validation asserts `errors()[0]["loc"]` and `["type"]`, never the message. *minor*
- No tests of type aliases, `Literal` sets or the `Settings` field list; `hypothesis` is bounded and never generates images. *minor*
- New code ships with tests covering at least 80% of the branches it wrote (90% for costly code: limits, sanitising, deletion; an unreachable branch is deleted, not tested), measured as `covered_branches ÷ num_branches` from `pytest --cov-branch`, not `percent_covered`. Only an asserting test counts; exclusions are named, never `# pragma: no cover` on behaviour. *major*
