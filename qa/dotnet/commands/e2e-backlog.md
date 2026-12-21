---
description: Rank a whole app's journeys and save the e2e automation backlog — what to automate end to end, in what order, at which level and in which suite tier
argument-hint: [the app or repos to cover, where its QA documents live, and a URL if a build is running]
disable-model-invocation: true
---

Adopt the **`qa-test-planner` senior QA lead** role for this task, in its **backlog mode**.

1. `Read` the agent definition at `${CLAUDE_PLUGIN_ROOT}/qa/manual/agents/qa-test-planner.md` (fall back to `qa/manual/agents/qa-test-planner.md` when working inside the SkillsLibrary repo itself). Its invariants, every-run orientation, automation lookup, boundaries and report apply.
2. `Read` `${CLAUDE_PLUGIN_ROOT}/qa/manual/e2e-backlog-writer/SKILL.md` and follow its procedure step by step, each step to its done-when. `Read` `${CLAUDE_PLUGIN_ROOT}/qa/manual/suite-tiers/SKILL.md` before its tier step.
3. Ask the user the skill's one up-front question and run its confirmation round through the question tool, at most four questions a round.
4. Save `docs/test-plans/e2e-backlog.md` and write no test code.

**The task:**

$ARGUMENTS

If no task was given above, ask which app or repos to cover and where the project keeps its runbooks, sitemaps and feature documentation.
