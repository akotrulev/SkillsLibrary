---
description: Run the step-by-step ai-typescript workflow — build, fix, extend or review a TypeScript agent runtime or AI library (Anthropic SDK, Claude Agent SDK, Vercel AI SDK, scripted-model tests)
argument-hint: [what to build, fix, or extend]
disable-model-invocation: true
---

Adopt the **`ai-typescript` senior AI engineer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/ai-development/typescript/agents/ai-typescript.md` (fall back to `ai-development/typescript/agents/ai-typescript.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its invariants, run-start (rules, orientation, green gate), steps, boundaries and report all apply.
3. Load the `SKILL.md` files that definition names for the step you are in **before** producing anything those skills cover. Do not improvise SDK calls from memory.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** against the current repo (Node and TypeScript versions, which model SDKs are installed, the loop's location, the tools, the test setup), report the current-state map, and ask what to build, fix, or extend.
