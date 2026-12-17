# The plan document format

**Contents:**

- 1. The header
- 2. The numbered sections
- 3. Task ids
- 4. The task block
- 5. Every task gates its own work and the work landed above it
- 6. ## Prompts — one per task
- 7. The close-out every task runs
- 8. A finished plan is moved to docs/plans/implemented/
- 9. Never in a plan

The shape every plan in this library is written in — the one the Plan Queue VS Code plugin queues, and
the one `writing-plans` produces (with `session-budget` sizing its tasks) when `/product:plan-feature`
plans an approved spec, the one `documenter` writes when documenting a system takes more than one
session, and the one `qa-manual-tester` writes to put a run of a runbook on the queue (a **run plan**,
`qa/manual/runbook-writer/references/run-plan.md`).

**One file, self-contained.** The plugin queues whole plan documents, so everything a cold reader or a
fresh session needs is *in the file*: the context, the decisions, the tasks, and the paste-ready prompt
per task. There is no companion file — no `NEXT-PROMPTS.md`, no `HANDOFF.md`. Two files answering
"what do I run next" is one file and one thing that drifts.

**Path:** `docs/plans/NNN-<slug>.md` while the plan is live, `docs/plans/implemented/NNN-<slug>.md`
once every task in it has landed (§8) — under the **target project's** root, never the skills-library
checkout and never a global config directory. A system plan (`docs/plans/<NNN>-<system>-system.md`,
written by `/product:plan-system`) is not this shape, though Plan Queue runs it too: its format is
`product/skills/solution-blueprint/references/system-plan-format.md`, each of its tasks is one
feature's `/product:plan-feature` interview, and each feature gets an implementation plan of this shape.

**`NNN` is zero-padded, and its high-water mark spans both folders** — `docs/plans/` *and*
`docs/plans/implemented/`, files and folders alike. List both before picking a number. A number is
never reused and never renumbered, so a moved plan's number stays spent: reusing it would give two
different plans the same id in every commit message, prompt block and `Depends on` that cites one.

---

## 1. The header

```markdown
# NNN — <Title> — plan (YYYY-MM-DD)

**Goal:** <what this builds, in one to three sentences.>

**Status:** <what is built, what is next, what is built-but-unverified, and anything only the user can run.>
```

- **The title carries the number, the name, the word `plan`, and the date it was written.** Cited
  elsewhere as `NNN`.
- **Lead with `**Question:**` instead of `**Goal:**`** where the plan exists to answer something rather
  than to build something ("which model at which effort should answer the shop's chat?").
- **`**Then (<stage>, §N):**`** — optional, where a second stage starts once this one lands.
- **`**Status:**` is maintained, not written once.** Every session that lands a task rewrites it in
  place. It is the first thing a cold reader needs and the last thing a session writes. Name what is
  built, what is next, and what is built but **unverified** — "B2 dry-run on shanks only; no real run
  has happened" is the sentence that stops someone trusting a green checkbox.
- **Where the plan spends something metered** — subscription usage, cloud credit, a rate-limited API —
  say so here, and say who starts it.

## 2. The numbered sections

`## 1.` … `## N.`, cited elsewhere as `§N`. **The narrative comes first and the tasks come last**,
because a task block is only readable against the context above it.

Four positions are fixed:

| Section | Holds |
|---|---|
| `## 1. What already exists, and what is missing` | A `\| Need \| Today \| Gap \|` table — one row per thing the plan must deliver, what the codebase does about it today (with `file:line` or the function name), and what is missing. On a greenfield plan `Today` is `—`, and the table is still written: it is the plan's grounding, and every task below traces to a row |
| `## N. Tasks` | The task blocks, last of the numbered sections |
| `## Close-out — every task` | The duties every task runs before it stops, copied verbatim from §7. Unnumbered, directly above the prompts |
| `## Prompts — one per task` | Last of all, unnumbered |

Between them go as many sections as the subject needs — the matrix, the data model, the script, what is
measured, how a run goes, what the report says. **This is the body of the plan, and it is where the
work is actually decided:** prose plus tables, exact paths, exact commands, real values. Two sections
earn their place near the end of every plan:

- **`## Decisions`** — `**D1 — <the decision, stated as a claim>.**` followed by why, and what it
  costs. Where the decision was a choice between options, it carries a `| Option | Verdict | Why |`
  table so the rejected ones stay rejected on the record. A decision made during execution is appended
  here with its date, not argued again in a task block.
  A `D<n>` that passes the three ADR tests (hard to reverse, surprising without context, a real
  trade-off) also gets an ADR in `docs/adr/`, written by the task that records the `D<n>` and citing
  the plan (`${CLAUDE_PLUGIN_ROOT}/product/skills/domain-modeling/references/adr-format.md`).
- **`## Answered questions (YYYY-MM-DD)`** — `**O1 — <question>: <answer>.**` one line each. Questions
  still open live in an `## Open questions` table (`| # | Question | Options | Blocks | Owner |`) and
  every one of them names what it blocks.

**No grouping layer sits over the tasks** — not phases, not slices, not stages, not milestones, neither
as structure nor as vocabulary. A task's *internal* actions are its **steps**; that is the only thing
the word "step" names here. The one thing that looks like an exception is not one: a section may
describe a **later stage of the initiative that is gated on something outside the plan's tasks** — a
run the user starts, a decision they make — and name the tasks that live in it. The task list is still
one flat ordered sequence, and that section's tasks carry their `Depends on` edge to the human step
like any other.

