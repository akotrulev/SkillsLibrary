---
paths:
  - "**/*.rs"
---

<!-- be-rust rules v2 (2026-12-10): core. Installed by /be-rust:rules; edit to fit this project, re-run to compare with the plugin's copy. -->

# Rust / axum / tokio code standards

Applies to every Rust file you write or review. Tag = review severity: **blocker** ships a bug or breaks security, **major** design or correctness, **minor** style, **nit** taste. Persistence, HTTP API, jobs, contracts, test and Cargo rules load with their files; an inline `#[cfg(test)]` module matches no test glob, so Read `rust-tests.md` before writing one.

**The codebase wins** where it consistently does otherwise. Read `edition`, `rust-version` and `Cargo.lock`: no API newer than `rust-version` (`LazyLock` 1.80), and flag no 2021 crate for 2024-only forms.

## Simplicity

- Simplest thing that works. No trait with one implementer and no fake, no one-instantiation generic, no `*Service` → `*Repository` → sqlx forwarding, no builder under four optional fields. Abstractions are earned on the second real need; every added item has a consumer. *major, fix by inlining*
- A fix removes the cause, one failure mode per change, in the file's idiom; a workaround is labelled with an owner and removal condition. *major*
- `enum` + `match` before a trait; `Arc<dyn Trait>` only for open sets or an outbound fake. *major*
- Modules by feature; private by default; cut structure, never correctness. *minor*

## Ownership and types

- Borrow what is only read (`&str`, `&[T]`, not `&String`); own what is stored. *minor*
- A `.clone()` to quiet the borrow checker is a redesign signal. *major hot, else minor*
- No `Rc<RefCell<T>>` / `Arc<Mutex<T>>` where ownership or a channel would do, or for database-owned data. *major*
- Ids, quantities and money are newtypes built through a fallible `TryFrom` / `FromStr`; request DTOs are separate types. *major*
- Money is never `f64`: integer minor units, or `rust_decimal` with one rounding function with an explicit `RoundingStrategy`; parts sum to the whole. *blocker*
- A correctness input is required: missing is an error, never `unwrap_or_default()`. *major*
- No `_ =>` arm on an enum this crate owns; a growing public enum is `#[non_exhaustive]`. *major; minor if non_exhaustive*
- `let _ = guard;` drops it at once: bind `_guard`. No global mutable state; `LazyLock` for immutable data, not `lazy_static!` / `once_cell`. *major*

## Panics and errors

- No `unwrap()` outside tests; `expect("…")` only with the invariant stated; no input-derived `[i]`. *blocker in a request path, else major*
- `thiserror` enums, one variant per case the caller handles; `anyhow` only in `main`, never in a `pub` library signature. *major*
- One exhaustive `From<DomainError> for ApiError` → `application/problem+json` with an error code; no blanket `From<anyhow::Error>`. A 500 body never carries the source, logged once there. *major*
- No swallowed error: `let _ = fallible();`, a discarding `.ok()`, `if let Ok` with no `else`. *blocker*
- `.map_err(|_| …)` keeps the source; `Display` holds no secret. No `std::process::exit` in service code (telemetry would not flush). *major*

## Numbers and text

- Input-derived arithmetic uses `checked_*`; narrowing uses `try_from`, never `as`; no byte slicing of user text. *major*
- Calendar days use an explicit zone (`chrono-tz` / `jiff`), never the host's; a day is a half-open UTC range. *major*

## Async on tokio

- No `std::sync` guard alive at an `.await`; no `block_on` inside async code. *blocker*
- No blocking I/O, `thread::sleep` or CPU work over ~100 µs on a runtime thread: `spawn_blocking`. *major*
- Every spawned task has an owner (`JoinSet` / `TaskTracker`) and a `CancellationToken` path; a cancelled task is not logged as an error. *major*
- A channel fed from outside is bounded; a cache (`moka`) has capacity and TTL and is never the source of truth. *major*
- Every outbound call has a timeout; retries are bounded, backed off with jitter, idempotent only. *major*
- Every `select!` branch in a loop is cancel-safe; `biased;` states its starvation. *major*
- Shutdown via `with_graceful_shutdown`: stop accepting, drain, cancel tasks, flush telemetry, close the pool. *major*

## HTTP, config and state

- Handlers are transport: extract, convert, call, map the result; `now` and new ids are passed in. *major*
- `std::env::var` only in `config.rs`; secrets in `SecretString`; one `AppState` built in `main`. Config is shape-validated at startup, every invalid key reported. *major*
- Every router has a trace layer, timeout and body limit. Deny by default: a router-level auth layer; an exempt route says why. *blocker*
- Liveness checks the process, readiness the dependencies; test routes are off in prod. *major*
- axum 0.8 paths are `/{id}`; `/:id` silently matches nothing. *blocker*

## Logging, secrets and `unsafe`

- `tracing` events with fields, never `format!` messages or `println!`. *major*
- A new operation, outbound call or job gets `#[tracing::instrument(skip_all, fields(…))]` and decision events; a business event gets a metric. Futures use `.instrument(span)`, never `span.enter()` across `.await`. *major*
- Per-record ids are span fields, never metric attributes; a library never installs a subscriber; silent skips are counted. *major*
- No secret in code, a derived `Debug`, or a log or span field. *blocker*
- A request-supplied path is canonicalised and prefix-checked. No `unsafe` in application code; each block has `// SAFETY:`. *blocker*

## Performance

- No change called faster without a before/after release-build benchmark; no readability traded for <1% of a profile; no `FxHashMap` on attacker-controlled keys. *major*

## Lints and comments

- A lint exception is `#[expect(lint, reason = "…")]` on the item, never crate-wide `#![allow]`. *minor*
- No comments inside bodies except `// SAFETY:`; a `///` doc only where the name cannot carry a rule, never claiming an unenforced invariant. *minor; major when wrong*
