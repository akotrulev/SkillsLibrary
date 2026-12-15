---
name: agent-design
description: Use when designing or changing an agent loop, its tools, budgets or approval gates. Triggers "design the agent", "add a tool". Not for SDK syntax (agent-runtime) or MCP servers (mcp-builder).
disable-model-invocation: true
---

# Agent design

The stack-neutral rules for a program in which a model chooses the next step. Each lane's `agent-runtime` skill gives the SDK syntax; the lane's rule files give the language standards.

## Rules

1. **One loop per agent.** The loop is a single function: send the conversation, run the tool calls the model asked for, append the results, stop on a final answer or a limit. Sub-agents are separate loops with their own tools and budgets, never branches inside one loop. Done when the loop has one place where a turn starts and one where the run ends.
2. **A tool is a typed function.** Its input is validated against a schema at the boundary (Zod in TypeScript, pydantic in Python) before any code runs. Its name says what it does, its description says when to call it and when not to, and its output is the response envelope below.
3. **One result envelope.** A tool returns `{ ok: true, data }` or `{ ok: false, error: { code, message, retryable } }` with a closed set of codes. A model-visible error says what to change in the next call. A tool never throws for an expected failure; an unexpected one is caught once at the loop, logged, and returned as `internal` with no stack.
4. **Tool errors repair; they do not abort.** A validation or domain error goes back to the model as an error result so it can correct the call. The loop gives up after a fixed number of consecutive failed calls of the same tool, and ends with a named reason.
5. **Isolate per principal.** Conversation history, tool credentials and caches belong to one principal (user, tenant, job). A tool receives the principal through its context argument, never through module state, and a result computed for one principal is never cached for another.
6. **Every run has budgets and a kill switch.** Cap turns, tool calls, tokens or cost, and wall-clock time, and accept an abort signal. Hitting a limit ends the run with a distinct outcome (`max_turns`, `budget_exceeded`, `aborted`), never a silent truncation. Done when each limit has a test that reaches it.
7. **Keep the prompt prefix stable.** Order the request as system prompt, tool definitions, then conversation; put nothing that changes per request (time, ids, user text) before the stable part, so prompt caching can reuse the prefix. Tool definitions are sorted and built once. Read the model vendor's caching rules in `ai-development/claude-api/SKILL.md` before choosing breakpoints.
8. **Consequential tools wait for a human.** A tool that sends, pays, deletes or changes shared state is declared `consequential`, and the loop pauses for an approval decision before running it. The approval is requested with the exact arguments, a denial returns to the model as an error result, and a run with no approver denies by default.
9. **Log decisions, never content you must protect.** Log per turn: run id, principal id, turn number, tool name, outcome code, token counts, duration. Never log secrets, credentials, raw tool results from private sources or full prompts at info level. Redact before logging, not after.
10. **The model is an injected dependency.** The loop takes the model as a parameter (a function or interface), so a test supplies a scripted one and a deployment supplies the real one. Time and randomness are injected the same way.

## Fences

- Model-specific API detail (parameters, caching syntax, model ids) is `ai-development/claude-api/SKILL.md`.
- Building an MCP server or CLI over a project's capabilities is `tooling:mcp-builder`.
- Real-model evals and red-teaming are `qa-dotnet`'s `ai-feature-testing` and `ai-answer-quality-testing`.
- How an AI feature behaves on screen is `design:ai-experience`.
