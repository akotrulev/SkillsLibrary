---
name: e2e-backlog-writer
description: Use when an app or repo needs end-to-end tests and nothing says which to write first; ranked journey backlog. Triggers "cover this app with e2e tests". Not for one feature's plan (test-plan-writer).
disable-model-invocation: true
---

# QA — E2E Backlog Writer

Produces **the product's e2e automation backlog**: one ordered queue of what to automate end to end, highest value first, saved as `docs/test-plans/e2e-backlog.md`. It is what a repo needs before any test code when the request is "cover this app": which journeys exist, which matter most, what already covers them, at which level each is proven, which tier each lands in, and the order to build them.

It is written by `qa-test-planner` (`/qa-<stack>:e2e-backlog`), or by `qa-ui-<stack>` or `qa-api-<stack>` when asked to cover an app that has no backlog yet. One feature's test plan is `test-plan-writer`'s; a release's risk register is `test-strategy`'s.

## Inputs needed

Ask only the first; look the rest up. A missing input lowers a row's confidence, it never stalls the run.

1. **What must never break**: one question to the user, "which three things would hurt most if they broke tomorrow?" Their answer outranks every inferred score.
2. **The repos**: the application, every repo holding tests, and wherever the project keeps its QA documents (often the test repo, not the application's).
3. **A running build** (URL and a test account), when there is one: it adds observed evidence.
4. **Usage and incident evidence**, when the repo or the user has it: analytics events, telemetry counts, the top support issues.

## Procedure

### 1. Inventory the journeys

A journey is one actor reaching one goal, from where they really start to where the business outcome is visible (`test-design-techniques` §1).

**Find what the project already wrote down, first.** In every repo of input 2, list the documents before reading any code: `git ls-files | grep -i -E 'runbook|sitemap|app-map|features/|business-model|test-cases|test-plans|known-bugs|specs/|exploration'`, then the `docs/` tree and each `CLAUDE.md` or `AGENTS.md`, which often names where they live. A project that keeps them has already done most of this step, and the code is then read only for what they leave out.

Read the sources in this order; each row keeps the source that named it.

| Source | Read | Tag |
|---|---|---|
| Runbooks and manual cases | `docs/runbooks/`, `docs/test-cases/`: each case is a flow a tester already walks, with its steps and expected result; the run records beside a runbook say which cases passed on which build | documented |
| Feature documentation | `docs/features/`, `docs/specs/`, `docs/business-model/` (or the project's own folders for them), test plans, the README, user guides: the goals, rules and figures | documented |
| Sitemaps | A sitemap or app map (`sitemap.md`, `sitemap.json`): the screens, the routes between them, each screen's landmark and ids | documented |
| The UI | The route table, the navigation menus, the page or screen folders; skipped where a current sitemap covers them | `#observed` |
| The API | The OpenAPI document or the controllers: every write (`POST`, `PUT`, `PATCH`, `DELETE`); every webhook, job and consumer, since a journey often finishes there | `#observed` |
| Tests that exist | Automated suites, manual cases, `.feature` files: journeys someone already cared about | `#observed` |
| The running app | An exploration report in `docs/exploration/`, or a time-boxed `app-exploration` session on the URL | `#observed` |
| History | `git log --since=90.days --name-only`, commits whose subject starts `fix`, a known-bugs register, failed cases in the run records, release notes, the bug tracker | evidence for step 2 |

Give each journey `J-<n>`, its actor, its goal as `start → business outcome`, its surfaces (routes, endpoints, jobs, each with a path) and the documents that describe it (the runbook, its case ids, the feature page). A document dated before the last change to the code it describes is still the source, and the difference is an open question. A goal nobody documented and no screen shows is `#assumption`.

**Done when** every runbook, every entry of the navigation or sitemap and every state-changing endpoint belongs to a journey row, or to the *Not journeys* list with its reason (settings, static pages, internal tooling); and the header's *Documents* line lists what the search found, or says "none found" with the pattern searched.

### 2. Look up the harness, the coverage and the testability

Before any score, read what exists, as `qa-test-planner`'s automation lookup does.

- **Harness**: the test projects, runner and library versions, page objects, clients, builders and the sign-in seam.
- **Coverage**: search the suites for each journey's routes, endpoints and nouns and read the hits. Note every test that walks a flow of the journey, with its `file:line` and what it asserts.
- **Testability**: for each journey no test covers, look up what a test of it needs:

| Need | Look for | Missing goes to |
|---|---|---|
| A stable locator for each control of the flow | The sitemap's ids for the flow's screens, an existing `missing-testids.md`, else the test-id attribute in the app source | the front-end agent, as `missing-testids.md` rows |
| Its preconditions seeded without the UI | A create endpoint, a seeder or a fixture for each precondition | the backend agent |
| Signing in without typing credentials per test | A token endpoint, or a login the suite can run once and reuse | the backend agent |
| Each third party in the flow | A sandbox, or a stub the suite controls | the user |
| Each job or clock the flow waits on | A way to run the job or set the time on demand | the backend agent |

**Done when** the header's *Harness* line is filled or says "none found" with the globs searched, and every journey has its covering tests listed (or "none") and each need found, with a path, or listed in *Blockers* with its owner.

### 3. Score each journey

Three value factors and one cost factor, each 1 to 3, each with the evidence that set it.

| Factor | 3 | 2 | 1 | Evidence |
|---|---|---|---|---|
| **Impact**: what a break costs | Money moves, an entitlement is granted or removed, irreversible data is written, a legal duty is met, or everyone must pass through it (sign-up, sign-in). Anything the user named in input 1 | A core feature stops working and nothing is lost | A convenience, a rarely used admin task, a cosmetic view | The user's answer, the rule in the docs, the write endpoints the journey calls |
| **Reach**: who meets it | Every user, in most sessions | One role, as a regular task | One role, occasionally | Analytics or telemetry counts; without them the journey's place in the navigation, and say so |
| **Exposure**: how likely it breaks | Changed in the last 90 days and either crosses a service or third-party boundary or has defect history | One of the three | None of them | `git log` on the journey's files, `fix` commits, the tracker |
| **Cost**: what automating it takes | Its page objects or clients, a way to seed its data and its test ids all exist | New page objects or clients; every hook exists | A need of step 2 is missing | Step 2 |

**Score = impact × reach × exposure ÷ cost.** Ties go to the higher impact, then the lower cost.

**Done when** every journey has its four values, each citing its evidence or tagged `#assumption`.

### 4. Break journeys into rows

A row is one thing worth its own test, id `E2E-<nnn>`, never renumbered. In score order, write:

- **the main flow** of every journey;
- for a journey with impact 3, also **each exception the business must survive** (a declined payment then a retry, a seat taken between viewing and booking) and **each alternate flow that ends in a different business outcome**;
- **one row per rule set or calculation** the journey depends on ("the fee tiers of checkout"), which step 5 sends below the UI;
- **one route-walk row per API** (who may call each route), P1, the first `critical` row.

A journey with impact 1 or 2 gets its main flow now; its other flows are one line each under *Later*.

Each row takes its priority from `test-case-writer` (Procedure, step 9): the main flow of every journey and every money, entitlement or irreversible rule is P1.

Stamp each row from step 2's reading: `existing <file:line>`, `partial` (and what the test does not assert) or `none`. A row with a missing need is `blocked: <the need>` and **keeps its rank**: the queue skips it, and the *Blockers* table hands it to its owner on day one.

**Done when** every journey has a main-flow row, every impact-3 journey has its exception, alternate and rule rows or a line saying it has none, and every row carries a stamp from a file read this run.

### 5. Pick each row's level and executor

The lowest level that can prove the row.

| The row proves | Level | Executor | Built from |
|---|---|---|---|
| A flow a person walks through screens: the wiring of UI, API and data | `ui` | `qa-ui-<stack>` (`qa-mobile-<stack>`, `qa-desktop-<stack>` for those clients) | Its journey card |
| A flow with no screen of its own, or whose outcome forms between services (an API product, a webhook, a job) | `api`, several calls | `qa-api-<stack>` | Its journey card |
| A rule set or a calculation | `api`, one endpoint, parameterized | `qa-api-<stack>` | A test-case suite from `qa-test-case-designer`: status `needs-cases` |
| Who may call each route | `api`, the route walk | `qa-api-<stack>` | The OpenAPI document and the roles |
| Field validation, an unknown id, logic reachable in-process | none | the developer's unit tests | listed under *Pushed down* |

**Done when** every row names one level and one executor that resolves to an agent of the installed plugin.

### 6. Assign tiers

Per `qa/manual/suite-tiers`: the main-flow rows of impact-3 journeys enter `smoke` in score order until its budget is full; every other P1 row is `critical`; the rest are `regression`. An `existing` test gets its tier here too.

**Done when** every row has one tier and the smoke count is inside the budget.

### 7. Order the queue

The queue holds every row that is not `existing`, in build order:

1. **The walking skeleton**: the highest-scored unblocked smoke row, alone. Its test forces the whole harness into existence (project, configuration, signed-in state, seeding, page objects, teardown, failure evidence, the tier tag), so it is built and green before anything leans on it.
2. **The rest of smoke**, by score.
3. **Critical**, by score.
4. **Regression**, by score.

**Done when** every non-`existing` row has a queue position and no row sits above a higher-scored row of its own tier.

### 8. Write the journey cards

A card is the specification an automation agent builds a journey row from. Write one for each of the queue's first ten journey rows (every smoke row, then the critical rows that follow); later rows get theirs when their turn comes, from the same sources. The form is under *Output format*.

- **The business effect is what is now true**, where the business reads it (a status on another screen, a record through the API, a count), never only a message.
- **A runbook or manual case is the card's first source.** Where one covers the flow, the card takes its setup, steps and expected result and cites the case id; a case that passed in a run record is a documented oracle, on the build that record names.
- **Every value on a card has a source.** From a document, cite it. From the running app or the code, it is `#observed` and goes to step 9.
- **A figure the system computes** (a fee, a balance, a total) is written only from a documented worked example or the user's confirmation.

**Done when** each of those rows has a card whose every field is filled or names what is missing.

### 9. Confirm once

In one round, put to the user: the first ten rows of the queue with their tiers, and every `#observed` or `#assumption` business effect on a card, as a statement they confirm or correct ("after booking, the session shows one seat fewer and the booking is listed as Confirmed").

- Confirmed: the card's oracle becomes `confirmed <who> <date>`.
- Corrected: the card is rewritten, and the difference from what the app does is a defect for `bug-report-writer`.
- Unanswered: the row's status is `needs-oracle` and it is not built. Where the effect is confirmed and one figure is not, the row is built without that figure, which stays an open question.

With nobody to ask (a queued task, a subagent), save the backlog with those rows as `needs-oracle` and list the questions in the report.

**Done when** every card's oracle is documented, confirmed or `needs-oracle`.

### 10. Save and report

Save `docs/test-plans/e2e-backlog.md`. Report the queue's first ten rows, the blockers by owner, the open questions, and the command that builds the walking skeleton (`/qa-<stack>:ui` or `/qa-<stack>:api` with the row id).

## Output format

```markdown
# E2E automation backlog — <product>

**Updated:** <date> · **Repos:** <paths> · **Build observed:** <version or "not running">
**Harness:** <test projects, runner and library versions, each `detected <path>`; or "none found (<globs>)">
**Documents:** <runbooks, sitemaps, feature pages, test cases, bug registers, each with its path; or "none found (<pattern>)">
**Must never break (the user, <date>):** <their three answers>

## 1. Journeys
| J | Actor | Goal: start → business outcome | Surfaces | Documents | Impact | Reach | Exposure | Cost | Score | Source |

## 2. Queue
| # | ID | Row | Journey · flow | P | Tier | Level | Executor | Status |
<Status is one of `queued` · `blocked: <need>` · `needs-oracle` · `needs-cases` · `built <file:line>`. A `partial` row is `queued`, with the test's `file:line` and what it does not assert.>

## 3. Already covered
| ID | Row | Journey · flow | P | Tier | Test (`file:line`) |

## 4. Journey cards
### E2E-<nnn> — <the behaviour and its outcome, in the business's words>
J-<n> · <main | exception | alternate> flow · P<n> · <tier> · <level> · <executor>
- **Actor and start:** <who, in which state, on which screen or call>
- **Setup, through the API:** <the records and their values>
- **Steps:** <numbered, at intent altitude; a checkpoint where the next step depends on it>
- **Business effect:** <what is now true, and where it is read>
- **Must not happen:** <the duplicate, the charge, the change to another record>
- **Oracle:** <documented `<path>` and case id | confirmed <who> <date> | `#observed <evidence>`>
- **Cleanup:** <what the test removes>
- **Needs:** <every need of step 2, found `<path>` or missing>

## 5. Blockers
| Row | Missing | Owner | Unblocks |

## 6. Pushed down · Later · Not journeys
## 7. Open questions
```

Sections 1 to 3 and 5 to 7 fit three pages; a card takes about ten lines.

## Building from the backlog

An automation agent handed a saved backlog reads [`references/building-from-the-backlog.md`](references/building-from-the-backlog.md) and nothing else of this skill: which rows it takes, what it builds each from, and how it records the result.

## Rules

- **Rank journeys, never screens or endpoints.** A list of pages to "cover" has no business outcome to assert and no way to say which matters.
- **Every score and every stamp has evidence read this run**, or its `#assumption` tag. An `existing` claim without a `file:line` is a defect.
- **The user's "must never break" answer outranks the formula.** A journey they named is impact 3.
- **One UI test per flow.** Variation by data is a parameterized API test; a second UI test needs a different business outcome.
- **Blocked is not skipped.** A blocked row stays in the queue at its rank with its owner named.
- **The backlog orders work; it does not replace design.** Rule and calculation rows are built from a test-case suite, and a feature delivered through a plan keeps its own test plan.

## Example

A worked backlog for a class-booking product (five journeys, twelve rows, two blockers, three cards) is in [`references/example-backlog.md`](references/example-backlog.md).
