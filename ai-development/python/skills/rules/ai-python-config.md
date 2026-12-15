---
paths:
  - "**/pyproject.toml"
  - "**/.env*"
---

<!-- ai-python rules v1 (2026-12-15): config. Installed by /ai-python:rules; edit to fit this project. -->

# Python AI project config standards

Severity tags as in the core file. The codebase wins where it consistently differs.

- uv owns the environment: `uv.lock` is committed. *major*
- `requires-python` is never raised as a side effect; 3.13 is primary, 3.12 and 3.14 are supported. *major*
- Model SDK dependencies (`anthropic`, `claude-agent-sdk`) are pinned to the version the code was written against; a major upgrade is its own change. *major*
- `mypy` runs with `strict = true`; strictness is never lowered per package. *major*
- `ruff` is configured once in `pyproject.toml`; no per-file ignore without a recorded reason. *minor*
- pytest registers the no-spend guard through `conftest.py`, and CI runs `pytest --cov-branch` with a floor of 80. *major*
- `.env` files are git-ignored; the repo holds only `.env.example` with names and no values. *blocker*
- No API key, token or model-vendor URL with credentials in any config file. *blocker*
- The model id and every limit (turns, tool calls, cost, timeout) come from one config module read at startup, not from literals in the loop. *major*
