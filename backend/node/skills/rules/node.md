---
paths:
  - "apps/api/**/*.ts"
  - "**/{server,backend}/**/*.ts"
  - "**/*.{controller,service,module,guard,interceptor,resolver}.ts"
---

<!-- be-node rules v2 (2026-12-10): core. Installed by /be-node:rules; the paths above are where this project keeps its backend TypeScript, so add its backend packages; re-run to compare with the plugin's copy. -->

# Node / TypeScript backend code standards

Apply to every backend TypeScript file you write, edit or review. Severity: **blocker** ships a bug or breaks security, **major** design or correctness, **minor** style, **nit** preference. Persistence, HTTP API, contracts, jobs, tests and config have their own files.

**The codebase wins** where it consistently does otherwise. Detect the Node major (`engines`, `.nvmrc`, lockfile) and the framework (NestJS, Express, Fastify, bare) first. Node 24 is primary, 22 maintenance; Node 20 is past end of life: flag it, never target it.

## Simplicity

- The simplest thing that meets the requirement. No interface with one implementer, forwarding layer, unset config knob or one-instantiation generic; every member has a consumer. *major, fix by inlining*
- One pattern per problem; repository + service + mapper + mediator on one CRUD slice is stacking. CQRS only where reads and writes differ. *major*
- A decorator has one concern, not `withLoggingRetryCaching`; a stateless one-method class is a function. *major*
- A fix removes the cause, one failure mode per change, in the file's idiom: no hidden default, retry past a bug, loosened schema or `catch` that turns a failure into a value. A deliberate workaround is labelled, owned, measured, with a removal condition. *major*
- Cut structure, never correctness: validation, error handling, cancellation and tests stay.

## Types

- No `any`, `as any`, `as unknown as X`, or `!` to quiet the compiler; take `unknown` and narrow, and narrow indexed access. *major*
- A closed set is a discriminated union; its `switch` ends in `const _exhaustive: never = x`, no fallback `default`. *major*
- No `enum`, `namespace`, `Function` or `Object` type: use a string-literal union or `as const`. *minor*
- Ids crossing a boundary are branded types. *minor*
- No nullable boolean; `T | null` or a `Result`, never an Optional-style wrapper. *minor*
- Money is integer minor units or a decimal library, never a float `number`; it is rounded once, by one helper with an explicit rounding mode, and split parts sum to the whole. *blocker for float money, major otherwise*
- A value that changes the result is a required input, never an optional parameter or default; unknown is not zero. *major*
- A calendar day is computed with an explicit IANA zone (Temporal or the project's date library), queried as a half-open UTC range. *major*

## Errors and async

- An expected failure is a `Result<T, E>`; throw only for bugs, never both in one function. *major*
- No swallowing `catch`; narrow a caught `unknown` before `.message`. *major*
- `async`/`await`, no `.then()` chains *minor*; no `new Promise` around an API that already returns one, no `Promise<T> | T` signature. *major*
- No floating promise: await it or give it an error path. *major*
- Independent awaits run in `Promise.all` (`allSettled` if partial failure is fine). *major*
- Long-running work takes an `AbortSignal` and passes it to the outermost I/O call (`fetch`, driver, queue client). *major*
- Shutdown is handled (`SIGTERM`, `enableShutdownHooks()`): in-flight work drains, no unhandled rejection, and an `AbortError` while stopping is rethrown before any broad `catch`, never logged as a failure. *major*

## Boundaries, DI and state

- External input, and a third-party response body, is parsed with Zod (or equivalent) at the boundary, never `req.body as Dto` or `await res.json() as Foo`. *major*
- Config is read once via a Zod-validated `loadConfig()`; no `process.env` outside it. *major*
- Constructor injection or closures; no service locator (`container.resolve`) in business code. *major*
- No mutable module-level state (`let cache = new Map()`); an in-process cache is never the source of truth. *major*
- A request-scoped NestJS provider is never consumed by a singleton. *major*
- A state change and the event announcing it commit together (outbox), or the event is published after commit with retry, never save-then-publish without recovery. *major*
- ESM imports, no `require` in new code. *minor*

## Logging, telemetry and secrets

- One logger (pino), object first: `logger.info({ orderId }, 'order placed')`; no `console.log`, interpolation or `JSON.stringify`. An error is logged once, where handled, as `{ err }`; never `err.toString()`. *major*
- New behaviour (entry point, outbound call, job, business event) is instrumented as built: a log per decision point, a span where auto-instrumentation misses, and a low-cardinality business metric. Count every silent skip; correlate by trace id; the meter comes from the API's `MeterProvider`. *major*
- No secret or personal data in a log, span attribute or metric label, none in code; read secrets from the environment or a secret store. *blocker*

## Architecture

- A module reaches another only through its `index.ts`: no deep import, no join into its schema. *major*

## Comments

- No comments inside function bodies: no step markers, restatements, commented-out code or `TODO`; extract and name the step. A comment never claims an invariant the code does not enforce. *minor; major when wrong*
- TSDoc only where the name cannot carry it: a non-obvious rule, a caller constraint, a deliberate deviation, a contract. Error cases belong in the `Result` type. *nit*
- `@ts-expect-error` and `eslint-disable` state a reason (bare: *major*); scaffold comments are removed. *minor*
