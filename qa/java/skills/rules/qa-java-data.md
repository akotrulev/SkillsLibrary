---
paths:
  - "**/src/{test,integrationTest,testFixtures}/java/**/{builders,mothers,db,probes,seeders}/**/*.java"
  - "**/src/{main,test}/java/**/{factory,factories}/**/*.java"
  - "**/src/{test,integrationTest,testFixtures}/java/**/*{Builder,Mother,Probe,Seeder}.java"
---

<!-- qa-java rules v3 (2026-12-26): test data and DB verification. Installed by /qa-java:rules; fit the paths above to the project. -->

# Test data and database verification standards

Severity tags as in `qa-java.md`; the codebase wins.

- **The API is the evidence.** A test reads or seeds the database only for what no API shows or sets, and only when the project's rule file names that case. *major*

## Data a test uses

- Read-only reference data is curated, named in the test, never modified; assert a row came back before asserting on rows. *blocker for no guard*
- A setup step may first delete a leftover, by API or seeder. *minor*
- Teardown deletes on pass; on fail it keeps the data and logs the ids. *major*

## Builders

- One builder per aggregate; every field has a valid, fixed default. Randomness only on seeded id-like fields no test asserts. *major*
- `.build()` returns the real type, is pure and idempotent, throws no checked exception, copies collections. *minor*
- An ObjectMother returns a builder unless no test varies the object. No persistence in a builder, no reflection library. *minor*

## Seeders and probes

- Seeders write, probes read, the system under test acts; one job per class, its `DataSource` or client by constructor. *major*
- SQL binds named parameters only: no concatenation, `String.join` for `IN` or runtime-built `WHERE`. *blocker*
- A probe maps named columns (no `SELECT *`) to a record; `EXISTS` for booleans, `COUNT(*)` as `Long`; `timestamptz` as `Instant` / `OffsetDateTime`. *major*
- No destructive SQL outside the cleanup, no `Flyway.clean()`, no `@Sql` for per-test data. *major*
- An eventually consistent row is polled with Awaitility on the probe. *major*
- No `@Transactional` rollback on a test that calls the app over HTTP. *major*
- Log the probe name and ids, never bound values or a JDBC URL. *blocker*

## Testcontainers

- A pinned tag; one container per JVM or class, never per method; no H2 beside it. *major*
- Connection via `@DynamicPropertySource`; schema from migrations, never `ddl-auto=create`. *major*
