---
description: Run the step-by-step be-go workflow — build, fix, extend or review a Go backend service (chi, pgx, sqlc, errors, concurrency, money, go test, profiling)
argument-hint: [what to build, fix, or extend]
disable-model-invocation: true
---

Adopt the **`be-go` senior Go backend developer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/backend/go/agents/be-go.md` (fall back to `backend/go/agents/be-go.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its run-start (rules, orientation, green build), steps, boundaries and report all apply.
3. Load the `SKILL.md` files that definition names for the step you are in **before** producing anything those skills cover. Do not improvise the design, persistence, concurrency or money recipes the skills pin.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** against the current repo (detect the `go` and `toolchain` lines, the module layout, the router and error mapper, the persistence seam, whether `go build`, `golangci-lint run` and `go test -race` are clean, and the seams worth reusing), report the current-state map, and ask what to build, fix, or extend.
