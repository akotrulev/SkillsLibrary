---
name: plan-feature
description: Use when one feature needs deciding and planning, from a system plan's prompt or on its own. Triggers "I want to add X", "plan this feature". Not for a whole system (plan-system).
---

# Plan a feature: interview, spec, plan

You describe one feature, Plan Queue runs a feature prompt from a system plan (or you paste one), or you hand over a document with open questions. This skill closes every decision the feature needs: it asks you the few that are genuinely yours and open, takes the ones common practice settles as defaults you review in the spec, records the project's language and hard-to-reverse decisions as they settle, writes the approved spec with its acceptance criteria and the design sections the feature needs, then writes the implementation plan Plan Queue runs: a plan ready to implement, with no open question in it. From a system plan, it writes the result back into that plan.

**Which front door.** This skill takes one feature: a system plan's prompt, a feature described in words, or a document with open questions. A whole system, or an ask that turns out to be several capabilities, goes to `/product:plan-system` (`solution-planner`) before the first question; each feature it lists comes back here as a prompt.

**No implementation before an approved design.** Write no code, scaffold nothing and start no implementation skill until the user has approved a design, however small the change (a few sentences will do). An agent that runs its own design approval (the `qa-*` orchestrators) already satisfies this.

## The three modes

Pick the mode from the input before the first question.

| Mode | Input | Runs | Output |
|---|---|---|---|
| **SYSTEM** | `F<n> of <system plan path>`, from the `Skill:` line of a feature prompt or typed after the command | steps 1–10 | the spec, the implementation plan, then the system plan's close-out |
| **NEW** | One feature described in words | steps 1–10, no write-back | the spec and the implementation plan |
| **SHAPED** | A spec, a design or a plan with open questions | steps 1–6 | each answer written back into the document it came from: a plan's `## Answered questions (YYYY-MM-DD)` as `**O<n> — <question>: <answer>.**` (plan-format §2), a spec's `## Decisions from the interview` |

**SYSTEM mode reads the system plan, not the whole repo's history.** In step 1 read its §2 (vision and scope, `### The product, in plain words` first), §3 (the skeleton), §5 (features side by side), `## Decisions`, `## Open questions` and your feature's task block, plus the `As built` notes of the features it depends on and the specs they name. Every `## Open questions` row naming your feature under `Blocks` goes on the decision tree as open and is asked in the interview, whatever the ask test says: the system plan already put it to the user. A feature it depends on that has no `As built` note and is not in your §5 row's `Refined beside` is not specced yet: say so, name the feature to paste first, and ask whether to go on regardless. **§3 and the decisions are settled.** Build on them; never re-ask them. A question whose answer would change one is a direction question, worded by what it changes for a person, with "this changes the system plan's D<n>" in its read-back line; the close-out records an approved change, never an edit to §3 now. A feature task block carrying `**On hold (…)**` resumes from its spec draft ([`references/on-hold.md`](references/on-hold.md)).

## Procedure

1. **Orient.** Read the files, the docs and the recent commits that the feature touches; in SYSTEM mode first read the system plan as above. When they exist, read `docs/business-model/glossary.md` and the titles in `docs/adr/`. Read `product/skills/domain-modeling/SKILL.md`: step 5 applies it in every round. Then draw the **decision tree**: every decision the feature needs, branching into those that depend on it, each marked **direction**, **default** or **engineering** by the ask test (`## Who decides what`). A decision is **open** until it is answered or taken, and **blocked** while a decision above it is open; a decision the system plan settled is neither, it is given. Done when every decision you can see is on the tree, marked open, blocked or given, and direction, default or engineering.

