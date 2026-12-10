---
paths:
  - "**/*{job,jobs,worker,workers,consumer,consumers,scheduler,scheduled,tasks}.rs"
  - "**/{jobs,workers,consumers,schedulers,scheduled,tasks,background}/**/*.rs"
---

<!-- be-rust rules v2 (2026-12-10): background work. Installed by /be-rust:rules; edit the paths above to where this project keeps its spawned loops, scheduled jobs and message consumers. -->

# Background jobs and consumers

Severity tags as in the core Rust rules. The codebase wins where it consistently does otherwise.

- Scheduled work runs on the project's one scheduler or job runner (`tokio_cron_scheduler`, a shared interval loop); a bare `tokio::spawn` loop only for a connection- or event-driven consumer. *major*
- A loop selects on its `CancellationToken` and stops cleanly; its body cannot panic the loop away (a `JoinSet` restarts it, or the body catches the error); the failure handler cannot fail. *blocker*
- A job that changes state runs once per cluster with several replicas: a Postgres advisory lock or a lease row, released on stop and on error. *major*
- A lease is not a mutex: a run can outlive it, so writes stay safe under overlap (version column, conditional update) and a conflict fails the run visibly. *major*
- Each item is idempotent: a rerun or redelivered message changes nothing twice (processed-key table or natural-key guard). *blocker for money or outbound side effects, major otherwise*
- Each item gets its own transaction; a failed one is rolled back, never reused. *major*
- Nothing is kept in memory between runs; state lives in the store. *major*
- Retries are bounded and backed off, classify the failure first, and park a poison item rather than retry it forever. *major*
- Interval, batch size and limit values from config are clamped, so zero cannot spin the loop. *minor*
- Each run records start, end, items done, skipped and failed; a condition needing attention is a metric with an alert plus one `warn!`, not an `error!` per item. *major*
- A best-effort side effect (a notification) never rolls back the state it announces. *major*
- Unit tests call the run function directly with paused time covering the trigger instant, never the loop or the scheduler. *major*
