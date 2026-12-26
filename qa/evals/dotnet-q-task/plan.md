# 007 — Cancel an order: plan

**Spec:** `docs/specs/007-cancel-an-order-design.md`
**Status:** C1 is built: the route answers `501` with type `not-implemented`. Next: Q1.

## Tasks

### Q1 — Acceptance tests for cancelling an order

**Stack:** `qa`
**Deliverable:** `tests/ApiTests/Tests/OrderCancellationTests.cs` holds the acceptance tests of the cancellation.
**Depends on:** C1
**Gate: own tests** — the test project builds and lists its tests; none is run.

### B1 — Cancelling an order

**Stack:** `be`
**Deliverable:** `POST /orders/{id}/cancellation` does what AC1–AC4 say.
**Depends on:** Q1
**Gate: own tests** — the tests of Q1 and B1's own unit tests.

- Replace the `501` stub of `src/OrdersApi/Program.cs`.

## Close-out — every task

Add a dated `**As built:**` note to your task, with what differs from the plan. Change nothing in another task but what it
must know from you.