2. **Ask the frontier, one round at a time.** The **frontier** is every open direction decision that is not blocked; a default or an engineering call is never on it. Ask it as one round, each question in plain words with a recommended answer, then stop and wait for the answers. An empty frontier skips to step 6.
   - **Frame first.** The first round opens with the framing, at most five plain sentences: what the feature gives which person (in SYSTEM mode, the journey in `### The product, in plain words` it serves, or the feature's brief when the system plan has none), what is in and out, how many direction questions follow, and that defaults and engineering calls are listed in the spec for review. In NEW mode the round's first question confirms the framing, and a correction redraws the tree. In SYSTEM mode the brief is a framing the user already approved: ask about it only where yours departs from it.
   - **The budget is six direction questions per feature**, across every round, the framing question included. Past it, rank the frontier by what a wrong answer costs to undo, ask the top and take the rest as defaults marked over budget. A question the user reopens, and a system plan's open question, do not count.
   - **With a multiple-choice question tool** (AskUserQuestion): at most 4 questions per round, 2–4 options each, the recommended option first with `(Recommended)` at the end of its label. A frontier larger than 4 is split across consecutive rounds, and the decisions that unblock the most go first.
   - **Without one:** a numbered text round, one entry per question, separated by `---`: `**Q1 — <topic>:** <the question>`, then a `➡️` line with the recommended answer.

   Word every question so that "yes" accepts the recommendation; one that depends on another in the round waits for the next. Done when the round is asked and every answer to it is in.

3. **Facts, defaults and engineering calls are yours.** Look up what the repo, the docs or a tool can tell you, and take each default and engineering call yourself (`## Who decides what`). Before a round goes out, run each question through the ask test once more: one whose recommended option you would bet on, as a senior product manager in this domain would, is a default. A slow lookup runs as a read-only subagent where allowed; only the questions downstream of it wait. A fact nobody can find becomes a question. Done when no question in the round has an answer you could have looked up, is a default or is an engineering call.

4. **Restate and redraw.** After each round, one line per answer: the answer, the branch it closes, and the branches it opens ("Single tenant → closes *isolation model*; opens *per-tenant config*"). An answer contradicting an earlier one is a new question. Redraw the tree; return to step 2 while the frontier is not empty. Done when every answer of the round has its line and the tree is redrawn.

5. **Domain language, inline.** In every round, apply `domain-modeling` (read in step 1): challenge, sharpen and probe terms as it says, write each settled term to the glossary the moment it settles, and offer an ADR only when its three tests hold. Done when every term settled in the interview has its glossary row and every offered ADR is written or declined.

6. **Close the interview.** Read the answers back as one list (question → answer → branches closed), then the defaults and the engineering calls as two more lists, one line each in plain words. Ask no confirming question: the user reviews all three in the spec at step 9, and a call they name there goes back to step 2. In SHAPED mode, write each answer and each default (marked `(default)`) back into the document it came from (the table in "The three modes"), name the defaults to the user, and stop there. Done when the frontier is empty and, in SHAPED mode, every answer and default is written back.

7. **Choose the approach.** Weigh 2–3 approaches with their trade-offs. When they differ in what a person sees, pays or risks, ask which one, leading with the one you recommend and why; the question counts against the budget. When they differ only inside, pick the one you would recommend and record it as an engineering call naming the ones you passed over. Done when one approach is chosen.

8. **Draft the design.** Scale each section: a few sentences when plain, up to 300 words when not. Ask nothing per section: the user approves the design once, as the spec, at step 9. A section you cannot write without an answer only the user has is a direction question for one more round (step 2). Cover the architecture, the components, the data flow, error handling and testing (the design rules in [`references/spec-format.md`](references/spec-format.md)). Then, for each design skill the feature needs, read its `SKILL.md` by path, apply it, and write what it produces as one more section of this spec, never as a file of its own:

   | Skill | Read when the feature | Spec section |
   |---|---|---|
   | `product/skills/data-model-plan/SKILL.md` | adds or changes stored data | `## Data model` |
   | `product/skills/experience-plan/SKILL.md` | adds or changes a screen or a journey | `## Experience`, with its `### Rendering plan` |
   | `product/skills/api-surface-plan/SKILL.md` | adds or changes an endpoint; after the data model | `## API surface` |
   | `product/skills/integration-plan/SKILL.md` | depends on a service outside the system | `## Integrations` |

   A section the feature does not need is left out, never written empty. Done when every section the feature needs is drafted.

9. **Write the spec and get it approved.** Write the spec (`## The spec`), commit it on the current branch, then self-review it: no placeholder, no section contradicting another, a scope one implementation plan can hold, every acceptance criterion checkable by a tester, every behaviour in the design covered by a criterion, and no requirement that reads two ways (pick one and say so). Fix what you find inline. Then ask the user to review it once, design and calls together: "Spec committed to `<path>`, with <n> defaults and <n> engineering calls listed; most worth a look: <two or three>. What should change before the plan is written?" Apply changes and self-review again until the user approves. Done when the user has approved the committed spec.

10. **Write the implementation plan, then close out.** Read `product/skills/writing-plans/SKILL.md` and follow it, with the approved spec as its input and its `## Acceptance criteria` as the basis of the plan's `TD` and `Q` tasks. Whatever it leaves open goes through the ask test: a default or an engineering call is taken and added to the spec's lists, and only a direction question is asked (Ready for implementation) before committing. In NEW mode, commit the plan and stop. In SYSTEM mode, run the system plan's own `## Close-out — every feature`: it commits the plan with the system plan's edits (`As built`, `**Status:**`, your row's `State` set to `specced (plan <NNN>)`), then deletes your feature's prompt in a follow-up commit. Done when the plan is committed with no open question and, in SYSTEM mode, every close-out step has run.

## Who decides what

Three kinds, and only the first costs the user's time; the other two are listed in the spec and reviewed at once. Read the worked set in [`references/who-decides.md`](references/who-decides.md) in step 1.

- **Direction**: a decision that passes the ask test. The user answers it in the rounds.
- **Default**: what a person sees, does or is told, or a policy, that fails it. You take the answer common practice in comparable products gives, into `## Defaults taken` with that practice.
- **Engineering**: how it works inside (a library, a data format, an algorithm, a retry or cache policy, a name in code). You take the answer you would recommend, into `## Engineering calls`.

**The ask test.** A decision is a direction question only when both hold: (1) **it is open**: competent product managers in this domain would split on it, or the project's goals pull two ways, and nothing in the system plan, the brief, the glossary or the code leans one way; and (2) **a wrong answer is costly to undo**: it decides who may do or see what, what is kept, lost or charged, what people outside the team are told or promised, or it changes the system plan's §2 or a decision. A question whose recommended option the user would accept nine times in ten is a default, however visible. When the test is close, take the default and name it in step 9's review.

- **The user can move the line.** "Ask me everything" turns every default into a direction question; "decide what you can" leaves only changes to the system plan and its open questions to ask. Either wins over the test and the budget.
- **A direction question is in plain words.** The question and each option say what a person sees, does, risks or pays; identifiers, libraries, protocols and decision ids go in the read-back line. A decision you cannot word that way is an engineering call.
- **An engineering call that is hard to reverse and moves cost or risk onto the user** is asked as a direction question, worded by its consequence ("every user signs in again after each release"), never by its mechanism.

## Ready for implementation

- **Steps 7–10 can reopen the interview.** A direction question that surfaces later goes to the user as one more round (step 2) before the work it blocks. A default or an engineering call is added to the spec's lists, and one taken after the spec's approval is named in the session's last message: nothing is assumed that the spec does not list.
- **The plan is committed with no open question.** Where `writing-plans` would write an `## Open questions` row, take it as a default or an engineering call when the ask test fails; otherwise ask it and record the answer under `## Answered questions (YYYY-MM-DD)`. The committed plan's `## Open questions` says `None.`
- **Under Plan Queue the interview is still the task.** A queued session's note to make the reasonable call rather than ask holds for defaults and engineering calls; a direction question is still asked with AskUserQuestion and waited for.
- **A question the user cannot answer now** (it waits on someone else, or on a fact nobody has yet) puts the feature on hold, below: no plan is written with a question open.

## On hold

The user can stop at any round ("put this on hold", "park it"): follow [`references/on-hold.md`](references/on-hold.md), which writes the spec draft and, in SYSTEM mode, records the hold in the system plan. Running the prompt again, or naming the draft, resumes from it.

## The spec

Step 9 writes it, and a draft on hold, in the shape of [`references/spec-format.md`](references/spec-format.md): its path, sections and a filled example.

**Branch boundary:** commit the spec and the plan on the current branch, even on `main`; neither is implementation. Writing them creates no branch and no worktree. Plan Queue runs the plan later, in its own worktree.

## Showing something visual

The interview is text. When the user asks to *see* a screen ("mock that up"), they type `/design:prototype` when the `design` plugin is enabled; without it, use the Artifact tool. A question *about* a UI topic is answered in text.

## When to use

- Plan Queue runs a feature prompt from a system plan, or you type its `Skill:` line: `/product:plan-feature F3 of docs/plans/021-gym-system-system.md — …`.
- You describe one feature and want it decided, specced and planned before code: "I want to add X", "plan this feature".
- A spec, design or plan has open questions and you want every one closed: "grill me on this", "what am I missing?".

## When NOT to use

- The ask is a whole system or spans several capabilities: `/product:plan-system`.
- The question has a factual answer in the repo, the docs or a tool: look it up.