## 3. Task ids

**A letter prefix naming the family of work, then a number** — `B1`, `B2`, `B3` for the build;
`P1` for a tuning round that follows it. Numbering runs within a prefix; the **execution order is
document order**, and every prerequisite that is not the task immediately above is written on the task
as `Depends on:` and points backwards. A forward-pointing dependency is an ordering defect, not a note.

Ids are assigned once and never renumbered — they are cited by every prompt block, every `Depends on`,
and every `As built` note. A task that turns out to be unnecessary is marked and kept, with why; a task
that vanishes reads as a task that was forgotten. Where nothing better fits, `T` is a fine prefix.

## 4. The task block

````markdown
### B2 — tools/model-bench: the harness that plays and records a run

**Stack:** `be` · **Agent:** `be-node`
**Deliverable:** `pnpm bench:agent` plays §3 and records §4 into `journal.jsonl`/`results.json`.
**Depends on:** B1.
**Budget:** ~140k — CLAUDE.md 25k, this plan 12k, `tools/assistant` as the package pattern ~12k,
the chat route's request shape and stream ~10k, writes ~40k, test output ~15k.
**Gate: own tests** — `pnpm --filter model-bench build`, `pnpm --filter model-bench test`,
`pnpm bench:agent --dry-run`. Do not run the unfiltered suite.

- New workspace package `tools/model-bench`, same shape as `tools/assistant` — its own `args.ts`, an
  injectable `fetch`, and a `main.ts` that is the only file that touches the process.
- `checks.ts`: §4's checks as pure functions over `(transcript, snapshots, specs)`, each with a unit
  test built from hand-written fixtures, including one that fails each check on purpose.
- **Not in B2:** the report and the screenshots (B3 — together they would push this session over
  budget), and any real run: the task ends at a green `--dry-run`.
- **As built (2026-09-16):** `--port` was added (default 3200) — on the deployment box the deployed
  service holds 3200. §3's words live in `apps/api` as `BENCH_CUSTOMER_TURNS` so the flows and the
  harness send one list.
````

| Line | Rule |
|---|---|
| `**Stack:**` | **Exactly one** of `be` (backend, database, migrations) · `fe` (the web client) · `mobile` (the native or React Native client app) · `desktop` (the native desktop client app: macOS or Windows) · `ts` (shared TypeScript packages — CLI, MCP, generated clients) · `data` · `infra` · `qa` · `docs` · `human`. **A task that touches both the API tree and the web tree is two tasks** — at any size, for any reason. No estimate justifies a mixed task |
| `**Agent:**` | **Exactly one** exact catalog name — `be-dotnet`, `be-go`, `ai-typescript`, `ai-python`, `fe-react`, `data-architect`, `devops-engineer`, `tooling-engineer`, `qa-api-<stack>`, … and, on a project that still uses one, a frozen lane's agent such as `be-node` or `be-python`. An invented agent name is the most damaging defect in a plan, because it is what an executing session binds on. A task whose agent you cannot name is a task whose stack you have not decided. `human` tasks name the person or role in an `**Owner:**` line |
| `**Deliverable:**` | **One** observable thing that exists when the task is done, stated as a fact about the world rather than as an activity, and checkable by someone who did not do the work. It is what `Done` means. Two deliverables is two tasks; no statable deliverable is a fragment of one |
| `**Depends on:**` | The ids this task needs that are not immediately above it, each with what it provides — or `—`. Backwards only. **It also names every earlier task whose `Files` overlap this task's or that builds the same tree** — one .NET solution, one Gradle build or one pnpm package graph shares build output — with the overlap as the reason: once the prompts carry `Depends on:` lines (§6), position orders nothing, and a task that leaves an overlapping predecessor out runs beside it in the same working tree |
| `**Budget:**` | `~<n>k` plus the **itemized drivers** — what the session actually loads: `CLAUDE.md`, the plan sections it reads, the files it must read as patterns, the files it writes, and the output it reads back. A bare `~140k` is unfalsifiable |
| `**Gate:**` | One of three forms — see §5. `**Gate: own tests**` naming the commands it runs, on every task that writes code or tests; `**Gate: none**` only on a task with nothing runnable, saying so; the whole set, in run order, on the last task |
| The bullets | **The work, in the order it is done**, with exact paths, exact names, exact commands, and the real values the code will use. This is the task's body; it replaces a step list |
| `**Not in B2:**` | What belongs to another task or another agent, named. Mostly it keeps the executing agent out of a peer's lane. Where a stack-cut task cannot be demonstrated end to end on its own — a backend task whose screen arrives two tasks later — say so **here** rather than pretending the capability landed, and have the contract-first side return an explicit **not-implemented** response, never a fake success or an empty list |
| `**As built:**` | **Written by the task when it lands**, dated: what actually happened where it differed from the plan, the ids and names it assigned, and what is built but unverified. It is the plan's durable record, and it is what makes a re-read of the plan worth more than a re-read of the diff. Never edited backwards |

**A deliverable, concretely:**

