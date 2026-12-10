---
paths:
  - "**/*Entity.java"
  - "**/*Repository.java"
  - "**/*Dao.java"
  - "**/{entity,entities,persistence}/**/*.java"
  - "**/db/migration/**"
---

<!-- be-java rules v2 (2026-12-10): persistence. Installed by /be-java:rules; edit the paths above to where this project keeps its entities and repositories. -->

# Java persistence standards (JPA / Hibernate / Spring Data / Flyway)

Severity tags as in the core Java rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

- Flyway or Liquibase owns the schema, applied by the pipeline, never at startup in production; a change is a new migration, never an edit to an applied one. Each migration runs against the previous release's code (add nullable or defaulted, drop a release later). *blocker*
- Indexes and constraints come from migrations, not Hibernate annotations; columns are snake_case with explicit names. *minor*
- `@Enumerated(EnumType.STRING)`, always. *major*
- Entities: no Lombok `@Data`; `equals`/`hashCode` not based on a generated id; a protected no-args constructor plus a factory method; collections exposed unmodifiable. *major*
- Associations: no global `FetchType.EAGER`, no `cascade = ALL` on `@ManyToOne`, both sides of a bidirectional association kept in step, `@ManyToMany` with an explicit `@JoinTable`. *major*
- Fetch per query with `@EntityGraph` or a join fetch; use a DTO projection for read-only views; never paginate over a fetch-joined collection. Aggregates run in SQL, not over loaded entities. *major*
- A `Pageable` sort feeding paging ends in a unique key, or pages overlap. *major*
- A unique violation is caught as `DataIntegrityViolationException` and mapped by constraint name (re-read or 409), never a bare catch. *major*
- `@Version` on an aggregate with concurrent writers; never swallow `OptimisticLockingFailureException`. *major*
- One repository per aggregate. No Spring Data interface or hand-written repository that only mirrors `JpaRepository`. *major*
- A bulk change is a `@Modifying` query or JDBC batch, not a load-every-entity loop. *minor*
- SQL takes bound parameters only, never string concatenation. *blocker*
