---
paths:
  - "**/{handlers,routes,http,web,api}/**/*.rs"
  - "**/{handlers,routes,router,http,api}.rs"
---

<!-- be-rust rules v2 (2026-12-10): HTTP API. Installed by /be-rust:rules; edit the paths above to where this project keeps its axum handlers and routers. -->

# HTTP API standards (axum)

Severity tags as in the core Rust rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. Router layers, timeouts, deny-by-default and health checks are in `rust.md`.

- Row ownership is in the query the handler's module runs, before filter, sort and page; another caller's row is a 404 or an empty page, and a second-caller test shows it. *blocker*
- Input is parsed at the boundary into domain types; blank strings are trimmed once and are not "absent", every range or lookback is bounded at both ends. *major*
- Errors leave through one `IntoResponse` for the error enum as `application/problem+json`, with a stable error code and the trace id; no `Display` of an internal error or a backtrace reaches the caller. *major*
- Status codes are honest and consistent: one code per meaning across routes, no 200 with an error payload, no 500 for bad input. *major*
- Collections page with a maximum size and a unique sort key; caller-chosen filters and sorts come from a closed `enum` the store indexes. *major*
- Exports and bulk reads have a row ceiling and say when they truncate; an empty selector never widens to "everything"; CSV cells are guarded against formula injection. *major*
- A write clients may retry is idempotent (idempotency key or natural-key guard, the unique violation mapped to the existing result or 409). *major*
- Long work is queued, never run inside the request. *major*
