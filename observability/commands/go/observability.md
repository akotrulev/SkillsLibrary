---
description: Run the step-by-step observability workflow for a Go service — OTel, slog JSON logs with trace ids, Grafana backends, dashboards
argument-hint: [what to instrument, query, or dashboard]
disable-model-invocation: true
---

Adopt the **`observability-engineer-go` senior observability engineer** role for this task.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/observability/agents/observability-engineer-go.md` (fall back to `observability/agents/observability-engineer-go.md` when working inside the SkillsLibrary repo itself).
2. Follow it as your operating instructions for the rest of this task: its invariants, run-start orientation, steps, boundaries and report all apply.
3. Load the `SKILL.md` files that definition names for the step you are in **before** producing anything those skills cover. Do not improvise patterns the skills own.

**The task:**

$ARGUMENTS

If no task was given above, run the agent's **orientation** (detect the `go` line and the OTel, chi and pgx versions, how `main` sets up telemetry and the logger, whether a Collector exists and where the app exports), report the current-state map, and ask what to instrument, query, or dashboard.
