---
paths:
  - "apps/api/**/*.{test,spec}.ts"
  - "**/{server,backend}/**/*.{test,spec}.ts"
  - "**/*.{controller,service,guard,interceptor,resolver,repository}.{test,spec}.ts"
---

<!-- be-node rules v3 (2026-12-10): tests. Installed by /be-node:rules; edit the paths above to where this project keeps its backend tests. -->

# Node backend test standards (Vitest)

Severity tags as in core `node.md`; the codebase wins where it consistently does otherwise.

- A unit test calls the function or uses `new`: no DI container, `app.init()` or `listen()`. Supertest, a booted app, a container or a live dependency is an integration test, under its own include pattern. *major*
- No query, migration or transaction is unit-tested with a mock (`mockDeep<PrismaClient>()`, SQLite for Postgres): a real engine, integration lane. *major*
- `describe` names the unit; `it('should <outcome> when <condition>')`. *minor*
- One logical assertion per test, expecting one value, never "this or that". *major*
- No `try`/`catch` in a test (`await expect(p).rejects.toThrow(Type)`), no `if`/`for` around assertions (`it.each`), no `setTimeout` waiting (`await vi.advanceTimersByTimeAsync`); await every promise. *major*
- Inject clock, ids, randomness, config and outbound ports instead of `vi.mock`. Never mock a type you don't own (`fetch`, `PrismaClient`, an SDK), the module under test or its methods. *major*
- No `any` or `as unknown as` to force a fake; narrow the interface. *major*
- Test both branches of every `Result`; a Zod test asserts `issues[].path` and `code`, not the message. *major*
- No snapshot as sole assertion, logger assertion or framework test. *minor*
- A test imports only what its module exports: no cast into private state, no `toHaveBeenCalledWith` on a collaborator it owns (a call that is the contract, e.g. a message published, may be); extract the class. *major*
- Pair `vi.useFakeTimers()` with `vi.useRealTimers()`; no `it.skip` without a linked issue; no locale-dependent formatting or unseeded randomness. *minor*
- Test data with four or more fields comes from a builder or factory. *minor*
- Every new test is seen red once by breaking the line it guards; a bug fix ships a test that fails without it. *major*
- New code ships with unit tests covering at least 80% of the branches it wrote, 90% for money, authorization and deletion (`vitest --coverage`); only an asserting test counts, no `/* v8 ignore */` over behaviour, an unreachable branch is deleted. *major*