| Not a deliverable | A deliverable |
|---|---|
| "Work on the orders API" | "`POST /orders` accepts a valid order and returns `201` with the created id" |
| "Refactoring done" | "`OrderService` no longer reads `HttpContext`; the request id arrives as a parameter" |
| "Tests added" | "`OrderServiceTests` covers all four validation branches" |
| "Migration work" | "`AddOrders` migration applied; `orders` and `order_lines` exist with their FKs" |

**Test-first plans add three rules to the task block:**

- **`Q` is the acceptance-test family:** ids `Q1…Qn`, stack `qa`, agent `qa-api-<stack>` / `qa-ui-<stack>` /
  `qa-mobile-<stack>`, skills including `qa-<stack>:test-first`.
- **Order:** everything both sides bind to — the schema, the contract, the shared types and **the
  stubs** — then **the acceptance tests written against them**, then the backend tasks, the
  shared-package tasks, and the frontend and mobile tasks.
- **A `Q` task's deliverable names its tests and their red reason** — "every endpoint in the spec's
  `## API surface` and every criterion of `docs/specs/014-orders-design.md` AC1–AC9 has an acceptance
  test in `services/orders/tests/Orders.AcceptanceTests/`, each citing its `AC<k>`, and each fails on
  `501 not-implemented`." **An
  implementation task's deliverable names the acceptance tests it turns green** — "the 14 Orders
  acceptance tests from Q1 pass, and B3's unit tests cover its branches."

**Acceptance tests are read-only to implementers.** A rule every implementation prompt repeats,
verbatim:

> The acceptance tests a `Q` task wrote are the spec, and they are **read-only** to every later task except the gate. Never edit, skip, delete or weaken one: not its assertion, its data or its timeout. A test you believe is wrong is a dated `D<n>` with both readings, and it stays red; the gate task resolves it with the user.

**Plans that deliver a feature add the test-design family, `TD`.** Where the plan builds a feature
spec's `## Acceptance criteria` (`AC1…ACn` in `docs/specs/NNN-<feature>-design.md`), testing is planned
and designed inside the plan, by the same queue that builds it. A plan built from a story backlog
(`US<n> AC<k>`) qualifies the same way, with the epic and the story in place of the feature and the
spec:

- **`TD` tasks are stack `qa` and come in two kinds, in this order.** First **the test plan**
  (agent `qa-test-planner`): one document per feature in `docs/test-plans/`, with the versions under
  test, what is to be tested (every acceptance criterion the plan builds), the harness looked up from
  the repo, a scenario (`TP-###`) for every criterion with the agent that will carry it out, and the
  Definition of Ready and the Definition of Done. Then **the test cases** (agent
  `qa-test-case-designer`): one suite per feature in `docs/test-cases/`, every journey the spec
  describes with a journey case and every criterion with a case, each citing its `<spec> AC<k>` and its
  `TP-` row.
- **Expected values are the cases' numbers.** A test task's prompt points at the cases it automates and
  says each computed figure is asserted as the literal of its case's worked example, one row per tier,
  branch and boundary, on staged inputs. It never asks for a calculator, rate table or formula that derives
  expected values, and never sets a coverage floor over one.
- **Fill the session.** A test-plan task and a test-case task each cover the plan's feature in one
  session; on a story backlog, one covers as many epics or stories as fit its budget.
- **Order:** after everything both sides bind to (the contract and the stubs, so the harness and the API
  surface are looked up, not proposed), and **before the `Q` tasks**. A `Q` task depends on the test-plan
  task and automates the scenarios that plan binds to its agent, each test carrying its `TP-` id beside
  its `AC<k>`. The test-case tasks depend on the test-plan task and block nothing.
- **Gate:** `**Gate: none** — a test plan and a test-case suite are documents; the agent's own review
  (scope closed, every criterion traced, every executor resolves) is the check.`
- **The last task checks each test plan's Definition of Done** line by line and records every unmet line
  in `Status:`. It never edits a plan's scenarios or a suite's cases to make a line true.
- **Left out only on an answer.** A plan with acceptance criteria and no `TD` tasks records, in its
  header, who opted out and why. A plan with none (an internal refactor, a tool) has no `TD` tasks.

**Red for the right reason.** A `Q` test is red **on the `not-implemented` stub** — in Arrange or in
Act, since a setup call that reaches a stub is also the right reason — or, for a journey, **on the
screen's placeholder**. A test that passes against a stub asserts nothing. A test that is red on a
`404`, a compile error or a wrong URL has a wiring defect, which the `Q` task fixes before it stops.

## 5. Every task gates its own work and the work landed above it

**Every task gates its own work and the work landed above it.** Before it commits, a task builds what it
touched and runs:

- its own tests: the tests it wrote itself in this plan, plus the acceptance tests bound to its own
  deliverable (the `Q` tests for its own endpoint or screen, usually one to three files);
- the tests that the landed tasks above it in the same plan wrote, except acceptance tests bound to a
  deliverable that no landed task has built yet (those first run in the task that builds the deliverable,
  or in the gate task);
- the branch-coverage floor (below), measured over the files that it and those tasks touched.

It runs on a small core budget, on ports of its own, and never under a machine-wide test lock, so two or
three tasks of a plan (or of plans side by side) gate at once. It leaves them green, fixing what stands
in the way whichever task caused it. Its `**Gate:**` line names those exact commands.

- **A non-frontend task** (`be`, `ts`, a `qa` API task): unit and integration tests, the bound API
  acceptance tests it must turn green, plus the static checks (typecheck, lint, format) over what it
  touched. No e2e.
