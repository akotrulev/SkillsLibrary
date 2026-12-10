---
paths:
  - "**/*.{job,jobs,worker,processor,consumer,scheduler,cron}.ts"
  - "**/{jobs,workers,processors,consumers,schedulers,queues}/**/*.ts"
---

<!-- be-node rules v2 (2026-12-10): background work. Installed by /be-node:rules; edit the paths above to where this project keeps its scheduled jobs, queue workers and message consumers. -->

# Background jobs and consumers

Severity tags as in core `node.md`; the codebase wins where it consistently does otherwise.

- Scheduled work runs on the project's one scheduler or queue (`@nestjs/schedule`, BullMQ); a hand-rolled `setInterval` loop only for a connection-driven host. *major*
- The run honours its `AbortSignal`, never blocks the event loop, and its whole body sits inside error handling: one failed run never stops the schedule, and the failure handler cannot throw. *blocker*
- A job that changes state runs once per cluster: a distributed lock (Redis `SET NX PX`, advisory lock), released on stop and on fault. *major*
- A lock is not a mutex: a run can outlive it, so writes stay safe under overlap (version column, conditional update) and a conflict fails the run visibly. *major*
- Each item is idempotent: a rerun or redelivered message changes nothing twice (processed-key table or natural-key guard). *blocker for money or outbound side effects, major otherwise*
- Nothing is kept in memory between runs; state lives in the store. *major*
- Retries are bounded, backed off and classify the failure first; a poison item goes to a dead-letter queue, not an endless retry. *major*
- Intervals, batch sizes and concurrency from config are clamped, so zero or negative cannot spin the loop. *minor*
- Each run records start, end, items done, skipped and failed; a condition needing attention is an alerting metric plus one `warn`, not an `error` per item. *major*
- A best-effort side effect (a notification) never rolls back the state it announces. *major*
- Unit tests call the handler directly with an injected clock covering the trigger instant; never the scheduler or the queue. *major*
