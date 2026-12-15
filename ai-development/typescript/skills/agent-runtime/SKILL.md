---
name: agent-runtime
description: Use when writing code against the Anthropic, Claude Agent or Vercel AI SDK in TypeScript. Triggers "call the model", "write the agent loop". Not for loop design (agent-design) or MCP (mcp-builder).
disable-model-invocation: true
---

# Agent runtime — TypeScript SDKs

Every call below was read from the vendor's page on 2026-12-15; the page is cited under each section. Check `package.json` against the versions in Sources first. A call this file does not show is looked up on the vendor page before it is written, or marked unverified in the report. Design rules for the loop are in `ai-development/_shared/agent-design/SKILL.md`; model ids, caching and API parameters are in `ai-development/claude-api/SKILL.md`.

## Choose the SDK

| Need | SDK |
|---|---|
| Your own loop, full control of the request, Claude only | `@anthropic-ai/sdk` |
| Claude Code's agent loop (files, shell, permissions) embedded in your program | `@anthropic-ai/claude-agent-sdk` |
| Several model providers behind one loop | `ai` (Vercel AI SDK) |

Done when the choice is recorded in the plan or the orientation cache with its reason.

## Anthropic SDK

```ts
import Anthropic from "@anthropic-ai/sdk";

const client = new Anthropic({ maxRetries: 2, timeout: 60_000 });

const message = await client.messages.create({
  max_tokens: 1024,
  messages: [{ role: "user", content: "Hello, Claude" }],
  model: "claude-opus-5-5",
});

for (const block of message.content) {
  if (block.type === "text") {
    console.log(block.text);
  }
}
```

- The key comes from `ANTHROPIC_API_KEY` by default. `maxRetries` defaults to 2 and retries connection errors, timeouts, 408, 409, 429 and 5xx. `timeout` is milliseconds per attempt and defaults to 10 minutes. Setting either per request is the second argument: `client.messages.create(params, { maxRetries: 5 })`.
- Streaming: `client.messages.stream({...}).on("text", ...)` and `await stream.finalMessage()` give the accumulated message; `create({ ..., stream: true })` returns an async iterable of events. Break the loop or call `stream.controller.abort()` to cancel. A non-streaming request with `max_tokens` above 21,333 throws `AnthropicError` unless `timeout` is set: stream instead.
- Errors: every API failure is a subclass of `Anthropic.APIError` with `status` and `headers`. `APIUserAbortError` (an aborted `signal`) and `AnthropicError` (the SDK refused) are not `APIError` and need their own catch. Log `_request_id` from the top-level response.
- Browser use is off by default; keep the key on the server.

### Tool runner

```ts
import { betaZodTool } from "@anthropic-ai/sdk/helpers/beta/zod";
import { ToolError } from "@anthropic-ai/sdk/resources/beta/messages";
import { z } from "zod";

const lookupOrder = betaZodTool({
  name: "lookup_order",
  description: "Look up an order by id",
  inputSchema: z.object({ orderId: z.string() }),
  run: async ({ orderId }) => {
    const order = await orders.find(orderId);
    if (order === undefined) {
      throw new ToolError(`No order ${orderId}`);
    }
    return JSON.stringify(order);
  },
});

const finalMessage = await client.beta.messages.toolRunner({
  model: "claude-opus-5-5",
  max_tokens: 1000,
  messages: [{ role: "user", content: "Where is order 42?" }],
  tools: [lookupOrder],
});
```

- `toolRunner` runs the tool loop for you; a throw of `ToolError` with a string or text blocks becomes an error result the model sees, and a plain `Error` is converted to a text block. Use it for loops without custom approval steps; a loop that must pause for approval (agent-design rule 8) is written by hand over `messages.create`.
- `orders` above is an injected collaborator, not a module global.

Source: Anthropic TypeScript SDK, platform.claude.com/docs/en/cli-sdks-libraries/sdks/typescript, read 2026-12-15.

## Claude Agent SDK

```ts
import { query } from "@anthropic-ai/claude-agent-sdk";

for await (const message of query({
  prompt: "Summarise the failing tests",
  options: { maxTurns: 10, maxBudgetUsd: 1, allowedTools: ["Read", "Grep"] },
})) {
  if (message.type === "result") {
    console.log(message.subtype);
  }
}
```

- `query({ prompt, options })` returns a `Query` consumed with `for await`. Options that bound a run: `maxTurns`, `maxBudgetUsd` (a client-side estimate; leave headroom), `abortController`. `allowedTools` auto-approves tools and does not restrict the set. `settingSources: []` loads no user, project or local settings.
- `permissionMode` is one of `default`, `acceptEdits`, `bypassPermissions`, `plan`, `dontAsk`, `auto`. A run with no approver uses `dontAsk`, which denies what would prompt.
- `canUseTool(toolName, input, options)` returns `{ behavior: "allow", updatedInput? }` or `{ behavior: "deny", message }`. It runs only when the permission flow falls through to a prompt, and a permission prompt never times out, so always resolve it.
- The final message has `type: "result"` and `subtype` `success` (with `result`) or one of `error_max_turns`, `error_during_execution`, `error_max_budget_usd`, `error_max_structured_output_retries` (with `errors`). Both carry `total_cost_usd`, an estimate. Map each subtype to a named outcome; none is a silent success.
- In-process tools: `tool(name, description, zodShape, handler)` returns a definition and `createSdkMcpServer({ name, tools })` wraps definitions for the `mcpServers` option. The handler returns `{ content: [{ type: "text", text }] }`. How an SDK tool is named in `allowedTools` is not shown on the page read: check before relying on it.

Source: Claude Agent SDK (TypeScript), code.claude.com/docs/en/agent-sdk/typescript, read 2026-12-15.

## Vercel AI SDK

```ts
import { ToolLoopAgent, tool, isStepCount } from "ai";
import { z } from "zod";

const agent = new ToolLoopAgent({
  model: "anthropic/claude-sonnet-5.5",
  instructions: "You answer order questions.",
  tools: {
    lookupOrder: tool({
      description: "Look up an order by id",
      inputSchema: z.object({ orderId: z.string() }),
      execute: async ({ orderId }) => orders.find(orderId),
    }),
  },
  stopWhen: isStepCount(10),
});

const result = await agent.generate({ prompt: "Where is order 42?" });
console.log(result.text);
```

- `ToolLoopAgent` takes the settings of `generateText` and `streamText` (`tools`, `stopWhen`, `toolChoice`, `output`). The default stop is 20 steps; set `stopWhen` explicitly to fit the budget. `agent.stream({ prompt })` exposes `textStream`.
- A model id is a `provider/model` string. The page did not show how a direct provider package such as `@ai-sdk/anthropic` is constructed: read its page before using one.
- The page uses `isStepCount`; `stepCountIs` appears in older versions. Match the installed `ai` version.

Source: Vercel AI SDK, ai-sdk.dev/docs/agents/building-agents, read 2026-12-15.

## Sources

| Package | Version on npm, 2026-12-15 |
|---|---|
| `@anthropic-ai/sdk` | 1.21.0 |
| `@anthropic-ai/claude-agent-sdk` | 0.3.348 |
| `ai` | 7.1.6 (Node 22+) |
| `zod` | 4.6.7 |

Versions from `registry.npmjs.org/<package>/latest`. An older installed major keeps its own API: read that version's docs, never the table above.