- **A frontend or mobile task** (`fe`, `mobile`, a `qa` journey or UI task): spec files, usually a few, on
  one or two workers, on its own port, after the production build they need.
- **A task never runs** another plan's tests, the smoke suite or the unfiltered suite.

**Two tasks close a plan: the gate task, then the documentation task.**

**The gate task is the last task that builds and runs code** — "the last runnable task" everywhere in this
document. It is the plan's **one run under the project's test lock**: the project's smoke suite plus every test
the plan wrote. It **runs the whole set once more across the plan**, ending with the coverage floor when
the plan writes code, **fixes what it finds rather than handing it back** by the fix loop below, checks each test
plan's Definition of Done (§4), and records in `Status:` what is built but unverified. It holds no feature
work when the plan has any, and it writes no product documentation.

**The documentation task is the plan's last task**, after the gate task and depending on it:

- **Id `DOC1`, stack `docs`, agent the documenter**: `documenter` where the project keeps
  `docs/business-model/` (or keeps no documentation yet), `feature-documenter` where it documents
  feature by feature in `docs/features/`. Never the agent that wrote the code.
- **It updates the documentation from the code that landed, never from the plan.** It re-traces the areas
  or features the plan's tasks touched (their `As built` notes are leads, the code is the evidence),
  updates the existing documents in place and writes the ones a new area or feature needs. It reads the
  plan's feature spec (or the story backlog, where the plan was built from one) as the source of purpose,
  never as evidence of what was built; what the
  plan intended and did not build is not documented as built — it goes into the delivery note's
  *Not delivered* table.
- **Deliverable:** names the documents and the delivery note — "the Booking and Membership areas in
  `docs/business-model/` describe what this plan landed: every guide's tasks, rules and worked example
  match the code at HEAD; `docs/deliveries/<NNN>-<plan-slug>.md` states what people can do now, what
  works differently and which acceptance criteria were not delivered."
- **Screenshots come from a non-production environment, and never block it.** The task names that
  environment and where the person keeps its test logins (never their values). Without one the guides
  land with `**Screenshots:** pending`, the plan's `Status:` line says so under built-but-unverified,
  and a capture pass closes it later; the documentation task does not wait for it.
- **Gate:** `**Gate: own tests** — the documenter's doc lint over the documents it touched and over docs/deliveries.`
- **Over budget, it is split by area** — `DOC1`, `DOC2` — never handed to another agent; the last of them writes the delivery note.
- **It closes the plan.** Being last, it deletes the last prompt block, so the filing in §8 is its.
  A blocked task still sits below it (§8); when that task lands later, its `As built` note says which
  documents it left behind, and `Status:` carries them.
- **Left out only with a reason in the header**: `Documentation task: none — <why>`, for a plan that
  changes no behaviour a reader of the documentation would notice (a refactor, a tooling change), or a
  documentation plan, whose tasks are already the documenter's.

**A run plan has no gate task.** Its tasks carry out a runbook on an environment: they write no code
and no tests, and no suite or lint runs over what they leave. Its header says
`Gate task: none — <why>`, and every task carries `**Gate: none**` naming the check it makes in a
gate's place (a result row per test). It is the one kind of plan without a gate task: a plan with a
task that writes code or tests, or with a lint over its documents (a documentation plan), has one.

**The project's whole e2e suite runs in its nightly CI run**, not in any task. Each test red there goes on
the project's tracked list with an owner, and comes off it only when a nightly run is green for it; it is
never left to scroll by in a log.

**The last task's fix loop.** Run the whole set once. Reproduce each failure with the narrowest command
that shows it — one spec file, one test filter — fix it, and see it green there. Then rerun only what
failed, through the project's rerun-failed path where it has one, and run the whole set once more to
close. Never rerun the whole set to check one fix: each full run costs minutes, and the loop is where a
close-out spends its time. A failure that moves between runs — green, red, green — is a defect in
isolation (shared data, test order) or in the gate's scheduling (suites competing for one machine). Fix
it in the code, in shared setup the task owns, or in the gate script; never rerun until it happens to
pass. When the defect sits inside an acceptance test or fixture a `Q` task wrote, it is read-only (§4):
it is a test the task believes wrong, a dated `D<n>` with both readings, and it stays as it is.

**The `Gate:` line takes one of three forms:**

| Form | On | Runs |
|---|---|---|
| ``**Gate: own tests** — `<command>`, `<command>`. Do not run the unfiltered suite.`` | every task that writes code or tests, the default | exactly its commands: a scoped build, the tests it and the landed tasks above it wrote, filtered, the coverage floor over the files they touched, and the static checks over what it touched |
| `**Gate: none** — <why nothing here is runnable>.` | only a task with nothing runnable, such as a docs-only task | nothing, and it says so |
| `**Gate (this is the last runnable task …):**` | the last runnable task | the whole set in run order, ending with the coverage floor |

- **The planner writes the commands, filtered by file or class**, never the unfiltered suite:
  `dotnet build src/Orders`, `dotnet test tests/Orders.AcceptanceTests --filter "FullyQualifiedName~Orders"`,
  `./gradlew :orders:assemble test --tests '*OrdersApiTest'`, `go build ./internal/orders/...`,
  `go test -race ./internal/orders/...`, `npx vitest run src/orders`,
  `npx playwright test e2e/booking.spec.ts`. A few commands on one line are normal; the unfiltered whole
  suite never is.
