---
paths:
  - "**/{__main__,main,worker,runner,consumer,consumers,jobs}.py"
  - "**/{jobs,consumers,worker}/**/*.py"
---

<!-- be-python rules v1 (2026-12-10): job loop and shutdown. Installed by /be-python:rules; edit the paths above to where this project keeps its job loop and consumers. -->

# Worker loop and job standards

Severity tags as in the core Python rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- The loop body sits entirely inside error handling: one failed job never stops the loop, and the failure handler cannot raise. *blocker*
- SIGTERM stops intake, then the current job finishes or is abandoned cleanly and its directory removed. `asyncio.CancelledError` is re-raised, never swallowed or logged as a failure. *major*
- Each job is idempotent: a redelivered or rerun job changes nothing twice (a processed-key check or a deterministic output name). *blocker for outbound side effects, major otherwise*
- Nothing is kept in memory between jobs except the loaded model session; state lives in the store or the job directory. *major*
- Retries are bounded, backed off and classify the failure first: a customer's bad file is `Rejected` and never retried; a poison job is parked, not retried forever. *major*
- Intervals, batch sizes and limits read from `Settings` are clamped, so zero or negative cannot spin the loop. *minor*
- Each job records start, end, size and verdict. A condition needing attention is a metric with an alert plus one warning, not an error log per job. *major*
- A best-effort side effect (a notification) never rolls back the result it announces. *major*
- Unit tests call the one-job function directly with a fake `Clock`, never the loop or a signal handler. *major*
