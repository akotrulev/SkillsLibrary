---
paths:
  - "**/*.ts"
  - "**/*.tsx"
---

<!-- ai-typescript rules v1 (2026-12-15): core. Installed by /ai-typescript:rules; edit to fit this project, re-run to compare with the plugin's copy. -->

# TypeScript AI code standards

Apply these to every TypeScript file that builds an agent loop, a tool or a model call. The tag after a rule is the review severity: **blocker** ships a bug, a leak or an uncapped spend, **major** is a design or correctness problem, **minor** is style. Tests and config have their own files. The loop design is `ai-development/_shared/agent-design/SKILL.md`, read by the `ai-typescript` agent; SDK syntax is in its `agent-runtime` skill.

**The codebase wins.** Where the project consistently does something another way, follow it. Detect the Node major, the `typescript` version and each model SDK's version before writing, and never use an API newer than the installed one.

## Simplicity

- Write the simplest thing that meets the requirement, then stop: no interface with one implementer that nothing fakes, no `*Manager` / `*Helper` class, no layer that only forwards, no option nothing sets. The model seam is the one interface the loop always has. *major, fix by inlining*

## Types

- `strict: true`; no `any`, no `as` to silence an error, no `@ts-ignore` (a `@ts-expect-error` carries a reason). *major*
- Every tool input and every model output that is parsed is validated with Zod at the boundary; the type is `z.infer` of the schema, never hand-written beside it. *major*
- An expected failure is a returned value: `{ ok: true, data } | { ok: false, error: { code, message, retryable } }` with a closed `code` union, consumed with an exhaustive `switch` and no `default`. A tool never throws for one. *major*
- `readonly` and `as const` for data that does not change; discriminated unions over optional-field bags. *minor*

## Loop and tools

- One loop function per agent; it takes the model, the tools, the clock and the limits as parameters. *major*
- Every run has a turn cap, a tool-call cap, a cost or token cap and an `AbortSignal`; each ends with a named outcome. *blocker*
- A consequential tool is flagged and runs only after an approval decision; no approver means denied. *blocker*
- A tool receives its principal and credentials through its context argument; no module-level cache, client or history keyed by nothing. *blocker*
- Tool definitions and the system prompt are built once and sorted; nothing per-request precedes them in the request. *minor*

## State and errors

- Constructor or closure injection; no module-level mutable state; constants are fine. *major*
- Async all the way: no `.then().catch()` chains, no floating promise, no `await` in a loop where `Promise.all` is correct and the calls are independent. *major*
- No empty `catch`. An unexpected exception is caught once at the loop boundary, logged with the run id, and returned as `internal` with no stack. *blocker*
- Retries belong to the SDK client (`maxRetries`, `timeout`); do not wrap them in a second retry loop. *minor*

## Secrets and logs

- API keys come from the environment through the config module, once at startup; never in source, a test, a log or a prompt. *blocker*
- Structured logging with message templates and fields; log run id, principal id, turn, tool name, outcome, tokens, duration. Never log secrets, credentials or full prompts at info. *major*
- User or tool-supplied text is data in the conversation, never concatenated into the system prompt. *blocker*
