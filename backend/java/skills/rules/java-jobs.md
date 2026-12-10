---
paths:
  - "**/*{Job,Worker,Consumer,Listener,Scheduler,Task}.java"
  - "**/{jobs,workers,consumers,listeners,schedulers,tasks}/**/*.java"
---

<!-- be-java rules v2 (2026-12-10): background work. Installed by /be-java:rules; edit the paths above to where this project keeps its scheduled jobs, lifecycle beans and message consumers. -->

# Background jobs and consumers

Severity tags as in the core Java rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- Scheduled work runs on the project's one scheduler or job base; a raw `SmartLifecycle` or thread only for a connection- or event-driven host. *major*
- A run honours interruption and shutdown, never blocks the scheduler thread, and its whole body sits inside error handling; one failed run never cancels later ones (an uncaught exception ends a fixed-rate `@Scheduled` task) and the failure handler cannot throw. *blocker*
- A job that changes state runs once per cluster in a multi-instance service: a lock (ShedLock or the project's), released on stop and on fault. *major*
- A lock is not a mutex: a run can outlive it, so writes stay safe under overlap (`@Version`, conditional update) and a conflict fails the run visibly. *major*
- Each item is idempotent: a rerun or redelivered message changes nothing twice (processed-key table or natural-key guard). *blocker for money or outbound side effects, major otherwise*
- Each item gets its own transaction, started through another bean; a persistence context is never reused after a failed flush. *major*
- Nothing is kept in memory between runs; state lives in the store. *major*
- Retries are bounded, backed off and classify the failure first; a poison message goes to a dead-letter destination, not retried forever. *major*
- Intervals, batch sizes and limits from properties are range-checked, so zero or negative cannot spin the loop. *minor*
- Each run records start, end, items done, skipped and failed; a condition needing attention is a metric with an alert plus one `warn`, not an `error` per item. *major*
- A best-effort side effect (a notification) never rolls back the state it announces. *major*
- Unit tests call the run method directly with a fixed `Clock`; never the scheduler or the listener container. *major*
