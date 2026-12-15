---
name: unit-testing
description: Use when writing Vitest tests for an agent loop, its tools or an AI library. Triggers "test the agent", "scripted model". Not for real-model evals (ai-feature-testing).
disable-model-invocation: true
---

# Unit-testing agents with a scripted model

A unit test runs the loop in process against a scripted model and asserts the outcome. It never reaches a model vendor, never sleeps, and never reads the real clock. Rules for test code are in `.claude/rules/ai-typescript/ai-typescript-tests.md`; the fixed standard is CLAUDE.md "Test code rules".

## The seam

The loop takes the model as a parameter (agent-design rule 10), so a test passes a scripted one:

```ts
export interface Model {
  nextTurn(conversation: readonly Message[]): Promise<Turn>;
}

export class ScriptedModel implements Model {
  private readonly turns: Turn[];

  constructor(turns: readonly Turn[]) {
    this.turns = [...turns];
  }

  async nextTurn(): Promise<Turn> {
    const turn = this.turns.shift();
    if (turn === undefined) {
      throw new Error("ScriptedModel ran out of turns");
    }
    return turn;
  }
}
```

A `Turn` is either `{ kind: "tool_call", name, input }` or `{ kind: "final", text }`. Production code adapts each SDK to `Model` in one adapter file; the adapter is tested with the SDK's own test double and nothing else.

When the code is written on the Vercel AI SDK, use its mock instead of an adapter: `import { MockLanguageModelV4 } from "ai/test"` with `doGenerate` returning `{ content: [{ type: "text", text }], finishReason: { unified: "stop", raw: undefined }, usage: {...}, warnings: [] }`; `simulateReadableStream` comes from `ai`. The mock's class name carries a spec version: confirm it on ai-sdk.dev/docs/ai-sdk-core/testing for the installed `ai` (read 2026-12-15, `ai` 7.1.6, `MockLanguageModelV4`).

## No-spend guard

A setup file makes any attempt to reach a vendor fail loudly:

```ts
import { beforeEach, afterEach, vi } from "vitest";

const VENDOR_HOSTS = ["api.anthropic.com", "api.openai.com", "generativelanguage.googleapis.com"];

beforeEach(() => {
  vi.stubGlobal("fetch", async (input: RequestInfo | URL) => {
    const url = new URL(input instanceof Request ? input.url : input.toString());
    throw new Error(`No-spend guard: test reached ${url.host}`);
  });
  vi.stubEnv("ANTHROPIC_API_KEY", "");
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
});
```

Register it in `vitest.config.ts` under `test.setupFiles`. The guard blocks every host, not only `VENDOR_HOSTS`; the list names the hosts the failure message should call out. Prove it with one test: a call to `fetch("https://api.anthropic.com")` rejects with the guard's message. `vi.stubEnv` and `vi.unstubAllEnvs` were not on the page read: confirm them on vitest.dev/api/vi before use.

## Fake clock

`vi.useFakeTimers()` then `vi.setSystemTime(new Date("2026-01-01T00:00:00Z"))` pin time; `vi.useRealTimers()` restores it. A wall-clock budget is tested by advancing the fake clock, never by waiting. Inject a `Clock` where the code reads time itself.

## What to test

| Behaviour | Scripted turns | Asserts |
|---|---|---|
| Final answer | one `final` | the outcome is `completed` with the text |
| Tool call then answer | `tool_call`, `final` | the tool ran once with the parsed input; the result reached the next turn |
| Bad tool input | `tool_call` with a wrong shape | the model got an error result and the next turn ran |
| Repeated failure | N failing calls | the run ended with the named reason |
| Each budget | enough turns to reach it | the distinct outcome (`max_turns`, `budget_exceeded`) |
| Abort | a signal aborted mid-run | outcome `aborted`, no further turn |
| Consequential tool | `tool_call` to it | the approver was asked with the exact arguments; a denial returned an error result; no approver means denied |
| Isolation | two principals run in turn | neither sees the other's history |

Each row is one parameterized or one separate test; an assertion states one expected value. A fix ships a test that fails without it.

## Coverage floor

Branch coverage of the code the change wrote is at least 80% (CLAUDE.md "Test code rules"). Vitest reads it from `coverage.thresholds.branches` with the default `v8` provider (vitest.dev/config/coverage, read 2026-12-15). Report `covered_branches ÷ num_branches` over the changed files; only an asserting test counts.
