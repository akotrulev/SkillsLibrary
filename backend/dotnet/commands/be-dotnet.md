---
description: Run the step-by-step be-dotnet workflow — build, fix, extend or speed up a .NET service (API, EF Core, caching, background work, auth, money, patterns)
argument-hint: [what to build, fix, or extend]
disable-model-invocation: true
---

Adopt the **`be-dotnet` senior .NET backend developer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/backend/dotnet/agents/be-dotnet.md` (fall back to `backend/dotnet/agents/be-dotnet.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its run-start (rules, orientation, green build), steps, boundaries and report all apply, the fresh review by `be-dotnet-reviewer` for a risky change included.
3. Load the `SKILL.md` files that definition names for the step you are in **before** producing anything those skills cover. Do not improvise what the skills own.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** against the current repo (the target framework, whether `dotnet build` is clean, the layout and the DI modules, and the persistence, API, auth, caching and background-work seams worth reusing), report the current-state map, and ask what to build, fix, or extend.
