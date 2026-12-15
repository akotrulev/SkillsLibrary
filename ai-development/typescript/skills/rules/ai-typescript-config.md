---
paths:
  - "**/package.json"
  - "**/tsconfig*.json"
  - "**/vitest.config.*"
  - "**/.env*"
---

<!-- ai-typescript rules v1 (2026-12-15): config. Installed by /ai-typescript:rules; edit to fit this project. -->

# TypeScript AI project config standards

Severity tags as in the core file. The codebase wins where it consistently differs.

- `tsconfig` sets `"strict": true`; strictness is never lowered per package. *major*
- Model SDK dependencies are pinned to the version the code was written against (`@anthropic-ai/sdk`, `@anthropic-ai/claude-agent-sdk`, `ai`); a major upgrade is its own change. *major*
- `engines.node` names a supported Node (24 active, 22 maintenance); Node 20 is end of life. *minor*
- `vitest.config` registers the no-spend guard in `test.setupFiles` and sets `coverage.thresholds.branches` to at least 80. *major*
- `.env` files are git-ignored; the repo holds only `.env.example` with names and no values. *blocker*
- No API key, token or model-vendor URL with credentials in any config file. *blocker*
- The model id and every limit (turns, tool calls, cost, timeout) come from one config module read at startup, not from literals in the loop. *major*
