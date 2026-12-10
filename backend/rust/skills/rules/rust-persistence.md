---
paths:
  - "**/migrations/**"
  - "**/{store,db,repo,repository,persistence,queries}.rs"
  - "**/{store,db,repo,repository,persistence,queries}/**/*.rs"
  - "**/sqlx.toml"
---

<!-- be-rust rules v2 (2026-12-10): persistence. Installed by /be-rust:rules; edit the paths above to where this project keeps its queries and migrations. -->

# Rust persistence standards (sqlx; diesel / sea-orm if the repo has them)

Severity tags as in the core Rust rules. The codebase wins where it consistently does otherwise.

- Values go only through binds (`$1`, `push_bind`). No `format!` into SQL (`AssertSqlSafe` only around static fragments); a client-chosen column or sort comes from a closed `enum`. *blocker*
- Migrations are forward-only: a fix is a new migration, never an edit to an applied one, and works with the previous release's code (expand/contract). *blocker*
- `query!` / `query_as!` for static SQL; `.sqlx/` committed, `prepare --check` in CI. *minor; major if stale*
- No `SELECT *` in `query_as!`; `"col!"` / `"col?"` overrides only from real knowledge, never an `Option` added to compile. *major*
- A multi-statement write runs in one transaction with its `commit()` on the success path; inner functions take `&mut PgConnection`. *major; minor for the parameter*
- No transaction open across an outbound call or long computation. *major*
- No connection or transaction in `AppState`; no pool in a `static`. The pool is sized to the server's budget across replicas and has `acquire_timeout`. *major; minor for sizing*
- Optimistic concurrency: a version column; `rows_affected() == 0` is a conflict error, not a refusal. *major*
- A write plus an event that must not be lost is an outbox row in its transaction; a best-effort one publishes after commit. *major*
- A unique violation maps by constraint name (`sqlx::Error::Database`, `constraint()`) to a conflict, never by text. *major*
- No query in a loop over rows: load children with `= ANY($1)`, bulk insert with `UNNEST` or `COPY`. *major*
- Keyset pagination for what a client scrolls, with a unique tiebreaker; aggregates in SQL. *minor*
- Money is `BIGINT` minor units or `NUMERIC`; timestamps `timestamptz`. *major*
- One migration runner, run by the pipeline or a job, never `migrate!` at startup; each module crate owns its schema, no foreign key into another's. One persistence crate per service. *major*
