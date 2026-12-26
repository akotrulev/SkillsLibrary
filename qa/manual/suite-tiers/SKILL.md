---
name: suite-tiers
description: Use when deciding which automated tests run on a PR, on merge and nightly (smoke, critical, regression). Triggers "what goes in the smoke suite". Not for pipeline YAML (ci-pipelines).
disable-model-invocation: true
---

# QA — Suite tiers (smoke · critical · regression)

Every automated test in an API, UI, mobile or desktop suite belongs to **exactly one tier**. The tier decides when the test runs and what a red result stops. A test gets its tier when it is written, from its priority, and changes tier only by the rules below.

## The three tiers

| Tier | Holds | Runs | Budget per suite project | A red result |
|---|---|---|---|---|
| **smoke** | The main flow of each journey whose failure stops the business: money moves, an entitlement is granted or removed, irreversible data is written, or everyone must pass through it (sign-up, sign-in). One test per such journey | Every PR · after every deploy to a test environment | 10 tests and 5 minutes of wall clock | Blocks the merge; a failed deploy is rolled back or fixed before any other work |
| **critical** | Every other P1 test: the main flow of each remaining journey, each exception the business must survive (a declined payment, then a retry), each rule or figure that moves money, an entitlement or irreversible data | Every merge to the default branch, together with smoke | 20 minutes of wall clock on the suite's shards | Fixed or reverted before the next merge |
| **regression** | Everything else: P2 and P3 | Nightly, together with smoke and critical: the whole suite | The night | A row on the project's tracked list with an owner, removed when a nightly run is green for it |

P1, P2 and P3 are the priorities `qa/manual/test-case-writer` defines (Procedure, step 9); a backlog row carries the same priority (`qa/manual/e2e-backlog-writer`). A budget a project has recorded for itself wins over the numbers above.

## Procedure — placing a test

1. **Read its priority** from its test case or its backlog row. A test with neither is `regression` until it is ranked. Done when the priority is cited.
2. **P2 or P3 → `regression`.** Done.
3. **P1 → check smoke membership**: it is the main flow of a journey in the smoke row above, and that journey has no smoke test yet. Otherwise it is `critical`. Done when the journey and its flow are named.
4. **Check the smoke budget.** Count the suite's smoke tests and read the tier's last run time. Within both limits, the test is `smoke`. Over either, compare by backlog score: the lowest-scored smoke test moves to `critical`, which may be the new one. Done when the suite is inside its budget and the move is named in the report.
5. **Tag the test** with its one tier, and its area, in the stack's spelling. .NET (NUnit): `[Category("smoke")]`, `[Category("critical")]` or `[Category("regression")]`, lower case, beside the area category. Done when the test lists under its tier's filter and under no other tier's.

## Rules

- **Smoke is a budget.** It answers "can the business run on this build" in five minutes, so a test enters only by displacing a less valuable one once the budget is full. Importance alone places a test in `critical`.
- **A smoke test is one main flow**: preconditions seeded through the API, the flow walked once, the business effect asserted. Alternate and exception flows are `critical` or `regression` tests of their own.
- **A rule's branches are tested below the UI.** A decision table or a formula runs at the API (or as a unit test the developer owns), one parameterized test, in the tier its priority gives. A UI test per branch is a finding: one UI test per flow.
- **The route walk is `critical`.** It is the one test of who may call each route, and an open route is a P1 defect.
- **A field's own validation, paging, sorting and one screen's rendering have no tier**: they are not automated here (`CLAUDE.md`, "Test code rules"). An existing test of one is tagged `regression` and reported as a candidate to delete.
- **A lane runs more than its tier while the time is free.** A suite that finishes whole in under 5 minutes (most API suites) runs whole on every PR; its tier filter is switched on the day it passes that. The tags are written from the first test either way.
- **A quarantined smoke or critical test leaves its journey unprotected.** Quarantine follows `qa/reporting/<stack>/skills/flaky-test-quarantine`; the journey then goes on the tracked list as a P1 gap the same day, above every regression row.
- **An existing suite with no tiers** is tagged in one pass: tests of ranked journeys by the procedure above, every other test `regression`. No test stays untagged.
- **Specialty categories are not tiers**: `visual`, `lighthouse`, `grid`, a performance category and `Flaky` keep their own lanes (`qa/cicd/ci-conventions`), and a test carrying one also carries its tier.

## Lanes

| Lane | Trigger | Tier filter |
|---|---|---|
| PR | Every pull request | `smoke` |
| Merge | Every push to the default branch | `smoke` and `critical` |
| Nightly | The schedule | None: every tier, plus the specialty lanes |
| Post-deploy | A deploy to a test environment finished | `smoke`, against that environment; the deploy pipeline's owner wires it |

Production is checked by read-only probes (`qa/<stack>/skills/production-uptime-checks`), never by smoke tests, which create data. The pipeline that implements the lanes is `qa-cicd-<stack>`'s, per `qa/cicd/ci-conventions`.
