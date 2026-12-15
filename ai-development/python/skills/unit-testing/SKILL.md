---
name: unit-testing
description: Use when writing pytest tests for an agent loop, its tools or an AI library. Triggers "test the agent", "scripted model". Not for real-model evals (ai-feature-testing).
disable-model-invocation: true
---

# Unit-testing agents with a scripted model

A unit test runs the loop in process against a scripted model and asserts the outcome. It never reaches a model vendor, never sleeps, and never reads the real clock. Rules for test code are in `.claude/rules/ai-python/ai-python-tests.md`; the fixed standard is CLAUDE.md "Test code rules".

## The seam

The loop takes the model as a parameter (agent-design rule 10), so a test passes a scripted one:

```python
from collections.abc import Sequence
from dataclasses import dataclass
from typing import Protocol

@dataclass(frozen=True)
class ToolCall:
    name: str
    input: dict[str, object]

@dataclass(frozen=True)
class Final:
    text: str

Turn = ToolCall | Final

class Model(Protocol):
    async def next_turn(self, conversation: Sequence[object]) -> Turn: ...

class ScriptedModel:
    def __init__(self, turns: Sequence[Turn]) -> None:
        self._turns = list(turns)

    async def next_turn(self, conversation: Sequence[object]) -> Turn:
        if not self._turns:
            raise AssertionError("ScriptedModel ran out of turns")
        return self._turns.pop(0)
```

Production code adapts each SDK to `Model` in one adapter module; the adapter is tested with the SDK's own test double and nothing else.

## No-spend guard

An `autouse` fixture in `conftest.py` makes any attempt to reach a vendor fail loudly. pytest's `monkeypatch` restores every change after the test (docs.pytest.org/en/stable/how-to/monkeypatch.html, read 2026-12-15):

```python
import pytest

@pytest.fixture(autouse=True)
def no_spend_guard(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.delenv("ANTHROPIC_API_KEY", raising=False)
    monkeypatch.delattr("anthropic.AsyncAnthropic.__init__")
    monkeypatch.delattr("anthropic.Anthropic.__init__")
```

The page's own example is `monkeypatch.delattr("requests.sessions.Session.request")`; the SDK-class form above follows the same call and was not run: the SDK sends requests with `httpx2` (platform.claude.com/docs/en/cli-sdks-libraries/sdks/python, read 2026-12-15), so confirm the attribute path against the installed `anthropic` before relying on it, and prove the guard with one test: constructing `AsyncAnthropic()` raises. `pytest-socket` (0.8.1 on PyPI, 2026-12-15) blocks sockets as an alternative; its API was not read: unverified.

## Async tests

pytest-asyncio 1.5.0 (PyPI, 2026-12-15) runs `async def` tests. Its `asyncio_mode` is `strict` by default and `auto` is set in the config file (`asyncio_mode = auto`, pytest-asyncio.readthedocs.io, configuration page, read 2026-12-15). That page shows only the `pytest.ini` form: put the key under `[tool.pytest.ini_options]` in `pyproject.toml` only after confirming it loads. How to mark a test in strict mode was not on the page: unverified.

## Fake clock

Inject a `Clock` (a `Protocol` with `now()`) and pass a fixed one in the test; a wall-clock budget is tested by advancing it, never by waiting. No library is assumed.

## What to test

| Behaviour | Scripted turns | Asserts |
|---|---|---|
| Final answer | one `Final` | the outcome is `completed` with the text |
| Tool call then answer | `ToolCall`, `Final` | the tool ran once with the parsed input; the result reached the next turn |
| Bad tool input | `ToolCall` with a wrong shape | the model got an error result and the next turn ran |
| Repeated failure | N failing calls | the run ended with the named reason |
| Each budget | enough turns to reach it | the distinct outcome (`max_turns`, `budget_exceeded`) |
| Cancellation | the cancel flag set mid-run | outcome `aborted`, no further turn |
| Consequential tool | `ToolCall` to it | the approver was asked with the exact arguments; a denial returned an error result; no approver means denied |
| Isolation | two principals run in turn | neither sees the other's history |

Each row is one parameterized or one separate test; an assertion states one expected value. A fix ships a test that fails without it.

## Coverage floor

Branch coverage of the code the change wrote is at least 80% (CLAUDE.md "Test code rules"). Run `pytest --cov=<package> --cov-branch --cov-fail-under=80` (pytest-cov, pytest-cov.readthedocs.io/en/latest/config.html, read 2026-12-15; pytest-cov 7.1.0). `--cov-fail-under` checks the whole package, not the change: report `covered_branches ÷ num_branches` over the changed files; only an asserting test counts. Restricting the report to changed files is not documented on that page.
