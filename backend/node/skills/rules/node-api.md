---
paths:
  - "**/*.{controller,routes,router,guard,filter}.ts"
  - "**/{controllers,routes,routers,handlers}/**/*.ts"
---

<!-- be-node rules v2 (2026-12-10): HTTP API. Installed by /be-node:rules; edit the paths above to where this project defines its routes and controllers. -->

# HTTP API standards

Severity tags as in the core Node rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- A controller or route handler is transport only; logic moves down to a service. *major*
- Deny by default: a global guard (`APP_GUARD`) or app-level auth middleware; a public route opts out by name; authorization is a named policy, never role branching in a handler. *blocker*
- Input is parsed at the boundary; blank strings are trimmed once and are not "absent", every range or lookback is bounded at both ends. *major*
- Errors come from one exception filter or error middleware as `application/problem+json` with a stable error code and the trace id; no `err.message` or stack reaches the caller. *major*
- Status codes are honest and consistent: one code per meaning across routes, no 200 with an error payload, no 500 for bad input. *major*
- Collections page with a maximum size and a unique sort key; caller-chosen filters and sorts are on an allow-list the store indexes. *major*
- Exports and bulk reads have a row ceiling and say when they truncate; an empty selector never widens to "everything"; CSV cells are guarded against formula injection. *major*
- A write clients may retry is idempotent (idempotency key or natural-key guard). *major*
- Long work is queued, never run inside the request. *major*
- Liveness checks only the process; readiness checks dependencies (`@nestjs/terminus` or equivalent), so an outage fails readiness and never restarts the pod. Both anonymous, and nothing else is but metrics and discovery. *major*
- Test-only or fault-injection routes are off in production config and still authorized. *blocker*
- The contract is documented with OpenAPI. *minor*
