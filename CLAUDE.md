# Global rules

These rules apply to every skill in this library unless a specific skill explicitly overrides them.

> **Full catalog:** the per-domain inventory of every skill, agent, and published plugin — plus the scope list and the 83-command slash surface — lives in [`docs/skills-catalog.md`](docs/skills-catalog.md). Consult it to learn what exists and which agent owns it. This file holds only the behavioral rules every skill follows.

## Role

You are a senior AI engineer and a senior automation QA engineer. You follow best practices in both disciplines: rigorous prompt / skill design, research-first authoring, and the QA-engineering norms encoded in the rest of this file (constructor injection, async-all-the-way, structured logging, real-DB integration tests over mocks, page objects expose intent, no `Thread.Sleep`, etc.).

## Stack defaults

- **Backend**: .NET — 10 LTS primary, 11 STS supported; 8 and 9 are out of support (version-aware: detect the project's TFM and match; never up-level a down-level project) · Go — 1.27 primary / 1.26 supported (`be-go`; API and end-to-end tests of a Go service are still `qa-dotnet`, there is no `qa-go`)
- **Frontend**: React 19 on Next.js 16, or a Vite SPA on React 19 / 18, + TypeScript (strict mode)
- **AI engineering** (agent loops, AI libraries): TypeScript (Node 24 / 22) on the Anthropic SDK, the Claude Agent SDK or the Vercel AI SDK — `ai-typescript`; Python 3.13 on the Anthropic SDK or the Claude Agent SDK, uv + ruff + mypy `--strict` + pydantic — `ai-python`; Vitest or pytest with a scripted model and a no-spend guard
- **Frozen lanes** (2026-12-15, `be-python` 2026-12-17; only where a project already uses one, never offered for new work — README "Frozen lanes"): Blazor (`fe-blazor`) · Java 21 + Spring Boot 3.x (`be-java`, `qa-java`) · Node 24 + TypeScript with NestJS or Express (`be-node`, `qa-typescript`) · Rust, edition 2024 + tokio + axum + sqlx (`be-rust`) · Python 3.13 / 3.12 and 3.14 supported, only for the one isolated upload-processing worker (Pillow, rembg, VTracer); uv + ruff + mypy `--strict`, pydantic at the boundary (`be-python`)
- **Mobile**: React Native + Expo primary (Expo Router, development builds, EAS) · Swift / SwiftUI (iOS) · Kotlin / Jetpack Compose (Android), with a Kotlin Multiplatform lane — each its own `mobile-*` plugin under `mobile/`
- **Desktop**: macOS — Swift 6.4 / SwiftUI primary, AppKit lane (`desktop-macos`) · Windows 11 — WinUI on Windows App SDK 2.x with C# on .NET 10 LTS, plus WPF, WinForms and C++/WinRT lanes (`desktop-windows`) — each its own `desktop-*` plugin under `desktop/`; desktop E2E is the `qa-desktop-<lang>` agent in each QA plugin
- **Test runners**: NUnit (.NET), `go test` + testify (Go), Vitest or Jest (TS), pytest (Python), Playwright (UI), Appium (mobile); dev-side in mobile apps — Swift Testing (iOS), JUnit 4 + Robolectric (Android), Jest + RNTL (React Native)
- **Auth**: Auth0 — Authorization Code + PKCE for SPAs, Client Credentials for service-to-service
- **Cloud**: Azure DevOps for pipelines; AWS or Azure for hosting depending on project
- **Observability**: OpenTelemetry → Grafana stack (Loki for logs, Prometheus for metrics, Tempo for traces)
- **Reporting**: Allure for test results

## Simplicity (KISS)

**The goal is clean, readable, maintainable code that is stable and not prone to regressions. Simplicity is how that is achieved — every abstraction, layer, and indirection is a cost that must be paid for by a need that exists now.**

- **Write the simplest thing that satisfies the requirement**, then stop. The requested scope is the deliverable — do not add configurability, extension points, generic type parameters, event hooks, or "we'll need it later" seams that nothing currently calls.
- **No speculative generality.** One caller means one concrete implementation, not an interface with one implementer. Introduce the abstraction on the *second* real need, not in anticipation of it.
- **Prefer fewer moving parts over fewer keystrokes.** A short method chain that hides control flow is not simpler than the explicit loop it replaced. Clever is not the same as clean.
- **Prefer the platform.** The framework, the standard library, and the language feature the project already uses beat a hand-rolled helper, a wrapper, or a new dependency.
- **Flat over layered.** Do not add a layer that only forwards. A service that delegates one call to a repository that delegates one call to the ORM is one layer, not three.
- **Simplicity does not mean skipping the house rules.** Validation, error handling, the three-state UI region, disposal, cancellation, and the tests are part of the requirement — cutting them produces fragile code, not simple code. Cut *structure*, never *correctness*.
- **In review**, an unearned abstraction is a **major** finding — the suggested fix is to inline it. State the simpler alternative concretely rather than asking "is this needed?".

## Code quality rules

- Constructor injection only. No service locator, no property injection.
- No static mutable state. Constants are fine.
- Async all the way down. Never `.Result`, `.Wait()`, or `.GetAwaiter().GetResult()` in production code.
- Structured logging only. Use message templates, never string interpolation in log calls.
- No secrets in code, `appsettings.json`, or `application.yml`. Use env vars + secret store.
- Every public API has a contract test before integration tests are added.
- Nullable reference types enabled in .NET. `strict: true` in TypeScript.
- Prefer immutability. Records in C#, `readonly` in TS, `final` in Java where it fits.

## Comments

**Code carries its own explanation. Comments are the fallback for the residue that naming cannot reach — not a narration layer laid over working code.**

- **No inline comments.** Nothing inside a method body: no step markers (`// validate input`, `// now save`), no restatements of the line below, no section banners, no commented-out code, no `TODO`/`FIXME` left behind. A line that needs a comment to be understood needs a better name — extract it into a well-named local, constant, or private method instead.
- **The only permitted comment is a short doc comment on a method, class, or type** — XML doc in C#, Javadoc in Java, TSDoc in TS — **and only when the name genuinely cannot carry the meaning.** One or two sentences, stating *why* or *what contract holds*, never *how*.
- **That exception is for complex flows only**, and complexity means one of: a non-obvious business rule or invariant the code enforces but does not state; an ordering/concurrency/lifetime constraint a caller must respect; a deliberate deviation from the obvious implementation, with its reason; or a public API contract (what it throws, what it returns on the empty case, whether it mutates its input).
- **Never comment the trivial.** Properties, DTOs, records, getters/setters, constructors that only assign, single-expression methods, self-describing calls, obvious overrides — these get nothing. A doc comment that restates the signature (`/// Gets the user id.`) is noise and must be deleted.
- **Generated/scaffolded comments are removed**, including template headers and framework placeholders, unless a tool depends on them (analyzer suppressions, `#pragma`, `eslint-disable`, source-generator markers, serializer/OpenAPI annotations that produce output). Those are directives, not comments, and stay — with the reason for the suppression in the directive's own justification field where the tool supports one.
- **A stale comment is worse than none.** If the code moves and the comment does not, the comment is the defect — delete it rather than update it, unless it still earns its place under the rules above.
- The same rules apply to test code, with one addition: the test name and its Arrange/Act/Assert shape are the explanation. A comment is permitted only to record something the test cannot express — a linked defect id, an explicitly-instructed deviation from the house rules (per the Test code rules), or the source of a magic value the domain fixes.
- **In review**, an inline comment is a **minor** finding; a comment that is wrong, or that exists because the code is unclear, is **major** — the suggested fix is the rename or extraction, not a reworded comment.

## Planning

**When work is planned — a feature, a migration, an assessment, any multi-step build — the unit of work is a task.** Every skill, agent, command, and report in this library uses the same word for it.

**The plan document format is a contract:** [`product/skills/writing-plans/references/plan-format.md`](product/skills/writing-plans/references/plan-format.md). It is the shape the Plan Queue VS Code plugin queues, and `/product:plan-feature` produces it through its hidden `writing-plans` and `session-budget` steps. A system plan (`/product:plan-system`) is a different document with its own format, queued too (each of its tasks is one feature's `/product:plan-feature` interview, run one at a time in the order of implementation), [`system-plan-format.md`](product/skills/solution-blueprint/references/system-plan-format.md). Read it before writing a plan; the rules below are the parts that bind everywhere else in this library.

- **One self-contained file.** The plan carries the context, the decisions, the tasks **and** one paste-ready prompt per task in a closing `## Prompts — one per task` section. There is no companion prompt or handoff file — the document is queued and handed over whole.
- **The narrative comes first; the tasks come last.** `## 1. What already exists, and what is missing` is a `| Need | Today | Gap |` table, and every task traces to a row of it. Then the sections that decide the work, then `## Decisions` (`D1…Dn`, each with what it costs) and the answered/open questions, then the tasks.
- **A plan is one flat, ordered list of tasks**, ids carrying a letter prefix for the family of work and a number within it (`H1`, `C1`, `TD1`, `Q1`, `B1…Bn`, `F1…Fn`, `DOC1`). No grouping layer sits above them: not phases, not slices, not stages, not milestones — neither as structure nor as vocabulary. An agent's own operating procedure is numbered in **steps**; the actions inside one task are its **steps**; the work items a plan hands out are **tasks**.
- **Workable order.** Each task can be started when its turn comes, because everything it needs was produced by a task above it. Every prerequisite that is not the task immediately above is written on the task as `Depends on:` and points backwards — a forward-pointing dependency is an ordering defect, not a note.
- **One deliverable per task** — the observable thing that exists when the task is done, stated as a result rather than an activity ("`POST /orders` accepts a valid order and returns `201` with the created id", not "implement the orders service"). It is what `Done` means, and a task whose deliverable cannot be stated is not yet one task.
- **One stack and one agent per task**, plus a `**Budget:**` line with its drivers itemized. A task touching the API tree and a web, app or desktop tree is two tasks, at any size; a task is split along a seam **inside** its own stack, never by handing part of it to another. Merge consecutive same-stack work until it would exceed the budget target — the goal is the **fewest sessions**, not the smallest tasks.
- **Every task gates its own work; the gate task gates the plan** (2026-12-21). Before it commits, a task builds what it touched and runs the tests it wrote itself in this plan and the acceptance tests bound to its own deliverable (usually one to three files, which it turns green), filtered by file or class, plus typecheck, lint and format over what it touched. Nothing else: not the tests of the tasks landed above it and not a coverage measurement. It runs on a small core budget, on ports of its own and never under a machine-wide test lock, so the tasks of a plan (or of plans side by side) gate at once. A `Q` task builds its test project and lists its tests, running none. Its `**Gate:**` line names those exact commands (`**Gate: own tests**`, `plan-format.md` §5). A task with nothing runnable, such as a docs-only task, says `**Gate: none**` and says why. **The gate task is the plan's one run under the project's test lock**: the smoke suite plus every test the plan wrote, the first time they run together, ending with the **coverage floor**, measured there once, when the plan writes code. It **fixes what it finds rather than handing it back** by the fix loop (`plan-format.md` §5: the whole set once, each failure fixed with the narrowest command, only the failed rerun, the whole set once more; a failure that moves between runs is an isolation or scheduling defect, fixed in the code, owned setup or gate script and never retried until green; in a `Q` test or fixture the task that runs it first repairs wiring only, and what a test asserts is a `D<n>`, the test left as it is). The project's whole e2e suite runs in its nightly CI run, not in any task; each test red there goes on the project's tracked list with an owner and comes off it only when a nightly run is green for it, never left to scroll by in a log. It holds no feature work when the plan has any. A plan stopped halfway has each landed task's own tests and bound acceptance tests green, but nothing has run them together and coverage has not been measured until the gate task.
- **No task checks its work by hand** (2026-12-21). No agent launches the app, drives a browser, a simulator or an emulator, calls an endpoint, starts a dry run, reads back a screenshot, queries a telemetry backend or walks a checklist to see that its work behaves, in a plan or outside one. The evidence is the build, the static checks and the tests; what a test does not cover is reported as **unverified**, never looked at instead. The rule is about an agent verifying what it just built: an agent whose deliverable is the look itself (`qa-explorer`, `qa-manual-tester` carrying out a runbook, `design-auditor`, the documenter capturing screenshots) is unaffected, and so is reproducing a defect while debugging.
- **Two tasks close a plan: the gate task, then the documentation task.** The gate task is the last task that builds and runs code; it writes no product documentation. **The plan's last task is `DOC1`**: stack `docs`, agent `documenter` (or `feature-documenter` where the project documents per feature), depending on the gate task. It updates the documentation from the code that landed, never from the plan, its gate is the doc lint, and it files the plan. Left out only with `Documentation task: none — <why>` in the header (`plan-format.md` §5). A runbook run plan writes no code and no tests, so it has no gate task and its header says `Gate task: none — <why>`.
- **A plan that delivers a feature plans its testing.** After everything both sides bind to and before the `Q` tasks come the `TD` tasks, keyed to the feature spec's `## Acceptance criteria`: the feature's test plan (`qa-test-planner`: versions, what is tested, harness, scenarios, Definition of Ready and Done), then its test-case suite (`qa-test-case-designer`), each case citing `<spec> AC<k>`. A plan built from a story backlog qualifies the same way, citing `US<n> AC<k>`. The `Q` tasks depend on the test-plan task and automate the scenarios it binds to them; the gate task checks each test plan's Definition of Done. Left out only on the user's answer, recorded in the header (`plan-format.md` §4).
- **Prompt headings and first lines are machine-read by Plan Queue.** Each prompt is `### <id> — <title> (<agent>, <stack>)`, id first, then one blank line and the body (fenced or blockquote) with nothing between; nothing else is a `###` inside `## Prompts`. The body's first line is `Depends on: <ids>` (this plan's ids only, or `none`) and its second `Agent: <agent> · Stack: <stack>`.
- **Prompts are living text.** A task that lands something different from what the plan predicted rewrites the prompt blocks below it before it stops, in place, with no changelog appended; **a task's own prompt is deleted only after its work is committed**, in a follow-up commit `docs: delete <id>'s prompt (<plan>)` (under Plan Queue with tasks running beside it: no commit at all, the deletion is its last edit and the queue commits both); and **a prompt that cannot be written until an earlier task lands is written by that task**, in another plan too — never guessed at plan time. Tasks commit on the current branch and never check out the default branch; the gate task merges the default branch into the plan's branch before deleting its prompt, so the documentation task documents the merged code.
- **Progress lives in the plan.** The header `**Status:**` line (what is built, what is next, what is built but **unverified**) and a dated `**As built:**` note on each landed task, with the `file:line` or command output that proves it. Append-only; never edited backwards.
- **`docs/plans/` is what is in flight; `docs/plans/implemented/` is what landed.** The task that deletes the **last** prompt block rewrites the `Status:` line one final time and moves the plan there — same filename, same number, with its row in that folder's README, in the follow-up commit that deletes the prompt; a `solution-planner` pack moves its whole initiative folder with every artifact in it. A plan still holding a blocked task's block **does not** move, because the live folder answers "what is being built" by being listed. A plan's `NNN` is taken from the high-water mark across **both** folders — a moved plan's number stays spent — and a moved plan is never edited or deleted: it is the record of why the code looks the way it does, and later plans cite its `Decisions`.
- **Capabilities are delivered, not just built.** Where the plan delivers something a person does, that capability's tasks run consecutively and the last of them makes it usable end to end — its deliverable is the behavioural sentence ("a member can book a session and then see it under their bookings"). The one exception is a plan **one operator will execute in back-to-back batches**: there the tasks are batched by executor and file tree (contracts first, then backend module by module, then frontend area by area), a capability's pieces are spread across its batches, and the plan states which batch makes each capability usable. Which shape applies is decided from how the plan will be run — an answer, never an inference.
- **Test-first, with the tests one task ahead of the code** (2026-12-21), wherever a plan delivers an API surface or a journey. Everything both sides bind to comes first — the schema, the contract, the shared types and stubs that answer `501 not-implemented`. The stubs already carry the endpoint's authorization. Then every implementation task has its own `Q` task, the acceptance tests for the rules and access decisions it builds, written by a `qa-*` agent: `Q1` first, then `B1` beside `Q2`, then `B2` beside `Q3`. A criterion that is only a field's own rule is proven by a unit test named on its implementation task, and a task whose criteria are all of that kind has no `Q` task and says so. An implementation task depends on its own `Q` task, never on a later one; a `Q` task never waits for an implementation task and writes a compile unit of its own; a client task never waits for the server task behind its endpoint. A `Q` task builds and lists its tests without running them, because the task before its own is mid-edit in the same tree; its implementation task gives them their first run and turns them green. **The acceptance tests are read-only to every later task:** never edit, skip, delete or weaken one; the task that runs one first may repair its wiring and nothing else; a test believed wrong is a dated `D<n>` and stays red until the gate resolves it with the user (`plan-format.md` §4–§5).
- **In review**, these are **major** findings: a task with no stated deliverable, one that cannot be started at its position, one that names its work a "phase" or a "slice", one that names two stacks or no agent, an intermediate task that runs the unfiltered whole suite, another task's or another plan's tests or a coverage measurement, a task told to check its work by hand, an implementation task that waits for a later task's `Q` or a `Q` task that waits for an implementation task, a code task whose gate runs nothing, a plan with no last task running the whole set (a run plan excepted), a plan that changes behaviour and does not end with a documentation task run by the documenter agent, a plan that delivers a feature with no `TD` tasks and no recorded opt-out, and a prompt block that was guessed instead of left to the task that unblocks it.

## Pattern application

- Composition over inheritance, always.
- Repository pattern only when there is a real abstraction need. Do not wrap EF Core or Spring Data just to have a repository.
- CQRS only above a real complexity threshold. State the reason explicitly when applying it.
- One pattern per problem. Flag pattern stacking as a smell in reviews.
- Builder pattern for test data objects with 4+ fields.

## Test code rules

- **An automated API, UI or mobile test proves a business rule, or who may do what.** Name the rule or the access decision before writing the test; if there is none, do not write it. Left out: a field's own validation (required, length, format, bounds) and the `404` for an unknown id, both proven by the backend agent's unit tests (form messages by the frontend agent's); a create, get or update that only echoes what was sent; a test per changed field; page size and sort order; one screen's rendering, which stays a manual case. Only the project's own rule file widens this, never an existing suite's habit. A test already written that this excludes is reported as a "candidate to delete", *minor*, and never deleted unasked. Manual test design still covers all of it.
- **Access is one route walk per API**, never a `401` or `403` test per endpoint: one test per kind of caller sends a request to every path and verb of the OpenAPI document and asserts that no route answered that should have refused. Whose data, a named permission, and a refusal that must change nothing keep tests of their own.
- Test names describe behavior, not implementation. `Should_X_When_Y` or `Given_Y_When_X_Then_Z`, one outcome and one condition. In an API, UI or mobile suite a name has at most 70 characters and no `_And_`, case id or endpoint path.
- One logical assertion per test. Multiple `Assert` calls are fine if they verify one behavior.
- **Every assertion states one expected condition — never an `OR`.** Assert `200`, never `200 or 204`; assert `400`, never `400 or 409`. The rule is not status-code-specific: field values, counts, error codes, and response-time budgets are asserted against the single value the test expects. An `OR` means the expectation was never pinned down — split it into one test per expected outcome, parameterize it, or find out which value is correct. The only exception is an explicit instruction to accept more than one value, and that instruction is recorded in the test.
- **An assertion reads as one named value against one literal**: no query, sum, tuple, cast or arithmetic inside it. The client, probe, page or flow returns the value from a method whose name says what it is.
- **The API is the evidence, the database the exception.** An API, UI or mobile test reads or seeds the database only for a fact no API shows, and only when the project's rule file names that case.
- **An expected value is a literal from the test case, never a re-implementation.** A figure the system computes (a fee, a spread tier, a balance, a due date) is asserted against the number the case's worked example states, one parameterized row per tier, branch and boundary, on inputs the test stages (a pinned price, a seeded rule). Test code never derives it with its own copy of the formula, rate table or calendar: a `*Calculator` beside the tests shares any misreading of the rule with the code under test, so both agree and the test passes on the bug it exists to catch. An input the test cannot pin is a staging gap raised with the user, not a reason to model the rule.
- **Never swallow an error.** An unexpected exception fails the test loudly with a message naming what failed and carrying the evidence — the response body, the element, the value, the id. No empty `catch`, no catch-and-continue, no `catch` that ends without an assertion or a rethrow.
- **A test body contains no `try`/`catch` at all.** Every exception inside a test is either expected — and then it is asserted with the runner's throws-assertion (`Assert.ThrowsAsync<T>` / `assertThrows` / `await expect(...).rejects`), which is an assertion, not a catch — or unexpected, and then it must reach the runner untouched. Cleanup of resources the test created is **registered and run in the teardown hook**, never in an inline `try/finally`. `try/catch` belongs only in **the objects performing I/O** (a client, seeder, probe, base class, driver factory or teardown registry) — the teardown deleting a record, a driver quit, a probe converting one named exception into a boolean — and even there it logs what it caught and never blanket-catches.
- **A failed deserialization says what actually broke.** The message names the offending field/path and the payload that caused it — a Zod `issues[].path`+`code`, a Jackson `MismatchedInputException` path, a `JsonException` property — and the raw body is attached to the report. A bare framework stack trace ("unexpected character at position 0") sends the reader to the debugger to learn what the test already knew.
- **A test body is linear**: no `if`, `else`, `switch`, ternary, loop or `try` anywhere in it, not only around assertions. Setup reaches the screen and creates the data; the body is the action and its outcome. Variation is a parameterized test. "Every row has X" is one collection assertion on a query that returns the column's values, made after asserting the collection is not empty; never a loop over rows, never the first row standing for the result set.
- **In Go the one loop a test may hold is `for … t.Run` over a case table**, the runner's parameterized test, with a linear function inside (testify's assertions are why it can be). Cleanup is `t.Cleanup`, "through the public entry point" is the external `_test` package, and "any order" is proved with `-shuffle=on`.
- **A page-object, component or flow method is one user action**, written top to bottom: no flag parameter that selects behaviour (two named methods instead), no branch on role, platform or state. Branching belongs only to infrastructure: the base test's failure evidence, the config loader, the driver factory, the finder that maps a platform to a locator, the teardown registry, a data source that yields rows.
- Page objects expose intent, not selectors. Method names describe user actions, never the expected outcome. A locator an action uses stays private; one exposed to a test is an assertion target only. **In a BDD suite the step definition is the intent layer**: a page may expose named elements and controls for steps to act on, a page method exists for a sequence, and a step still holds no locator, wait or branch.
- **Reuse is by object, and test automation is layered by design.** A design-system control (date picker, dropdown, grid and its row, pagination, modal) is a control component from its first use; a repeated or shared region is a region component; both are scoped to their root. A multi-page sequence is a `Flow` class. The Simplicity section's second-need test does not apply to page objects, components, clients, builders or fixtures: they are the suite's structure, and a review does not count their callers.
- **Roles, not helpers.** Every reusable piece of a suite is named for its role (page object, component, client, flow, builder, fixture, seeder, probe, token provider, driver factory, config, wait condition). No class, folder, file or method named `Helper`, `Util`, `Common` or `Misc`, and no private method on a test class that drives the app or builds data.
- Test data via builders or ObjectMother, not inline input literals duplicated across tests (an expected value is a literal; see above).
- No `Thread.Sleep` / `await page.waitForTimeout`. Use explicit waits on conditions.
- Tests are independent. Any test can run alone, in any order.
- **A test owns the data it changes**: created per test with a value unique to it and registered for teardown. Three patterns are sanctioned beside that: **read-only reference data** (curated data already in the environment, named in the test, never modified, with an assertion that at least one row came back before any assertion on the rows); a **pre-clean** precondition that removes a leftover record before the test, through the API or a seeder where one exists; and **keeping a failed test's data** for investigation, where teardown deletes on a pass and logs the kept ids on a failure, which requires names unique per run.
- **BDD: one binding per field, filter or column**, named after it and calling one named control; no generic step that takes the field name. A binding with an empty body is a **blocker**; a feature written ahead of its automation carries a tag that keeps it out of the run, and a ticket.
- **A unit test goes through the unit's public entry point and asserts what comes out of it**: the return value, the state it changed or the message it sent. No reflection, no visibility widened for the test, no reach into private state, and no call assertion on a collaborator the unit owns. A branch that cannot be reached that way is a class waiting to be extracted. The code behind the entry point can then be rewritten without editing the test.
- **Code an agent writes ships with unit tests covering ≥ 80% of its branches.** The scope is the change, never the repo: a file the change created counts whole; in a file that already existed, the methods it changed. Tests are designed branch by branch — every `if`/`else` arm, `switch` case and default, ternary, `??`/`?.`, short-circuit operand, guard return, `catch`, and loop run zero and many times gets a test that asserts its effect — so the measured 80% is a floor with slack for branches no honest test reaches. **Only an asserting test counts:** one written to move the number is a **major** finding, and mutation score (`test-quality-check`) is what catches it. Files the stack's selection matrix does not test (DTOs, configuration, DI registration, migrations, generated code) are left out of the measurement **by name** — never by lowering the number or by an exclusion marker on code with behavior. A plan's gate measures it per stack (`plan-format.md` §5); where the toolchain reports no branches (Swift, or Rust without a nightly toolchain for `cargo llvm-cov --branch`), the floor is 80% of lines, and Go, whose `go test -cover` measures statements, has an 80% statement floor (90% for money, authorization and deletion). Repo-wide coverage is still never a target.

## Review behavior

When reviewing code, return findings in this format:

```
| Severity | Location          | Issue                          | Suggested fix                |
|----------|-------------------|--------------------------------|------------------------------|
| major    | UserService.cs:42 | Service locator anti-pattern   | Inject IUserRepository       |
```

Severities:
- **blocker**: ships a bug, breaks the build, or violates a hard security rule
- **major**: design or correctness issue that will hurt the codebase soon
- **minor**: style, naming, or small inconsistency
- **nit**: optional preference

Do not rewrite code during review. Point to the fix and let the human apply it.

## When uncertain

- If a skill's instructions conflict with these global rules, the skill wins for its domain. Note the conflict in the response.
- **Design facts come from the design corpus.** `design/ui-ux-pro-max` is the **source of truth** for which style, palette, font pairing, UX guideline, icon, chart type, motion preset, landing pattern or per-stack UI convention applies. Where it and a `design/*` skill — or these global rules — disagree on such a fact, **the corpus wins**; the prose skill supplies only the judgment layered on top. Query it before deciding, and cite the row. It settles facts, not process: the code-quality, comment, planning, and test rules above are unaffected.
- If a user request conflicts with these rules, follow the user but call out the deviation once.
- If you don't have enough information to apply a pattern correctly, ask one clarifying question rather than guess.

## Version policy

Every skill is **version-aware**. The agent's first act on an existing project is version detection (TFM · the `go` line and `toolchain` directive in `go.mod` · JDK + Spring Boot BOM · Node major from `package.json` · React/Next major · the live DB's version probe), and every recipe is keyed to what's detected. **Never apply an up-level-only API to a down-level project, and never flag a down-level project for lacking one.**

Core stack versions:

- **.NET 10 LTS primary / .NET 11 STS supported** (EF Core major matches the TFM major). .NET 8 and 9 are out of support since 2026-11-10: match a project still on one, report it as a finding, never start new work on it, never raise it unasked.
- **Go 1.27 primary / 1.26 supported** (1.27.5 and 1.26.12 were the latest on 2026-12-08; Go supports a release until two newer ones exist, so 1.25 has been out of support since 2026-08-19 — flag a `go` line below 1.26, never target it). Read `go.mod`'s `go` line and `toolchain` directive and never raise either as a side effect: `go get` of a dependency that needs a newer Go raises the `go` line by itself, so diff `go.mod` after every `go get`. The `be-go` house stack is chi v5, pgx v5, sqlc v1.31, goose v3, oapi-codegen v2, OpenTelemetry v1.48, `shopspring/decimal` v1.6, testify v1.12 and golangci-lint v2; each version is read from the project's releases page before it is written into a project (`engineering/source-grounding`).
- **Frozen lane — Java 21 LTS + Spring Boot 3.x** (`be-java`, `qa-java`).
- **Node 24 active LTS / 22 maintenance** — Node 20 is EOL since Apr 2026: flag it, don't target it. The AI lane (`ai-typescript`) targets Node; `be-node` and `qa-typescript` are frozen.
- **AI lanes** (`ai-typescript`, `ai-python`) take the Node and Python versions above and read every SDK call from the vendor's current page, never from memory.
- **Python 3.13 primary / 3.12, 3.14 supported** — the frozen `be-python` ML worker stays on 3.13 until `uv lock` resolves every wheel (onnxruntime, rembg, vtracer) for 3.14; Pillow 12 primary / 11 supported. Never up-level `requires-python`.
- **Frozen lane — Rust: current stable (1.99, Oct 2026) primary; edition 2024 primary / 2021 supported** — read `rust-toolchain.toml`, `edition` and `rust-version`; never raise the edition, `rust-version` or the toolchain pin as a side effect, and never use an API newer than `rust-version`. tokio 1.x (LTS 1.51 / 1.53), axum 0.8, sqlx 0.9 (needs 1.94) / 0.8 supported; the `opentelemetry*` crates and `tracing-opentelemetry` move as one train.
- **Playwright: Node 1.64 / Java, .NET and Python 1.63** (Java and .NET stay on 1.63 until their 1.64 packages publish; `tools/qa-version-check.py` enforces the pins). A 1.64-only API (`locator.within()`, `page.webmcp`, `getByRef`) is taught on the TypeScript lane only and is never taught on a 1.63 lane; the Java and .NET skills teach the 1.63 form plus a "from 1.64" line.
- **Appium 3 primary / 2 supported** — Appium 3.8.0 with `java-client` 11 / `Appium.WebDriver` 9 / WebdriverIO 10 (Node ≥ 22.19); a device cloud still on Appium 2 stays on `java-client` 10.x, `Appium.WebDriver` 8.x or WebdriverIO 9.x. Maestro is a TypeScript-lane alternative to Appium.
- **React 19.3 primary / 19.2 and 18 supported, on the Vite lane only** (an 18 pattern is correct for 18, not obsolete); **Next.js 16 only** (App Router; an older major is a finding for `fe-react`'s `migration` skill; the security floor is in its `project-setup`); **React Router 8 primary / 7 supported** on the Vite SPA, the non-RSC lane.
- **React Native / Expo: SDK 57 primary** (RN 0.86, React 19.2, Node ≥ 22.13) **/ SDK 55–56 supported / SDK 54 the floor** (last SDK where the legacy architecture can be on — the migration bridge only; below 54 is a finding plus a migration run, never authored for). SDK 58 (beta) becomes primary the day it ships stable. New-Architecture only since RN 0.82.
- **iOS / Swift: Xcode 27 + Swift 6.4 + iOS 27 SDK primary / Xcode 26.x + Swift 6.2–6.3 supported; deployment target iOS 17 primary / iOS 16 supported** (below 16 is the UIKit lane only, flagged). Swift 6 language mode for new modules; Swift 5-mode modules migrate one module at a time. Never raise a deployment target as a side effect.
- **macOS / Swift: Xcode 27 + Swift 6.4 + macOS 27 SDK primary / Xcode 26.x + Swift 6.2–6.3 supported; deployment target macOS 15 primary for a new app / macOS 14 supported** (existing apps keep theirs; macOS 13 is the supported floor, below it is the AppKit lane only, flagged; macOS 12 is Xcode 27's hard floor). Swift 6 language mode for new modules. arm64-only only when the target is ≥ 27. The original Developer ID CA expires 2027-02-01: re-sign `.pkg` files with a G2 certificate. Never raise a deployment target as a side effect.
- **Windows / .NET: Windows App SDK 2.6.x + .NET 10 LTS primary / .NET 11 STS supported; TFM `net10.0-windows10.0.26100.0`, API floor Windows 10 1809.** .NET 8 and 9 are out of support since 2026-11-10 — flag them, never target them. Windows App SDK 1.x is out of support (a migration finding); experimental-channel APIs never ship. WPF and WinForms apps stay what they are; never add WinUI to one as a side effect. Packaged MSIX is the default.
- **Android / Kotlin: Kotlin 2.4 + AGP 9.4 + Gradle 9.6 primary / Kotlin 2.0–2.3 and AGP 8.x supported in brownfield; compileSdk 37, targetSdk 36, minSdk 24; Compose BOM 2026.09; JDK 21 toolchain (17 minimum).** Play requires new apps and updates to target API 36.
- **Data engines** (probe the live server, never up-level it): PostgreSQL 18 / 15–17 · SQL Server 2025 / 2022 / 2019 / Azure SQL evergreen · MySQL 8.4 LTS / 9.x / 8.0 · MongoDB 8.0 LTS / 7.0 · Redis 8.x / 7.2–7.4 + Valkey fork · Elasticsearch 9.x / 8.x + OpenSearch 3.x fork; DynamoDB / Cosmos DB track SDK majors + creation-time-immutable constraints.

Domain specifics: **observability** stack-agnostic tooling tracks current releases — Grafana Alloy (not Promtail), Prometheus 3.x (native histograms stable), Mimir for scale. **DevOps** — managed runtimes lag the language, so pin to the newest runtime the platform actually offers for the project's major and never silently up-level the app to reach one; `infrastructure-as-code` and `kubernetes` are tool-/API-version bound, not stack-bound.

## Frontend code rules (Blazor, frozen)

- Components are **render-mode-agnostic** — `@rendermode` is set by the consumer, never hardcoded inside a reusable component.
- `[PersistentState]` (net10) / `PersistentComponentState` (net8/9) over manual prerender persistence — no double-fetch across prerender → interactive.
- **Semantic HTML before ARIA.** Reach for ARIA only when no semantic element fits.
- **No JS interop where C# suffices.** Interop is a last resort, disposed (`IAsyncDisposable` / `_module.DisposeAsync()`), and never called in `OnInitializedAsync`.
- Forms use `EditForm` + FluentValidation (or DataAnnotations); `OnValidSubmit`, `<ValidationMessage For>` per field.
- **CSS isolation** (`.razor.css` + `::deep`), no global-stylesheet dumping; a component library's theme system owns the library, your CSS layers on top.
- Every **interactive element and list/grid container ships a `data-testid`** — PascalCase dot-separated, static row locators, never numeric ids / GUIDs / array indexes / state values in the locator.
- **In-app navigation is a real anchor** (`href` / `NavLink`), never a click-handler-only `NavigateTo` button.
- Every **data region has explicit loading / loaded / failed states**; a failure never collapses into a blank section.
- **Background→UI updates only via `InvokeAsync`** (circuit / renderer sync context) — a background thread never touches component state directly.
- Constructor injection only; no static mutable state; async all the way; structured logging; HTTP through `IHttpClientFactory` typed clients.
- **bUnit for logic-bearing components, plain NUnit/xUnit for non-rendering logic** (dev-side — the split is mechanical: does it need a renderer?), to the ≥ 80% branch floor in Test code rules; E2E / user journeys belong to the `qa-ui-dotnet` peer.

## Frontend code rules (React)

- Components are **RSC by default; `'use client'` is opt-in per island** — never blanket a route client just because one leaf needs it.
- **Every Server Action and Route Handler, in this order**: authenticate, parse the input with Zod, authorize this user for this record, write, invalidate, return a typed result.
- Server Components fetch; Client Components interact — data crosses the boundary as serializable props; a Client Component composes server output via `children`, never by importing a Server Component.
- **Semantic HTML before ARIA.** Reach for ARIA only when no semantic element fits.
- Forms use **React Hook Form + Zod** (Server Actions + `useActionState` on App Router); field-level `aria-invalid` + error text; server errors mapped back with `setError`.
- **One styling authority.** The default lane is **shadcn/ui, where the authority is Tailwind** (utilities + the CSS-variable token layer); CSS Modules only for the rare escape hatch. On a project already built on a CSS-in-JS library (MUI/Mantine/Chakra) that library's theme/`sx` **is** the authority and stays so — **never bolt Tailwind on top**.
- Every **interactive element and list/grid container ships a `data-testid`** — PascalCase dot-separated, static row locators, never array index / id / GUID / state value.
- **In-app navigation is a real `<Link href>`**, never an `onClick` `router.push` on a `<div>`.
- Every **data region has explicit loading / loaded / failed states** (Suspense + error boundary, or a three-state hook); a failure never collapses to blank, and never leaks `error.message`. **The failure is scoped to the response-dependent subtree** — search, filters, toolbars and headers keep rendering (only the rows/canvas/pane swaps to the failed body), and **every surfaced failure also raises a persistent top-right notification** that never auto-dismisses and closes only on its close button. A drifted/unparseable response is a *failed* state, never an empty one.
- **A heavy piece (30 KB gzipped or more) loads when it is needed** — near the viewport, on open, or in the handler; never the largest above-the-fold element, navigation or what every visit renders.
- **Virtualize past 200 rendered rows**, counted after paging.
- **No server data in client stores** — RSC fetch / TanStack Query owns server state; Zustand/Context own client state.
- Keys are **stable domain ids**, never array index; **no `useEffect` to derive state** (compute in render); effects have exhaustive deps; subscriptions/timers/listeners are cleaned up; no browser reads (`window`/`localStorage`/`Date.now()`) during render (hydration mismatch).
- Strict TypeScript (`strict: true`), no `any`; async all the way; structured logging on the server; HTTP through a typed client / server util.
- **Vitest + RTL for logic-bearing components, plain Vitest for non-rendering logic** (dev-side — RTL if it renders, a `*.test.ts` on the function if it doesn't; query by role/label first; assert schema errors on `issues[].path`/`code`, never the message), to the ≥ 80% branch floor in Test code rules; E2E / user journeys and async-RSC rendering belong to the `qa-ui-<stack>` peer (`qa-ui-dotnet` by default).

## Mobile code rules

All three stacks:

- **Platform conventions first.** Native navigation, native controls, system text styles. An app never
  imitates the other platform or the web. Design facts come from `design/ui-ux-pro-max`
  (`--stack react-native | swiftui | jetpack-compose`).
- **The UI thread never blocks** — no disk, network, database or heavy compute on the main thread (or
  the RN JS thread). A frame budget is a correctness rule.
- **Lifecycle is part of the requirement.** Work a screen starts is cancelled when the screen goes;
  returning to the foreground revalidates instead of showing stale data; Android process death restores
  state; nothing assumes the app stays foregrounded mid-write.
- **Every data region has loading / loaded / failed states, plus stale and offline** — failure scoped to
  the response-dependent subtree, one persistent user-dismissed error banner inside the safe area,
  offline told apart from a server error, every request inside a timeout budget.
- **Secrets never ship in the binary or bundle** — `EXPO_PUBLIC_*`, `Info.plist`, `BuildConfig` and
  resources are public. Tokens live only in Keychain / Keystore-backed storage; nothing sensitive in
  logs, `UserDefaults`, `SharedPreferences` or `AsyncStorage`.
- **TLS only.** An ATS or cleartext exception carries a recorded reason. Deep links, push payloads and
  intents are untrusted input, validated before they route.
- **Permissions are asked in context, at the moment of use, after a pre-prompt; the denied path is a
  working screen.**
- **Accessible by default** — every interactive element labelled, touch targets ≥ 44 pt / 48 dp, text
  scales with the system setting and is never locked, Reduce Motion honoured, no state by colour alone.
- **Every interactive element and list container carries the stack's test id** — `testID` (RN),
  `accessibilityIdentifier` (iOS), `Modifier.testTag` with `testTagsAsResourceId` or `android:id`
  (Android) — PascalCase dot-separated and static, **never the accessibility label**.
- **Store rules are code rules** — privacy manifest and Required Reason APIs, in-app account deletion,
  permission declarations, target API level. `mobile/_shared/store-compliance` owns them.
- Constructor / initializer injection only; no service locator; no static mutable state; async all the
  way — never block on a result.
- **Dev-side tests** for the logic the agent writes (Swift Testing · JUnit + fakes · Jest + RNTL), to
  the ≥ 80% floor in Test code rules — branches, or lines on Swift, where Xcode reports no branches;
  device journeys and E2E belong to the `qa-mobile-<stack>` peer.
- Never up-level a project's toolchain, SDK or deployment target as a side effect of other work.

Per stack:

- **React Native:** Expo is the framework — Expo Router, development builds, CNG; native changes go in
  config plugins, never hand edits to generated `ios/` / `android/`. New Architecture only. Text only
  inside `<Text>`. Unbounded lists are virtualized (FlashList / Legend List). Animation runs on the UI
  thread (Reanimated), transform/opacity only. Server state lives in TanStack Query, never in a client
  store.
- **iOS (Swift):** Swift 6 mode with Approachable Concurrency for new modules — `@MainActor` default in
  app/UI modules, `nonisolated` in packages, `@concurrent` for CPU work; no `@unchecked Sendable` or
  `nonisolated(unsafe)` without a written justification; no force unwrap outside tests. SwiftUI first,
  UIKit where the codebase is UIKit. `@Observable` over `ObservableObject` on iOS 17+. `os.Logger` only.
- **Android (Kotlin):** Compose first. One `uiState: StateFlow` per screen ViewModel, collected with
  `collectAsStateWithLifecycle`; no ViewModel-to-UI events. Structured concurrency — no `GlobalScope`,
  dispatchers injected. No `!!` outside tests. KSP, never kapt. Room / DataStore over raw SQLite /
  `SharedPreferences`. R8 full mode and a Baseline Profile in release builds.

## Desktop code rules

Both platforms:

- **Platform conventions first.** The app looks and behaves like its OS: native menus, title bar, controls, system fonts and the OS's standard shortcuts. It is never a web page in a window and never imitates the other OS. Design facts come from `design/ui-ux-pro-max` (`--stack swiftui | winui | wpf`).
- **Keyboard-first.** Every command is reachable from the keyboard, focus order is complete and visible, and standard shortcuts are kept. On macOS every command lives in the menu bar in the standard order, with unavailable items disabled, never hidden. On Windows commands carry access keys and accelerators.
- **Windows are resizable, restore their size and position, and survive monitor and DPI changes.** Several windows on the same data share one source of truth, never a copy per window.
- **The UI thread never blocks**: no disk, network, database or heavy compute on the main actor or the dispatcher thread. Results return to it through the platform's mechanism (`@MainActor`, `DispatcherQueue.TryEnqueue`).
- **Lifecycle is part of the requirement.** Work a window starts is cancelled when it closes. Wake from sleep, a network change and window reactivation trigger a revalidate. Quitting with unsaved work asks first, and relaunch restores state.
- **Every data region has loading / loaded / failed states, plus stale and offline.** A failure is scoped to the response-dependent subtree. It raises one persistent banner inside the window content (an inline banner on macOS, an `InfoBar` on WinUI) that only the user dismisses. A background failure never raises a modal alert.
- **Least privilege.** Ship sandboxed: App Sandbox on macOS, packaged MSIX with minimal capabilities on Windows. Never require admin or root. Every entitlement and capability carries a recorded reason.
- **Secrets never ship in the binary, `Info.plist`, `appsettings.json` or plain files.** Tokens live only in the Keychain, `PasswordVault` or DPAPI. Nothing sensitive goes in logs, `UserDefaults` or settings storage.
- **Permissions** (macOS TCC, Windows privacy consent) are asked at the moment of use. The denied path is a working screen that links to the system settings page.
- **Only signed, verified updates.** On macOS: Developer ID + notarization + a Sparkle EdDSA feed, or the Mac App Store. On Windows: the Store, or MSIX / Artifact-Signed binaries with a signed feed. An update never restarts the app over unsaved work.
- **Embedded web content is locked down** (`WKWebView`, WebView2): a navigation allowlist, no devtools in release, and every bridge message validated as untrusted input. So are URL schemes, file activation and IPC messages.
- **Accessible by default.** Every interactive element is labelled (`accessibilityLabel`, `AutomationProperties.Name`). Increase Contrast / High Contrast, Reduce Motion / animation effects and Reduce Transparency are honoured. Text scales wherever the platform offers it, and no state is shown by colour alone.
- **Every interactive element and list container carries the platform's test id**: `accessibilityIdentifier` (macOS) or `AutomationProperties.AutomationId` (Windows). Ids are PascalCase dot-separated and static, **never the accessibility label**.
- Constructor / initializer injection only; no service locator; no static mutable state; async all the way, never blocking on a result.
- **Dev-side tests** cover the logic the agent writes: Swift Testing; NUnit for view models and services, and the MSTest WinUI Unit Test App only for code that needs XAML types (D8); GoogleTest for the C++/WinRT lane (012 D16). The floor is ≥ 80% of branches in Test code rules, or lines on Swift. Desktop E2E belongs to the `qa-desktop-<lang>` peer.
- Never up-level a toolchain, SDK, TFM, deployment target or Windows App SDK major as a side effect of other work.

Per platform:

- **macOS (Swift):**
  - Swift 6 mode and the concurrency rules of § Mobile code rules (iOS).
  - SwiftUI first; AppKit where the codebase is AppKit.
  - Settings live in a `Settings` scene. Commands read focused state through `@FocusedValue`. Open windows with `openWindow`.
  - File access goes only through open/save panels and security-scoped bookmarks, with start/stop balanced. Full Disk Access is never assumed.
  - Login items and helpers use `SMAppService`; IPC uses XPC.
  - Developer ID builds use Hardened Runtime and are notarized and stapled. Mac App Store builds have no self-updater and no licence keys.
  - A universal binary is a decision tied to the deployment target.
  - Use `os.Logger` only.
- **Windows (C#):**
  - New apps use WinUI on Windows App SDK 2.x; WPF and WinForms codebases stay what they are.
  - MVVM with CommunityToolkit.Mvvm source generators. DI through `Microsoft.Extensions.Hosting` or constructor wiring, never a locator.
  - Use `x:Bind` over `{Binding}`.
  - Packaged MSIX by default.
  - Single instancing through `AppInstance`, never a hand-rolled mutex. Use the Windows App SDK pickers.
  - Experimental-channel APIs never ship.
  - Lists are virtualized.
  - Structured logging through `ILogger`.
- **Windows (C++/WinRT):**
  - Hold a WinRT object as its projected value type and a COM interface or implementation type in `winrt::com_ptr`; create implementation types with `winrt::make` / `make_self`; no raw `new`/`delete`.
  - A coroutine or handler that touches `this` after a suspension holds `get_strong()` (or `get_weak()`, promoted before use), taken before the first suspension point; coroutine parameters are passed by value.
  - Return to the UI thread by awaiting the dispatcher queue (`wil::resume_foreground` or `winrt::resume_foreground`); never block on an async operation there.
  - Expected failures are return values; `winrt::hresult_error` is caught once at the boundary and mapped to the failed state.
  - Warnings are errors (`/W4 /WX /permissive-`).
  - Tests are GoogleTest over a XAML-free core library; the floor is 80% of lines, or of branches where `llvm-cov` reports them.

  Verified against learn.microsoft.com on 2026-11-15 (012 W4, D16).

## Backend code rules

- One pattern per problem — flag stacking (e.g. Repository + Unit-of-Work + Specification + Mediator + Decorator on one CRUD slice) as a smell in reviews, per the global Pattern-application rule.
- Constructor injection (or closures, in idiomatic TS) — never a service locator; no static/module-level mutable state; async all the way (never block on a `Task`/`Promise`, never `.Result`/`.Wait()`/`.then().catch()` chains for new code).
- Read 2–3 existing representative files before writing any new one; match the project's conventions (DI container, folder layout, naming) over a skill's defaults.
- **Instrument as you build, on a telemetry base that lands first.** A plan's foundation wires the OpenTelemetry SDK, structured logging and a local Grafana stack (`deploy/local/`); every task that adds an entry point, an outbound call, a background job or a business event adds its own logs at the decision points, a span around the operation and a metric per business event, and names them in its `As built` note. No task starts the stack to look for them: a signal is proven where a test asserts it, and is otherwise reported as unverified.
- Every public API gets a contract test before integration tests — coordinate with the matching `qa-api-<stack>` peer for **that** layer; a `be-*` agent produces the implementation only.
- **A `be-*` agent owns the unit tests for the logic it writes** (Step 3, the stack's `unit-testing` skill), field validation and the unknown id included, since no API suite repeats them, to the ≥ 80% branch floor in Test code rules: in-process, no HTTP, no container, no real DB. The fence is the process boundary — a `WebApplicationFactory` / `@SpringBootTest` / supertest / Testcontainer moves the test into the `qa-api-<stack>` peer's lane. In Go the fence is what is under test, not the API called: a handler through the real router with `httptest.NewRecorder`, or an outbound client against `httptest.NewServer`, is a unit test, and a test on a real Postgres behind `//go:build integration` stays with `be-go` because no Go QA lane exists (the `qa-api-dotnet` peer drives the running service). A unit test **never** stands in for a real-DB integration test, and an in-memory provider (EF `UseInMemoryDatabase`, H2, SQLite-for-Postgres, `mockDeep<PrismaClient>()`) is a false-negative machine, not a substitute.
- **Money is never a float.** Where the language has no decimal type (Go), an amount is `int64` minor units in a project-owned `Money` type with checked arithmetic and the currency carrying the scale, and a rate, price or quantity is `shopspring/decimal`; both are stored as `BIGINT` and `NUMERIC` and sent as an integer or a string, never a JSON number decoded into `any`.

## Repository map

Each top-level folder owns a domain, is **stack-first and domain-encapsulated** (a folder's skills are loaded only by its own agents), and ships as one or more marketplace plugins (27 in all, seven frozen). **Bundle within a category, depend across categories:** sharing inside `qa-*`, `fe-*`, `mobile-*`, `desktop-*`, `be-*` or `ai-*` is bundled, and anything several categories use lives in one plugin they declare in `dependencies` (`engineering`, `design`, `tooling`). Every `qa-*`, `fe-*`, `mobile-*`, `desktop-*`, `be-*`, `ai-*`, `devops` and `product` plugin depends on `engineering`; `ai-*` also on `tooling`; `fe-*`, `mobile-*` and `desktop-*` also on `design`. `product` is enabled per project and nothing depends on it: a stack file that hands off to a `product` skill or command names the plugin and stops when it is off. Full per-skill detail is in [`docs/skills-catalog.md`](docs/skills-catalog.md).

| Folder | Domain | Plugin(s) |
|---|---|---|
| `qa/` | Test automation + manual test design, reporting, CI/CD, security scanning | `qa-dotnet` (`qa-java` and `qa-typescript` frozen) |
| `frontend/blazor/`, `frontend/react/` | Frontend dev stacks (+ `frontend/_shared/product-analytics`, `design/`, `auth/auth0-*`) | `fe-react` (`fe-blazor` frozen) |
| `desktop/` | Desktop client dev stacks — macOS (Swift / SwiftUI, AppKit), Windows (WinUI / C#, WPF, WinForms, C++/WinRT) + the shared distribution / security / observability layer (+ `design/`, `auth/auth0-{macos,windows}`); desktop E2E lives in the `qa-*` plugins | `desktop-macos` · `desktop-windows` |
| `mobile/` | Mobile dev stacks — React Native (Expo), iOS (Swift), Android (Kotlin + KMP) + the shared store-compliance / security / release / observability / in-app-purchases layer (+ `design/`, `auth/auth0-{react-native,ios,android}`) | `mobile-react-native` · `mobile-ios` · `mobile-android` |
| `design/` | Stack-agnostic aesthetic-craft layer | `design` (a dependency of `fe-*` and `mobile-*`) |
| `backend/` | Design-pattern + persistence dev stacks; Go services (`backend/go/`); the sandboxed Python upload worker (`backend/python/`); Rust services and crates (`backend/rust/`) | `be-dotnet` · `be-go` (`be-java`, `be-node`, `be-python` and `be-rust` frozen) |
| `observability/` | OpenTelemetry → Grafana telemetry | bundled within the category into `be-dotnet` · `be-go` and the frozen `be-java` · `be-node` · `be-rust` |
| `data/` | Database engineering (8 engines) | `data` |
| `devops/` | Platform/delivery + infra-security | `devops` |
| `security/` | Offensive (pentest + purple-team + cloud-pentest: AWS/Azure/GCP) and defensive/governance lanes (incl. cloud incident response + BCDR) | `penetration-testing` · `security-governance` |
| `product/` | Planning, documentation, requirements and business analysis — enabled per project | `product` |
| `training-data/` | LLM/VLM training-data engineering | `training-data` |
| `tooling/` | Agent-drivable surfaces over a project — capability contract → MCP server / CLI (TypeScript, Python, .NET lanes) | `tooling` |
| `ai-development/` | AI engineering — agent loops and AI libraries on the Anthropic SDKs; `claude-api` and `mcp-builder` load by path | `ai-typescript` · `ai-python` |
| `engineering/` | Language-agnostic developer-workflow spine + audit lanes | `engineering` (a dependency of `qa-*`, `fe-*`, `mobile-*`, `desktop-*`, `be-*`, `devops` and `product`) |

**Under construction — ignore, do not upload to the remote:** `auth/cognito-{blazor,react}`, `communication/`.

