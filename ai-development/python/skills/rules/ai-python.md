---
paths:
  - "**/*.py"
---

<!-- ai-python rules v1 (2026-12-15): core. Installed by /ai-python:rules; edit to fit this project, re-run to compare with the plugin's copy. -->

# Python AI code standards

Apply these to every Python file that builds an agent loop, a tool or a model call. The tag after a rule is the review severity: **blocker** ships a bug, a leak or an uncapped spend, **major** is a design or correctness problem, **minor** is style. Tests and config have their own files. The loop design is `ai-development/_shared/agent-design/SKILL.md`, read by the `ai-python` agent; SDK syntax is in its `agent-runtime` skill. On a project that still uses the frozen `be-python`, its upload-processing worker is not governed here.

**The codebase wins.** Where the project consistently does something another way, follow it. Detect `requires-python` (3.13 primary, 3.12 and 3.14 supported) and each model SDK's version before writing, and never use an API newer than the installed one. Never raise `requires-python` as a side effect.

## Simplicity

- Write the simplest thing that meets the requirement, then stop: no `Protocol` with one implementer that nothing fakes, no `*Manager` / `*Helper` class, no layer that only forwards, no option nothing sets. The model seam is the one `Protocol` the loop always has. *major, fix by inlining*

## Types

- `mypy --strict` is clean; no `Any` that escapes a boundary, no `cast` to silence an error, no bare `# type: ignore` (a `# type: ignore[code]` carries a reason). *major*
- Every tool input and every model output that is parsed is validated with pydantic at the boundary; the type is the model, never a dict beside it. A failed validation is caught as `ValidationError` and returned as an error result. *major*
- An expected failure is a returned value: a frozen model or dataclass `ToolOk | ToolError` with a closed `Literal` `code`, consumed with `match` and `assert_never` in the last case. A tool never raises for one. *major*
- Frozen dataclasses or `model_config = ConfigDict(frozen=True)` for data that does not change; tagged unions over optional-field bags. *minor*

## Loop and tools

- One loop function per agent; it takes the model, the tools, the clock and the limits as parameters. *major*
- Every run has a turn cap, a tool-call cap, a cost or token cap and cancellation; each ends with a named outcome. *blocker*
- A consequential tool is flagged and runs only after an approval decision; no approver means denied. *blocker*
- A tool receives its principal and credentials through its context argument; no module-level cache, client or history keyed by nothing. *blocker*
- Tool definitions and the system prompt are built once and sorted; nothing per-request precedes them in the request. *minor*

## State and errors

- Constructor or closure injection; no module-level mutable state; constants are fine. *major*
- Async all the way: no blocking call (`time.sleep`, `requests`, sync SDK client) inside a coroutine, no `asyncio.run` inside library code, no un-awaited coroutine, no un-owned `asyncio.create_task`. *major*
- No bare `except:` and no empty `except Exception`. An unexpected exception is caught once at the loop boundary, logged with the run id, and returned as `internal` with no traceback. *blocker*
- Retries belong to the SDK client (`max_retries`, `timeout`); do not wrap them in a second retry loop. *minor*

## Secrets and logs

- API keys come from the environment through the config module, once at startup; never in source, a test, a log or a prompt. *blocker*
- Structured logging with fields; log run id, principal id, turn, tool name, outcome, tokens, duration. Never log secrets, credentials or full prompts at info, and never set `ANTHROPIC_LOG=debug` where logs are shipped (it logs request bodies). *major*
- User or tool-supplied text is data in the conversation, never concatenated into the system prompt. *blocker*
