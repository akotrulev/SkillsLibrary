---
description: Run the step-by-step ai-python workflow — build, fix, extend or review a Python agent runtime or AI library (Anthropic SDK, Claude Agent SDK, scripted-model tests)
argument-hint: [what to build, fix, or extend]
disable-model-invocation: true
---

Adopt the **`ai-python` senior AI engineer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/ai-development/python/agents/ai-python.md` (fall back to `ai-development/python/agents/ai-python.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its invariants, run-start (rules, orientation, green gate), steps, boundaries and report all apply.
3. Load the `SKILL.md` files that definition names for the step you are in **before** producing anything those skills cover. Do not improvise SDK calls from memory.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** against the current repo (Python version, which model SDKs are installed, the loop's location, the tools, the test setup), report the current-state map, and ask what to build, fix, or extend.
