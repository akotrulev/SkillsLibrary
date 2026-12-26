---
name: plan-session-budget
description: Use when sizing plan tasks to one session each or writing each task's paste-ready prompt. Triggers "is this one session", "what do I paste next". Not for ordering tasks (writing-plans).
disable-model-invocation: true
user-invocable: false
---

# Session Budget — one task, one session, one prompt

Two jobs, both about the boundary between a plan and the sessions that run it.

- **Sizing.** A task is executed in one session, so its context cost is a property of the task. This skill estimates that cost before the task is ever run, so tasks are authored at the size the work actually is instead of being discovered too large halfway through a session.
- **Handoff.** Every task is written as a **prompt** — the agent, the skills, the exact spec sections to read, the deliverable, the files, the bullets, the traps and the gate — into the plan's own `## Prompts — one per task` section. The operator pastes it; nobody re-derives it. The plan document is self-contained and queueable on purpose: there is no `NEXT-PROMPTS.md`. When a task lands, the agent that ran it **deletes its own block** and rewrites the ones below it wherever what it landed differs from what they assume.

**The estimate is a target, never a gate.** It says what to aim for. It does not decide what a task is — coherence does, and coherence wins every time the two disagree. Never split a task that is one thing to get under a number, and never merge unrelated work to fill one up.

**Prerequisites:** a task list from `writing-plans` with `Files` filled in. Sizing a task whose files are vague produces a number with nothing behind it.

## Output

Two things, both **inside the plan document**: the feature's implementation plan, `docs/plans/<NNN>-<feature>.md`, that `writing-plans` produced:

1. A **`**Budget:**`** line on every task block, with its drivers itemized, and a matching `Budget` cell in the task table.
2. The **`## Prompts — one per task`** section — one paste-ready block per task that has not landed. See `references/prompts-section-template.md`.

The plan document format both of these live in is specified in `product/skills/writing-plans/references/plan-format.md`; read it before writing either.

---

## Procedure

### Step 1 — Estimate the task

Add up the lines that apply, then apply the churn multiplier. Everything is in tokens; report to the nearest 5k.

**The floor — every session pays it, once:**

| Line | Estimate |
|---|---|
| System prompt + tool schemas | 12k |
| `CLAUDE.md` and project instructions | 6k |
| The executing agent's own definition | 7k |
| **Floor** | **25k** |

**Loaded once per session:**

| Line | Estimate |
|---|---|
| Each distinct skill the task loads (`SKILL.md` + the references it opens) | 8k |
| The task block itself | 1k |
| Each spec section the task cites (one `## API surface` endpoint block, one `## Data model` entity block, one `## Experience` screen) | 2k |
| Orientation — repo survey + orientation cache, **brownfield only** | 8k |

**Per file the task touches** — this is where the real weight is:

| Line | Estimate |
|---|---|
| An existing file the task must read | `bytes ÷ 3.5`, rounded up — or **3k** when it cannot be measured |
| A source file the task creates | 2k |
| A UI component or screen the task creates | 3k |
| A test file the task creates | 2k |
| A file modified in place (the read plus the edit) | 1.5k |
| A one-line registration, config key, or migration entry | 0.5k |

**Per task, once:**

| Line | Estimate |
|---|---|
| The output the task reads back — its own commit and diff plus its gate's output, on any code task | **10k**, plus ~8k when it starts the app for a journey |
| The **gate task only**: the whole set, its output, the coverage floor, and the fix loop it triggers across the plan | 12k, plus 2k per earlier task |
| Conversation, tool churn, re-reads after edits | **× 1.2** on the sum of everything above |

So: `Budget = (floor + skills + spec sections + orientation + files + read-back) × 1.2`, with read-back 10k + the task's own gate output on any code task.

**Worked example** — a `be-dotnet` task creating an Orders resource: floor 25k + 3 skills 24k + task block 1k + 3 spec sections 6k + 5 files created (4 source at 2k, 1 test at 2k) 10k + 1 file modified 1.5k + read-back 10k = 77.5k, × 1.2 = **~95k**. Comfortably one session, with room to absorb the next coherent piece.

### Step 2 — Compare against the target and act

| Estimate | What it means | What to do |
|---|---|---|
| **under ~80k** | The session is underfilled | Look at the next task in the same feature, same stack, same agent. If merging them still yields **one** deliverable, merge. The goal is the **fewest sessions**, not the smallest tasks — an agent switch costs a whole context reload. If it does not merge cleanly, leave it alone — a small task is not a defect |
| **~80k – ~150k** | The size to aim for | Nothing. This is the target |
| **over ~150k** | The session will be long, and may need a compaction | Annotate, do not force. Record the estimate on the task and name the natural split point if one exists (`splits cleanly after the endpoints land`). Split **only along a seam inside the same stack**, and only if that point yields two tasks that each state one deliverable |

