---
paths:
  - "**/*.prisma"
  - "**/prisma/**"
  - "**/drizzle/**"
  - "**/drizzle.config.ts"
  - "**/*.{repository,entity}.ts"
  - "**/{persistence,repositories}/**/*.ts"
---

<!-- be-node rules v2 (2026-12-10): persistence. Installed by /be-node:rules; edit the paths above to where this project keeps its schema, migrations and data access. -->

# Node persistence standards (Prisma / Drizzle / TypeORM)

Severity tags as in the core be-node rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- One ORM per project: Prisma by default, Drizzle where SQL composability matters; no new project on TypeORM. *major*
- Schema and migrations live in source control, one change each. `migrate dev` runs on a laptop only, `migrate deploy` (or `drizzle-kit`) from the pipeline; the app never migrates at startup. Each migration runs against the previous release's code: add nullable or defaulted, drop a release later. *major*
- Columns are snake_case (`@map`), money is `BigInt` minor units or `Decimal` with explicit precision, timestamps `timestamptz`. *minor*
- One client per process; never a new client or a `$disconnect()` per request. Never two ORMs, or Prisma and a raw `pg` pool, sharing connections. *major*
- `select` what the read needs and `take` on every collection query, with cursor paging; no `include` three levels deep. A paged `orderBy` ends in a unique key; aggregates run in SQL, not over fetched rows. *major*
- Row ownership is in the repository query, defined once, before filter, sort and paging; another caller's row is a 404 or an empty page, proven by a second-caller test. *blocker*
- A multi-step write runs in `$transaction`; no `findFirst`-then-update outside one. *major*
- An aggregate with concurrent writers carries a `version` column, updated with `updateMany` where the version matches (`@VersionColumn` in TypeORM). *major*
- A unique violation is matched by constraint name (Prisma `P2002` `meta.target`, pg `23505` `constraint`) and mapped to a re-read or 409; other `PrismaClientKnownRequestError` codes are never swallowed. *major*
- Convert a `BigInt` before `JSON.stringify`. *major*
- No 1:1 `find`/`save`/`delete` repository over Prisma. *major*
- Raw SQL is a tagged template (`$queryRaw`, Drizzle `sql`) with bound parameters, never concatenated into `$queryRawUnsafe`. *blocker*
- Every DB call is traced (Prisma tracing or `instrumentation-pg`). *minor*