- **A `Q` task's commands run the tests it writes and expect red for the recorded reason** (a `Q` task
  whose app cannot start in one command proves its tests load and list: Playwright's `--list`, or the
  runner's equivalent). **An implementation task's commands build what it touched and run the unit and
  integration tests it wrote, the acceptance tests bound to its deliverable (they must turn green), the
  tests of the landed tasks above it (the acceptance tests of a deliverable no landed task has built
  excepted), the coverage floor over the files they touched, and the static checks over its files; a
  frontend or mobile one runs spec files, no e2e beyond them.**
- **Acceptance tests bound to a deliverable that no landed task has built yet first run in the task that
  builds it, or in the gate task**, with the project's smoke suite, in its one locked run; so do any a
  task could not start on its own.
- **When a task's own tests need a running service**, the command starts it the project's own way
  (a Testcontainers fixture, the compose file, Playwright's `webServer`) on ports of its own, and the
  block says so.
- **A failure that stands in a task's way is its to fix**, whichever task caused it, and `As built` names
  that task. A red build at a task boundary is a finding about the task that left it.
- **A test the task believes wrong is the one thing that stays red** (§4): it is a dated `D<n>`, and the
  last runnable task resolves it with the user.

**Every task measures the floor over the files that it and the landed tasks above it touched, with the
stack's command from the table below. The gate ends with the coverage floor over the whole plan**
whenever the plan wrote code: unit tests cover **at least 80% of the branches in the code the plan
wrote** — every file it created, whole, and the methods it
changed in files that already existed. The scope is the plan's change, never the repo. The gate takes
the file list from git, starting at the commit that added this plan:

```bash
git diff --name-only "$(git log --diff-filter=A --format=%h -1 -- docs/plans/NNN-<slug>.md)" HEAD
```

It measures those files with each stack's tool and **writes the missing tests until the floor holds**
— never by lowering the number, excluding a file that has logic, or marking code as excluded. Files the
stack's selection matrix does not test (DTOs, configuration, DI registration, migrations, generated
code) stay out of the measured list. The `As built` note records the figure per stack and names every
file left out. Where the toolchain reports no branches, the floor is 80% of the changed lines (Swift, Rust without nightly) or statements (Go).

| Stack | Collect, then read branch coverage for the changed files |
|---|---|
| .NET — NUnit / xUnit / bUnit | `dotnet test --collect:"XPlat Code Coverage" --results-directory TestResults`, then `dotnet tool run reportgenerator -reports:"TestResults/*/coverage.cobertura.xml" -targetdir:TestResults/coverage -reporttypes:"TextSummary;Html" -filefilters:"+*<File>.cs;+*<Component>.razor"` → `Branch coverage` in `Summary.txt` |
| Java — JaCoCo | `./gradlew test jacocoTestReport` with the CSV report on → `BRANCH_COVERED ÷ (BRANCH_COVERED + BRANCH_MISSED)` over the changed classes' rows of `build/reports/jacoco/test/jacocoTestReport.csv` |
| Kotlin / Android — Kover | `./gradlew :app:koverLogDebug`, its log grouped by class in branch units → the changed classes' lines |
| TypeScript — Vitest | `npx vitest run --coverage --coverage.reporter=text --coverage.include=<file> …` (one `--coverage.include` per file) → `% Branch` |
| React Native — Jest | `npx jest --coverage --collectCoverageFrom='{<file>,<file>}'` → `% Branch` |
| Python — pytest-cov | `uv run pytest --cov=src --cov-branch --cov-report=`, then `uv run coverage json --include="<file>,<file>"` → `totals.covered_branches ÷ totals.num_branches` |
| Rust — cargo-llvm-cov | `cargo +nightly llvm-cov nextest --branch --lib --summary-only` (branch coverage is nightly-only; the shipped build stays on the pinned stable) → the **Branches** cover column on the changed files' rows, summed covered ÷ total. **Without nightly, measure lines on stable (`cargo llvm-cov nextest --lib --summary-only`) and the floor is 80% of the changed lines**, stated in `As built` |
| Go — `go test -cover` | `go test -race -covermode=atomic -coverprofile=cover.out ./...`, then `{ head -1 cover.out; grep -E '/internal/orders/(quantity\|order)\.go:' cover.out; } > changed.out`, then `go tool cover -func=changed.out \| tail -1` → `total: (statements)`. **Go reports statements, not branches, so the Go floor is 80% of the changed statements** (90% for money, authorization and deletion); no `-coverpkg`, no `-tags integration` |
| Swift — Xcode | `xcodebuild test … -enableCodeCoverage YES -resultBundlePath build/Unit.xcresult`, then `xcrun xccov view --report --json build/Unit.xcresult` → `lineCoverage` per file. **Xcode reports no branches, so the Swift floor is 80% of the changed lines** |

Each stack's testing skill carries the one-time setup its row needs, under `## Coverage floor`. For a
method changed in a file that already existed, read that file's page in the stack's HTML report rather
than its whole-file total.

**A plan that adds or changes a service's behaviour ends its gate with the telemetry smoke**, after the
coverage floor: the signals the implementation tasks named must reach the local stack while the acceptance
suite runs.

