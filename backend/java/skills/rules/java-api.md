---
paths:
  - "**/*{Controller,SecurityConfig}.java"
  - "**/{web,api,controller,controllers,rest,security}/**/*.java"
---

<!-- be-java rules v1 (2026-12-10): HTTP API. Installed by /be-java:rules; edit the paths above to where this project keeps its controllers and security configuration. -->

# HTTP API standards

Severity tags as in the core Java rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- A controller is transport only: it calls an application service and returns a record; an entity is never a request body or response. *major*
- Deny by default: `anyRequest().authenticated()` in the `SecurityFilterChain`; every `permitAll()` is health, metrics or discovery only. *blocker*
- Authorization is a named policy (`@PreAuthorize` on a service, permission names as constants), not role string checks in a controller. *major*
- Row ownership is enforced in the query the service runs, before filtering, sorting or paging; another caller's row is a 404 or an empty page, and a test proves a second caller cannot see the first one's rows. *blocker*
- Collection endpoints page with a maximum size and a unique sort key; caller-chosen filters and sorts are an allow-list the store indexes. Exports have a row ceiling, say when they truncate, and guard CSV cells against formula injection. *major*
- Input is bound to a `@Valid` type, strings trimmed once, every range bounded at both ends. *major*
- Errors are RFC 9457 `ProblemDetail` from one `@RestControllerAdvice`, with a stable error code and the trace id; no exception message or stack trace reaches the caller, one status per meaning. *major*
- A write clients may retry is idempotent (idempotency key or natural-key guard, a unique violation mapped to 409 or the existing result). Long work is queued, never run in the request. *major*
- Liveness (Actuator group) checks only the process, readiness checks dependencies, so an outage never restarts the pod. Test-only endpoints are off in production config. *major*
