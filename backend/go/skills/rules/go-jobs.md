---
paths:
  - "**/*worker*.go"
  - "**/*job*.go"
  - "**/jobs/**/*.go"
---

<!-- be-go rules v1 (2026-12-17): background work. Installed by /be-go:rules; edit the paths above to where this project keeps its loops, workers, relays and consumers. -->

# Background jobs and consumers

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- Every loop has one owner: a worker the lifecycle service starts in its `errgroup` and stops on its own context, never a bare `go` in a handler or an `init`. *major*
- The loop honours its stopping context, and its whole body sits inside `recover`: one failed or panicking run never ends the loop, and the failure handler cannot panic. An error caused by the stopping signal is not logged as a failure. *blocker*
- Workers run on a context cancelled only after the servers are down; the errgroup's own context is only the "something failed" signal. *major*
- A job that changes state runs once per cluster in a multi-instance service: a Postgres advisory lock held on one dedicated connection (released on stop, and the connection closed if the unlock fails), or a lease row where PgBouncer pools by transaction, which does not support session-level advisory locks. *major*
- A lease is not a mutex: a run can outlive it, so the lease's TTL exceeds the run, the holder renews while it runs, and writes stay safe under overlap (a version column or a conditional update). A conflict fails the run visibly. *major*
- Each item is idempotent: a rerun or a redelivered message changes nothing twice (a processed-key table or a natural-key guard). Delivery is at least once, so consumers deduplicate on the event id. *blocker for money or an outbound side effect; major otherwise*
- Each item runs in its own transaction (`InTx`); a connection or transaction is never reused after a failed statement. *major*
- Nothing is kept in memory between runs; state lives in the store. *major*
- Retries are bounded, backed off and jittered, and classify the failure first; a poison item is parked, not retried forever. *major*
- The interval is clamped between a minimum and a maximum, and the first run waits a random share of the interval, so zero or a negative value cannot spin the loop and replicas started together do not poll together. A `Ticker` is stopped. *minor*
- A ticker drops ticks for a slow run, so a run is never overlapped by itself; a `time.Sleep` never paces a loop. *major*
- Each run records its start, end and the items done, skipped and failed. A condition that needs attention is a metric with an alert plus one `Warn`, not an `Error` per item. *major*
- A best-effort side effect (a notification) never rolls back the state it announces. *major*
- Unit tests drive the loop through its exported `Run`, in a `synctest` bubble that covers each tick, the first-run wait, the clamp, a held lock, a lock error, a failing and a panicking run, and a signal-stopped run; the task, the lock and the jitter are values a test replaces. A job test never reaches the unexported run method and never starts the lifecycle service. *major*