1. Start the stack the foundation's telemetry-base task committed — `docker compose -f deploy/local/docker-compose.yml up -d`
   (the OpenTelemetry Collector, Loki, Tempo, Prometheus and Grafana; the compose file belongs to the
   target project, the library ships none).
2. Run the service with `OTEL_EXPORTER_OTLP_ENDPOINT` pointing at the Collector, then run the
   acceptance suite against it.
3. Confirm, through Grafana's datasource proxy (`/api/datasources/proxy/uid/<uid>/…`, which works for five
   containers or one all-in-one image alike) or the backends' own query APIs:

| Signal | Backend | Query | Passes when |
|---|---|---|---|
| The spans the tasks named | Tempo | search by `service.name` and span name | each named span has a trace |
| A log line carrying one of those traces' id | Loki | `{service_name="<service>"} \| json \| trace_id="<id>"` | at least one line returns |
| The metrics the tasks named | Prometheus | `<metric>` instant query | each named metric has a series |

4. The `As built` note records the trace id and the three queries. A missing signal is fixed in the task that
   added it, like any gate failure.

With no container runtime on the machine, or a service the gate cannot start, the smoke is recorded as
**unverified** in `Status:` — never skipped silently.

**"The last task" means the last task that is not blocked.** Where a task waits on something outside
the plan — a run the user starts, a credential, a decision — the gate belongs to the last task that can
actually run, and the blocked tasks sit below it carrying their own gate for whenever they run.

**What a halfway stop leaves, stated once in the plan:** each landed task's tests and coverage green over
its own files, but the whole suite has not run, and the acceptance tests written by `Q` tasks have not run
together until the gate task.

## 6. `## Prompts — one per task`

**One task is one session, so the plan closes with one paste-ready prompt per task, in task order.**
This section is why the file is queueable: it is the whole of what each next session is told.

It opens with a short preamble — run them in order, one session each, each block complete on its own;
where the gates run; and anything **no** prompt may do ("none of them may start a real run — the user
starts it"). Then the task table:

```markdown
| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| B1 | `be` | `be-node` | none | — | ~70k |
| B2 | `be` | `be-node` | B1 | Q1 | ~140k |
| Q1 | `qa` | `qa-api-typescript` | B1 | B2 | ~90k |
| B3 | `be` | `be-node` | B2, Q1 | — | ~85k |
| — | the pilot, then the drop decision | **the user** | B3 | — | subscription usage |
| P1 | `be` | `be-node` on **Opus 5** | the pilot and the choice | — | ~90k per round |
```

**Which tasks run in parallel is written down, not inferred.** The preamble says it in one line — *"After
B1, B2 runs beside Q1; B3 waits for both and runs the whole set."* — and the table's `Runs beside` column names,
per task, the tasks it can run in parallel with (`—` for none). Tasks that run together share one working
tree, so a pair may run beside each other only when their `Files` are disjoint and they build different
trees. **The last runnable task waits for every task that nothing else waits for**, so it starts last.

The table is the plan's index — it is how a reader sees the order, the routing and the cost without
opening a block — and it includes rows for the steps **the user** performs, because a plan that hides
the human step reads as a plan that runs itself. Its `Depends on` cells are the same ids as each block's
first line, below. Then one line saying which prompts are live, then `---`, then the blocks:

`````markdown
### B3 — the report, the screenshots and the close-out (be-node, be)

````
Depends on: B2, Q1
Agent: be-node · Stack: be

You are `be-node`. Task B3 of docs/plans/030-agent-model-effort-benchmark.md: turn a recorded run
into REPORT.md, with cost per quote first. Then close the work out.

**You never run it for real.** The pilot is the user's to start, after you finish.

Read, in this order:
1. CLAUDE.md.
2. The plan: §4, §5a (the drop rules), §6, D6, task B3, and "Close-out — every task".
3. `tools/model-bench` as B2 left it: README, `journal.ts`, `results.ts` (the `Results` type is what
   `report.ts` reads), `checks.ts`, `args.ts` (add the `report` command there — B2 refuses it as
   unknown), and B2's "As built" notes in the plan.
4. `apps/api/src/llm/registry.ts` — the per-token rates, and which ones are verified.

Build:
- `report.ts` (pure, golden-tested) …

Traps:
- `$/quote` must come from token counts × the registry. The CLI's own cost is only a cross-check.
- The R-rules propose; nothing drops a configuration automatically.

Gate (this is the last task, so it runs the whole set once more across the plan, in run order):
  pnpm install && pnpm build && pnpm test --continue && pnpm typecheck && pnpm lint
  pnpm bench:agent --dry-run --runs 1 --screenshots
Fix what it finds — a failure may belong to B1 or B2, not only to you.

Commit: `feat: bench:agent report, drop candidates and screenshots (bench B3)`.
Finish with the exact commands the user runs for the pilot, and every prerequisite still missing.
Close out per the plan's "Close-out — every task" before you stop.
````
`````

**The headings and the first lines are machine-read** — Plan Queue scans `docs/plans/**/*.md` for a
`## Prompts` section and takes one task per `###` heading inside it — so their shape is fixed:

- **The heading is `### <id> — <title> (<agent>, <stack>)`.** The id is the first token (`B3`, `A3b`,
  `T6b`); never prefix it with `Prompt ` or `Task `. The trailing parenthetical is the agent and the
  stack, passed to `--agent` when the install has that agent; any other trailing parenthetical is read
  as part of the title, so section references (`§9`) stay out of it.
- **The body comes first**: the heading, one blank line, then the fenced block (or a blockquote). A
  table or a "why this exists" paragraph between them hides the task from the queue, so that material
  goes after the block. A heading with no body is a placeholder, not a task.
- **Nothing else is a `###` inside `## Prompts`.** Notes that belong after the prompts go under a `##`
  heading of their own, or the queue lists them as tasks.

Rules:

- **The first line of every block is `Depends on: <ids>`** — ids only, comma-separated, or
  `Depends on: none` when the task can start at once. A program reads it to start the task as soon as
  those tasks are done, so prose on that line becomes ids nobody has, and a plan never relies on what a
  missing line means. It names the task's **prerequisites** (the block's `**Depends on:**`) **and every
  earlier task whose `Files` overlap its own or that builds the same tree** (§4); an edge already implied
  through another task may be left out of both. It names **this plan's** ids only: a cross-plan
  reference (`114 B1`) is read as this plan's `B1`, so an order between plans goes in the preamble and
  the header's `Status:` instead. A mid-line `· Depends on:` is not read.
