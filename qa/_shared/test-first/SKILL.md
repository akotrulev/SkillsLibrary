---
name: test-first
description: Use when a plan's Q task writes acceptance tests before the implementation, against the contract and its 501 stubs. Triggers "write the acceptance tests first". Not for unit tests (unit-testing).
disable-model-invocation: true
---

# QA — Test-First Acceptance Tests (Shared)

Cross-stack. In a test-first plan the contract tasks commit the schema, the DTOs and **stubs**, and the `Q` task — yours — writes the acceptance tests against them before a line of the implementation exists. The tests specify the **agreement**, not the code; the implementation tasks then turn them green and may not touch them.

The `qa-api-{stack}`, `qa-ui-{stack}` and `qa-mobile-{stack}` agents load this skill when the invoking prompt is a `Q` task. The stack skills do the authoring (`api-models`, `api-client-writer`, `api-test-author/*`, `ui-test-author/*`, the screen-object skills); this skill owns **what the tests are bound to, how they are traced, and what red means**.

## When

A plan's `Q` task writes acceptance tests before the implementation exists. **Not** for tests of built code — the agents' own modes (greenfield, brownfield fix, brownfield extend) cover that — and **not** for unit tests, which the `be`, `fe` and `mobile` agents write with the stack's testing skills.

## Inputs

The feature spec the plan builds (`docs/specs/<NNN>-<feature>-design.md`, named in the plan's header) is the basis; its `## Acceptance criteria` (`AC1…ACn`) that state a rule or an access decision are what the tests prove (*What gets a test*).

- **API:** the OpenAPI asset the contract task generated from the stubs, taken in through `qa/_shared/api-spec-assets` (INGEST on first pass); the endpoint blocks in the spec's `## API surface`, each with the `Acceptance:` line naming the `AC<k>` it proves; the project's validation catalog, `docs/specs/validation-catalog.md`, which that section cites.
- **Journeys:** the journeys in the spec's `## Experience` (`### Journeys`) with their `Acceptance:` lines, each screen's `Test ids:` line under `### Screens`, and the route's entry in `### Rendering plan`.
- **A plan built from a story backlog** instead: the ACs of its stories (`US<n> AC<k>`) take the spec's place, and the endpoint and journey blocks come from wherever that plan names them.
- Read the plan's `Q` task for its deliverable: which endpoints or journeys, which ACs, which folder.

## Where the tests live

In the repo the plan runs in, beside the code they specify — the service's `tests/` folder, or `e2e/` for a journey that needs several deployables. Never in a separate QA repo: the coverage floor and the read-only rule both depend on one worktree.

## What gets a test

Sort the task's criteria before writing anything.

| The criterion states | Its proof |
|---|---|
| A rule with an outcome on this surface: a limit, a fee, a due date, a state change, a refusal that changes nothing | An acceptance test; the variants of one rule are rows of one test |
| Whose data, or a named permission | An acceptance test |
| Who may call the route at all | The **route walk**: one test per kind of caller sends a request to every path and verb of the OpenAPI document and asserts that no route answered that should have refused. The first API `Q` task writes it; each later one adds its routes' lines to the policy file beside it |
| Only a field's own rule (required, length, format, bounds), or the `404` for an unknown id | A unit test in the implementation task: no test here. Where that task's bullets do not name one, write the criterion into its prompt block beside your filter |

No test is written for a create, get or update that only echoes what was sent, a changed field, page size or sort order. A task left with no criterion to test writes none and says so.

## Trace

Every test carries the criterion it proves, `<spec> AC<k>`, in the stack's tag form: `SPEC<NNN>-AC<k>`, the spec's number and the criterion (`SPEC006-AC2` for `docs/specs/006-booking-cancellation-design.md` AC2). From a story backlog the tag is `US<n>-AC<k>`.

| Stack | Tag |
|---|---|
| NUnit | `[Category("SPEC006-AC2")]` |
| JUnit / TestNG | `@Tag("SPEC006-AC2")` / `groups = "SPEC006-AC2"` |
| Playwright | `{ tag: '@SPEC006-AC2' }` |
| Anything else | the `describe` / class title |

A test bound to a test-plan scenario carries its `TP-` id beside the criterion, in the same form.

Every AC that states a rule or an access decision with an outcome on this surface has a test. The report lists each AC without one: a field-only AC with the unit test that proves it, any other with the reason.

## Bind to the contract

- Use the **generated client and DTOs**, the **agreed test ids** (the spec's `Test ids:` lines) and the **documented error slugs** (`docs/specs/validation-catalog.md`). Never the service's code, which does not exist yet.
- Expected values come from the contract and the ACs — never from what the stub returns.
- Assert the **behaviour the contract promises** (`201` and the fee the rule sets; `409` with `quantity-cap` and the stock unchanged), so that the same test passes unchanged when the implementation lands.

## Red for the right reason

A test is red on the stub's `501` `application/problem+json` `not-implemented` — in Arrange or in Act, since a setup call that reaches a stub is also the right reason — or, for a journey, on the screen's placeholder. A test that would **pass** against a stub asserts nothing: fix it. The one exception is the route walk: the contract task puts the authorization on its stubs, so the walk may be green from the start, and a route it reports open is a stub without its authorization. A test red on a `404`, a compile error or a wrong URL has a wiring defect.

**In a plan you do not run the tests.** The implementation task before yours is mid-edit in the same working tree, so the service or the app cannot be started and a run says nothing. The task's `Gate: own tests` builds your test project by its own path and lists its tests (`dotnet build <project> --no-dependencies`, then `dotnet test <project> --no-build --list-tests`; Playwright's `--list`; or the runner's equivalent), and the report records the count listed. Your implementation task gives the tests their first run: it sees them red on the stub and turns them green. So check the wiring by reading before you stop: every call goes through the generated client, every locator is an agreed test id. A wiring defect you could not see is repaired by that task; what a test asserts is never changed.

## Data

Set up through the public API or an existing test hook, never the database. A setup call that reaches a stub is red for the right reason, and the report says so.

## Hand-over

The report lists, per implementation task, its **own-tests filter** — the test classes or files per resource group or journey. The `Q` task writes each filter into the prompt block of the implementation task below it, so that task's `Gate: own tests` runs those tests (the plan's close-out step 3).

## Never

- **Assert `501`** or the `not-implemented` slug. It is the red reason, not the expectation; a test that expects it goes green on the stub and red on the implementation.
- **Weaken an assertion** so it passes early.
- **Skip or ignore a test** until its endpoint lands.
- Edit a test an earlier `Q` task wrote; a test believed wrong is a dated `D<n>` in the plan, and it stays red until the gate resolves it with the user.
- Reach into the service's source, its database or its internals.

The house test rules still hold: one expected value per assertion, no `OR`, no `try`/`catch` in a test body, failures that name the field and carry the body.
