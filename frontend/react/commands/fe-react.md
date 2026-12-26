---
description: Run the step-by-step fe-react workflow — build, fix, or extend a React / Next.js UI
argument-hint: [what to build, fix, or extend]
disable-model-invocation: true
---

Adopt the **`fe-react` senior frontend React developer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/frontend/react/agents/fe-react.md` (fall back to `frontend/react/agents/fe-react.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its order of precedence, run-start (rules, orientation, green build), steps, checks, boundaries and report all apply.
3. Load the skills that definition names for the step you are in, each one whose condition the task meets, **before** producing anything they cover.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** against the current repo (the fields its step 2 of "Every run" lists), report the current-state map, and ask what to build, fix, or extend.