**The three rules that outrank the number:**

- **One deliverable.** Two deliverables is two tasks at any estimate; no statable deliverable is a fragment at any estimate.
- **One stack, one agent.** A merge that spans `fe` and `be` is not a merge, whatever it costs.
- **The work is whole at the boundary.** A split that leaves a service with no caller, or an endpoint nobody registered, was a bad seam — the pieces are one task, and the estimate does not get a vote. So is a split that leaves the *build* red: a task leaves what it touched green, so a seam that cannot build is no seam.

A task that overshoots the target with all three rules satisfied is a **large task**, correctly authored. Say so on it rather than filing it as a defect.

### Step 3 — Record the budget

On the task block, under `Depends on`:

```markdown
**Budget:** ~95k — CLAUDE.md 25k, the spec's `## API surface` and two `## Data model` entity blocks 6k,
3 skills 24k, `src/Billing/*` as the module pattern ~12k, 5 files created and 1 modified 11.5k,
commit, diff and gate read-back 10k, churn ×1.2
```

**Itemize the drivers, don't summarize them.** A bare `~95k` is unfalsifiable; the list is what makes
it checkable and re-derivable, and it lets a reader tell a 95k of many small files from a 95k of one
huge one. In the task table it is one `Budget` cell, carrying the figure only.

Re-derive it whenever the task's `Files`, `Skills`, or cited sections change. A stale budget is worse
than none — it is a number someone will trust.

### Step 4 — Write `## Prompts — one per task`

**One block per task that has not landed, inside the plan document**, in task order. The plan is
queued and handed over whole, so the prompts live in it — see
`product/skills/writing-plans/references/plan-format.md` §6 for the section's shape, and
`references/prompts-section-template.md` for the filled template.

The section opens with a preamble — run them one session each, in the order the `Depends on:` lines allow, each block complete on its
own; where the gates run; and anything **no** prompt may do — then the task table, then the line saying
which blocks have been deleted, then the blocks themselves.

Each block is a **prompt, not a summary**. It is pasted verbatim into a fresh session, so it carries
everything that session needs and names nothing it does not:

- **`Depends on: <ids>` as its first line** — ids only, or `none`: the task's prerequisites and every
  earlier task it shares files or a build tree with. The table gains a `Runs beside` column and the
  preamble names what runs together (plan format §6).
- The agent to adopt and the skills to load.
- **The exact spec sections to read** — the `## API surface` endpoint block, not the spec. This is the
  single biggest lever on the budget holding: a session told to read the whole spec reads the whole spec.
- The deliverable, the files, the work bullets, and what is out of scope — copied from the task block,
  never paraphrased.
- **The traps**: the two to four things specific to that task. The convention that is easy to miss, the
  file that looks like the pattern but is not, the migration that must run before the test, the
  down-level API that does not exist here. This is the part the prompt adds, and it is what earns it.
- **The gate line**, in the form of `plan-format.md` §5: `Gate: own tests — <commands>` on every block that writes code or tests, `Gate: none — <why>` only on a block with nothing runnable, and on the gate block the project's own commands for the whole set, in run order, with the fix loop and its narrowest-rerun and rerun-failed commands filled in. A `Q` block builds its test project and lists its tests, running none; any other code block runs the tests it wrote and the acceptance tests bound to it, and expects **green**. No block asks for a check by hand.
- **A `TD` block** names one of two agents. The test-plan block (`qa-test-planner`) reads the spec's
  `## Acceptance criteria` whole (or, on a backlog, the stories it covers), the surfaces by section,
  and the repo for the harness; the test-case block
  (`qa-test-case-designer`) reads the same criteria whole and the test plan's §2, §8 and §10 by the path in the
  test-plan task's `As built`. Both say `Gate: none` with the reason, and the test-plan block ends by
  writing each `Q` block's `TP-` rows into it. Budget them on the criteria read and the documents written:
  a plan is ~6k written, a suite with its basis ~12k.
- **A `Q` block** reads the endpoint blocks it tests by section (the spec's `## API surface` blocks, not
  the spec), `docs/specs/validation-catalog.md`, the ACs it proves (`SPEC<NNN>-AC3…AC5`), and the OpenAPI asset's
  path from the contract task's `As built`. Its traps are never asserting the stub, no test of a field
  rule (`plan-format.md` §4), binding to the contract and the test ids and never to code, and leaving
  the implementation's files alone: it runs
  beside the implementation task before its own. It writes a compile unit of its own and ends by
  writing its filter into its implementation task's block.
- **An implementation block in a plan with `Q` tasks** carries the read-only rule verbatim
  (`plan-format.md` §4), depends on its own `Q` task, if it has one, and on no later one, names the `Q` tests it turns
  green and the filter that runs them, and has `Gate: own tests` expecting green.
