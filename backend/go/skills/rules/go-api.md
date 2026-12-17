---
paths:
  - "**/*handler*.go"
  - "**/httpapi/**/*.go"
  - "**/*middleware*.go"
---

<!-- be-go rules v1 (2026-12-17): HTTP API. Installed by /be-go:rules; edit the paths above to where this project keeps its handlers, router and middleware. -->

# Go HTTP API standards

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

## Handlers and input

- A handler is transport only: it converts the request to domain types through their constructors, calls a service and maps the result. It never calls pgx or a sqlc `Queries` and never writes an error response itself. *major*
- Handlers implement the generated `StrictServerInterface`, so a handler that drifts from the contract does not compile; an operation added to the contract stays closed until someone writes it. No embedded "unimplemented" struct. *major*
- A generated, sqlc or domain row type is never a request body or a response. *major*
- Every body is read through `http.MaxBytesReader` (the `MaxBody` decorator on the protected group); an oversized body is `413`. *major*
- Input is validated at the boundary: blank strings trimmed once and not "absent", every range or lookback bounded at both ends, and the field errors joined into one `400` that lists every field. Whether unknown fields are refused is stated per contract; the generated binder ignores them. *major*
- A decision takes `now time.Time` and the new id as parameters: the handler reads the clock and the id source once and passes them in. *minor*

## Errors and status codes

- Every failure leaves through one `ErrorMapper` as RFC 9457 `application/problem+json`, with a stable `type` slug and the trace id as `traceId`. Clients branch on the slug, never on `title` or `detail`. *major*
- Every hook of the generated server is set to the mapper (the generated defaults write `text/plain`): the strict handler's request and response error functions, the router's parameter error function, `NotFound`, `MethodNotAllowed`, the recoverer and the token validator's error handler. *major*
- An error the mapper does not know is a `500` with no `detail`; its cause is logged once, in the mapper. A new domain error is a new case, never a generic fallback. No `err.Error()`, SQL text or stack trace reaches the caller. *major; blocker for a secret*
- Status codes are honest and consistent: one code per meaning across endpoints, no `200` with an error payload, no `500` for bad input. A stubbed operation answers `501` with the `not-implemented` slug and names its task. *major*

## Authentication and authorization

- Deny by default, twice: the authentication middleware runs on the route group (no valid token is a `401` before any handler), and one strict middleware looks each `operationID` up in a table of permission constants, so an operation missing from the table is a `403`. Every route outside the group (health, discovery) is listed and anonymous on purpose. *blocker*
- The token validator checks the issuer (exact), the audience and an RS256 allow-list, with a cached key set fetched through a client that has a timeout. *blocker*
- Authorization is a permission constant checked in one place, never a claim comparison inside a handler. Permission names are constants. *major*
- Row ownership is enforced in the query the service runs, defined once, before filtering, sorting or paging; another caller's row is a `404` or an empty page, and a test proves a second caller cannot read the first one's rows. *blocker*
- Service-to-service tokens come from `clientcredentials.Config`, whose client fetches, caches and refreshes the token. *minor*
- A test-only or fault-injection endpoint is off in production configuration and still authorized. *blocker*

## Collections, writes and long work

- A collection endpoint pages with a maximum size and a unique sort key (keyset ending in the id); a caller-chosen filter or sort is on an allow-list the store indexes. *major*
- An export or bulk read has a row ceiling and says when it truncates; an empty selector never widens to "everything"; a CSV cell is guarded against formula injection. *major*
- A write clients may retry is idempotent: an idempotency key or a natural-key guard, with a unique violation mapped to `409` or to the existing result. *major; blocker for a write that moves money*
- Long work is queued, never run inside the request. A goroutine started for it has an owner (`go.md`). *major*

## Server, middleware and health

- `http.Server` sets `ReadHeaderTimeout`, `ReadTimeout`, `WriteTimeout` and `IdleTimeout`: zero is no limit. `BaseContext` stays unset, because the signal context as the base cancels every in-flight request when shutdown starts. *major*
- Middleware order is trace, recover, auth, limits: the tracing handler wraps the whole router, the route middleware goes first in `Use`, and no middleware writes an access-log line per request. The recoverer re-panics `http.ErrAbortHandler` and sends any other panic through the mapper. *major*
- `net/http/pprof` is never served by the public server. Importing it registers its handlers on `http.DefaultServeMux`, so the public server never uses the default mux (`http.ListenAndServe(addr, nil)`); the profiles get a second `http.Server` on its own mux, bound to loopback and never put in a `Service` or an `Ingress`. *blocker*
- `/health/live` checks the process only; `/health/ready` checks the dependencies (the pool's `Ping`), so an outage fails readiness and never restarts the pod. Both are anonymous. *major*
- `main` calls `run(ctx, getenv, stdout) error`, so start-up is testable. *minor*
- The contract is `api/openapi.yaml`, documented and generated from, never hand-copied into code. *minor*