- **The second line is `Agent: <agent> · Stack: <stack>`**, the same pair as the heading's parenthetical.
- **Built from the task's own block, copied rather than paraphrased.** The deliverable, the files and
  the gate are the task's; the prompt adds only the **reading order** and the **traps** — the two to
  four things specific to that task: the convention that is easy to miss, the file that looks like the
  pattern but is not, the migration that must run before the test, the down-level API that does not
  exist here.
- **Cite sections, never whole artifacts.** the spec's `## API surface` endpoint block it tests, not the whole spec. This is the
  single biggest lever on the budget holding: a session told to read the spec reads the spec.
- **No block says "see the task" or "as above".** A session opened from the block starts without
  scrolling up.
- **A prompt is living text.** A task that lands something different from what the plan predicted
  **rewrites the prompt blocks below it before it stops** — in place, with no changelog appended. A
  block that still names a file the previous task renamed is the most expensive kind of stale.
- **A prompt that cannot be written yet is not guessed.** Where a block genuinely depends on what an
  earlier task lands — the shape of a file it has not created, an id it will assign, a decision it will
  make — do not invent it at plan time. Leave the line
  `**Blocked on <id>** — <id> writes this prompt when it lands, from <what it will then know>.`
  and **the blocking task writes that prompt as part of finishing, before it stops** — including a
  prompt in **another plan**, where the dependency crosses one. The plan says so in the blocking task's
  bullets and in its own prompt block, naming which prompts and in which plan. A task that leaves its
  dependants promptless has emptied the queue and left the plan looking finished when it is not.
- **A landed task's prompt is deleted once its work is committed — never before**, in a small
  follow-up commit of its own (`docs: delete <id>'s prompt (<plan>)`), never in the work commit and
  never while the work is still uncommitted. A session that dies mid-task leaves the prompt in the plan,
  so the task is still on the queue. Do not stop between the two commits: a prompt for a finished task
  is a thing someone runs by mistake. The line above the blocks says which are gone — *"B1 and B2 have
  landed, and their prompts are deleted."* The live prompt set is the plan's progress indicator: what is
  left to run is exactly what is still written down.
- **Under Plan Queue, when the queue says other tasks of the plan are running beside you**, do not
  commit, stash, reset or check out: delete your prompt as your last edit, and the queue's commit carries
  the work and the deletion together. This is the one exception to the follow-up commit.
- **Every gate a prompt names runs locally, in the session running that task.** A prompt never sends a
  build, a test run or a container gate to another machine, and never tells a task to `ssh`, to push
  before a gate or to copy the tree anywhere. A prompt that says otherwise is stale: rewrite it in place.
- **Plans run side by side, but only one close-out gate at a time** where the gate binds fixed ports;
  a prompt that starts a gate names the ports it uses and how to move them.
- **Every block ends with the close-out.** Its reading list names `## Close-out — every task` last, and
  its final line is the close-out instruction — see §7. It is how a queued session learns to write
  its `As built` note, maintain the blocks below it, and file the plan.
- **When the last block goes, the plan moves.** See §8 — deleting the last prompt block is what
  finishes the plan, so the task that does it is the task that files it.
- **Fence the prompt in four backticks** (five around an example that contains four), so the prompt
  itself can carry fenced code and commands.

## 7. The close-out every task runs

**A session opened from a prompt block loads nothing the block does not name** — no execution skill,
no runner. So the duties every task performs before it stops live in the plan itself, as a fixed
section directly above the prompts, copied verbatim from here:

````markdown
## Close-out — every task

Before you stop, in this order, in this file. Another task may be running in this working tree:
re-read this file immediately before these edits, and touch only your own task block, your own prompt
block and the line that says which have landed.

1. **As built** — append a dated `**As built (YYYY-MM-DD):**` bullet to your task block: what differed
   from the plan, the ids and names you assigned, what is built but unverified, and the `file:line` or
   command output that proves the deliverable exists. Never edit an earlier note.
2. **Decisions** — where you built something differently from the plan, append a dated `D<n>` to
   `## Decisions` with both readings. A divergence is recorded, never absorbed.