- **The close-out.** The reading list names the plan's `## Close-out — every task` last, and the
  block's final line is `Close out per the plan's "Close-out — every task" before you stop.` Only
  what is specific to this task goes above that line — which block below it binds to what it lands,
  and any block left `Blocked on` it that it must now write.

**A block you cannot write yet is not guessed.** Where it genuinely depends on what an earlier task
lands — the shape of a file it has not created, an id it will assign, a decision it will make — write
`**Blocked on <id>** — <id> writes this prompt when it lands, from <what it will then know>.` and put
writing it in **that** task's bullets and in its own prompt block, above the close-out line. A guessed block is the one
kind of stale that reads as current.

### Step 5 — Carry the close-out into the plan

Write `## Close-out — every task` directly above `## Prompts — one per task`, copied verbatim from `product/skills/writing-plans/references/plan-format.md` §7. It holds the whole duty of the executing agent; a copy edited per plan is a second contract.

Two things stay this skill's to get right, because the close-out section cannot know them:

- **The last block is the documentation task's** (`DOC1`): the documenter agent, reading the plan's `As
  built` notes as leads and the code as evidence, its gate the doc lint. Budget it on the areas re-traced
  (~15k each) and the documents updated (~8k per area set); over ~150k it is split by area.
- **Which block files the plan.** The documentation task's; where a blocked task sits below it, the filing falls to that block, and `DOC1`'s block says the plan stays in `docs/plans/` until it clears (plan format §8).
- **Which block writes which.** Every `Blocked on <id>` placeholder is matched by a line in that
  task's own block, above its close-out line.

---

## Rules

The standards the `**Budget:**` lines and the prompt blocks must meet are the product rule file `plans.md`. Read the project's copy in `.claude/rules/product/`, or the plugin's in `product/skills/rules/` when the project has not installed it (`/product:rules` does); a project's own plan rules in its `CLAUDE.md` win. Three sizing rules are this skill's own:

- **Estimate before authoring is finished, not after.** The number is an input to how the task is written. Producing a task list and then measuring it turns the estimate into trivia.
- **The floor is not negotiable and not divisible.** Two tasks in one session do not pay one floor — they are one task, or they are two sessions.
- **An unknown file size is 3k, and it is written as an assumption.** Do not silently guess a number that reads like a measurement.

| Anti-pattern | Why it fails |
|---|---|
| Splitting a coherent task to land under the target | Produces two tasks neither of which can be verified alone, and a half-written seam between them |
| Padding a task with unrelated work to reach the target | A bucket with one number on it; the second deliverable gets dropped when the session runs long |
| Leaving the prompts section for the end of the session | It is the one part of the plan whose whole value is being current. Maintain it as the task closes |

## Self-check

1. Every task carries a `**Budget:**` line with its drivers itemized, and the task table's `Budget` cell agrees with it.
2. Every estimate over ~150k either names its natural split point — inside its own stack — or states why the task is one thing anyway.
3. No task was split or merged in a way that breaks one deliverable, one stack, one agent, or whole work at the boundary.
4. `## Prompts — one per task` has one block per task that has not landed — no more (a landed task's block is deleted), no fewer (a task with no block is a session nobody knows they can start), and each `Blocked on <id>` placeholder is matched by a bullet on that task.
5. Every block names one task, an exact agent, exact skills, and **sections** rather than artifacts, and carries its traps.
6. The gate block runs the whole set with the project's own commands and the fix instruction. Every other code block says `Gate: own tests` with its filtered commands: the tests it wrote and its bound acceptance tests, expecting green, or for a `Q` block the build and the list; `Gate: none` carries its reason. Every implementation block in a plan with `Q` tasks repeats the read-only rule and depends on its own `Q` task, never a later one. No block holds a check by hand.
7. `## Close-out — every task` sits directly above `## Prompts — one per task`, verbatim from plan format §7; every block names it last in its reading list and ends with its close-out line; and the block that will delete the **last** one is the one the filing falls to.
8. Blocked tasks appear with their blocker and its owner.
9. A plan that delivers a feature's acceptance criteria has its `TD` blocks (the test plan, then the test cases) above the `Q` blocks, each `Gate: none` with its reason; the last block is `DOC1`, the documenter agent, with the doc lint as its gate, or the header says why there is none.

## Version policy

The cost model is calibrated for a ~200k-token working window with the target set at one comfortable session inside it. It is stack-agnostic — a file is a file. The one stack-sensitive line is the gate read-back: a project whose test suite prints thousands of lines pays more than these constants, and the orientation pass is where that is discovered. Adjust the constant for the project and say that you did; do not carry a number that the first session disproved.