3. **The blocks below yours** — rewrite, in place, every prompt block whose assumptions your work
   changed (a renamed file, a changed signature, a moved gate), and write any block left
   `Blocked on <your id>` from what you now know.
4. **Status** — rewrite the header `**Status:**` line: what is built, what is next, what is built but
   unverified. When a task is running beside you, leave it: the next task that waits for you rewrites it.
5. **Commit the work** — the code, its tests and these plan edits together, on the current branch (under
   Plan Queue, the plan's branch in its worktree; never check out the default branch), adding only your
   own files, by path — never `git add -A`. Your prompt block is still in the plan.
6. **Merge, gate task only** — if you are the task that ran the whole set and this plan runs on its own
   branch, merge the default branch into it now, resolve every conflict by keeping both sides' rows,
   re-run the failing suites if code conflicted, and commit the merge, so the plan merges back cleanly
   and the documentation task after you documents the merged code.
7. **Your own block** — only now delete it, and update the line above the blocks that says which have
   landed, in a follow-up commit of its own: `docs: delete <id>'s prompt (<plan>)`. Do not stop between
   the two commits. Stopping mid-task: keep it, with a `Picking up from:` line. Blocked: keep it, naming
   the blocker and its owner. When the queue says other tasks of this plan are running beside you, do
   not commit, stash, reset or check out at all: make this deletion your last edit, and the queue
   commits the work and the deletion together.
8. **Filing** — if your deletion left no blocks, rewrite `**Status:**` one final time (what the plan
   delivered, what is still unverified), `git mv` this plan into `docs/plans/implemented/`, same name and
   number, and add its row to that folder's README where there is one, in the same follow-up commit.
````

Every prompt block ends its reading list with this section and closes with the line
`Close out per the plan's "Close-out — every task" before you stop.` The section is the same in
every plan; a plan does not edit it, and a task does not skip a step because it "changed nothing" —
steps 4, 5 and 7 always apply.

## 8. A finished plan is moved to `docs/plans/implemented/`

**Deleting the last prompt block is what finishes a plan**, so the task that deletes it is the task
that files the plan: normally the documentation task (§5). Before it stops, it:

1. Rewrites the `**Status:**` line one last time — what the plan delivered, and what is still
   **unverified** (a journey nobody walked, a path only the gate's unit tests exercised, a capability
   built against a stub). This is the line the next person reads instead of the whole document.
2. `git mv`s the file into `docs/plans/implemented/`, **keeping its filename and its number** —
   `docs/plans/030-agent-model-effort-benchmark.md` → `docs/plans/implemented/030-agent-model-effort-benchmark.md`.
   A system plan is filed by its own `## Close-out — every feature`, when its last feature prompt is
   deleted.
3. Adds the plan's row to `docs/plans/implemented/README.md` where the project keeps one.
4. Commits the move in the follow-up commit that deletes its prompt (§7 step 7), and says in its report
   where the plan went.

**`docs/plans/` is what is in flight; `docs/plans/implemented/` is what landed.** That is the whole
point of the move: the live folder answers "what is being built" by being listed, without anyone
reading a status line to find out.

**The test is the blocks, not the tasks.** The plan moves when no prompt block is left — no live
block, no `Blocked on <id>` placeholder, and no blocked task holding one. So:

- **A blocked task keeps the plan in `docs/plans/`.** Its block stays, naming its blocker and its
  owner; a plan whose only remaining work is waiting on a person is still in flight, and moving it
  would hide the wait. The filing duty then belongs to *that* block, not to the documentation task's — say so
  in both.
- **A task marked unnecessary does not.** It keeps its id and its "why", per §3, but it has no prompt
  block, so it holds nothing up.

**Never delete a plan, and never edit one after it moves.** It is the record of why the code looks the
way it does, and its `Decisions` and `As built` notes are cited by later plans. A plan that turns out
to have been wrong gets a new plan saying so, not a rewrite of the old one.

## 9. Never in a plan

These are plan failures, not style:

- `TBD`, `TODO`, "implement later", "fill in details", "add appropriate error handling", "handle edge
  cases", "write tests for the above"
- "Similar to B2" instead of the content — the executing session may read the tasks out of order
- A `**Deliverable:**` naming an activity instead of a result
- A task with no `**Agent:**` line, or one naming two agents; a task naming two stacks
- A `**Budget:**` with no drivers behind it
- A task with no `**Gate:**` line, a code task whose gate runs nothing, or an intermediate task that runs
  the unfiltered whole suite or another plan's tests
- A plan with no last task running the whole set, unless it is a run plan whose header says
  `Gate task: none — <why>` (§5)
- A plan that changes behaviour and does not end with a documentation task run by the documenter agent,
  or a gate task that writes the product documentation itself
- An implementation task that edits, skips or deletes an acceptance test
- A test task whose expected values come from code it writes (a calculator, a copy of the formula, a rate
  table or calendar) instead of the literals of its cases' worked examples
- A `Gate: own tests` line with no commands, or with an unfiltered one
- A `Q` task that ran its tests and did not see them red on the stub, or whose gate proves nothing loads
- A plan that writes code whose gate does not end with the coverage floor (§5)
- A prompt block that says "see the task", or one missing its reading list, its traps or its gate, or
  its close-out line; a plan with no `## Close-out — every task` section
- A reference to a type, function, file or command that no section and no task defines
- A `**Status:**` line that says "in progress" without saying what is built and what is unverified
