---
paths:
  - "**/*.java"
---

<!-- be-java rules v2 (2026-12-10): core. Installed by /be-java:rules; edit to fit this project, re-run to compare with the plugin's copy. -->

# Java / Spring Boot code standards

Apply to every Java file you write, edit or review. Severity: **blocker** ships a bug or breaks security, **major** is a design or correctness problem, **minor** is style, **nit** is preference. Persistence, API-contract, jobs, test and Spring-config rules have their own files.

**The codebase wins** where it consistently does otherwise. Detect the Java release and Spring Boot major first: never use a construct the version lacks (sealed types, record patterns, virtual threads need Java 21; virtual threads in Spring need Boot 3.2), never flag a down-level project for lacking one.

## Simplicity and fixes

- The simplest thing that meets the requirement. No interface with one implementer, forwarding layer, unset config knob or wrapper over what Spring gives you; every added member has a consumer. An abstraction is earned on the second real need. *major, fix by inlining*
- One pattern per problem; no handler/Specification/decorator stack on a CRUD slice. *major*
- The same `switch (mode)` repeated across services becomes a strategy bean selected by key. *major*
- A fix removes the cause, one failure mode per change, in the idiom already in the file: no hidden default, retry past a bug or catch that turns a failure into a value. A deliberate workaround is labelled, owned, measured and has a removal condition. *major*
- Cut structure, never correctness: validation, error handling, resource closing and tests stay. Package by feature; one top-level type per file. *minor*

## Dependency injection

- Constructor injection, dependencies `private final`; never `@Autowired` on a field or setter. *major*
- No static mutable state (`static final` constants are fine); singleton state is synchronised or the bean is stateless; an in-process cache is never the source of truth. *blocker*
- Configuration through a `@ConfigurationProperties` record, not scattered `@Value`. One `@Configuration` per module. *minor*
- A prototype bean reaches a singleton only through `ObjectProvider`. `@PostConstruct` work is fast and cannot fail startup on a transient error. *major*

## Transactions, events and shutdown

- `@Transactional` on service methods, never controllers; `readOnly = true` on pure reads. Propagation other than `REQUIRED` is written out. *major; minor for readOnly*
- Never call a `@Transactional` method through `this.`: the proxy is bypassed. Move it to another bean. *blocker*
- No HTTP, messaging or cache call inside a transaction. A state change and the event announcing it commit together (outbox), or the event goes out in `@TransactionalEventListener(phase = AFTER_COMMIT)` with retry; never save-then-publish with no recovery. *major*
- `InterruptedException` restores the flag (`Thread.currentThread().interrupt()`) or rethrows, before any broad catch, and is never logged as a failure. *blocker*
- No `Thread.sleep` or busy-wait; no `new Thread(…)` or hand-rolled executor, use a managed `Executor` or virtual threads. `@Async` returns `CompletableFuture<?>` and handles its error. *major*
- A `ThreadLocal` set in a request is removed in `finally`. *major*

## Types and values

- Records for value-shaped data; sealed types and a pattern `switch` for a closed set, not an `instanceof` chain. *minor; major for the chain*
- `Optional` is a return type only; no `null` return where `Optional` or a sealed result fits; `Objects.requireNonNull` on external input. *major*
- A value that changes the result is a required input, never a default; unknown is not zero. *major*
- Money is `BigDecimal` with an explicit scale or integer minor units, never `double`/`float`; rounded once by one helper with an explicit `RoundingMode`, and split parts sum to the whole. *blocker for float money, major otherwise*
- A calendar day is computed with an explicit `ZoneId` and queried as a half-open UTC range. *major*
- `Instant.now()`, `UUID.randomUUID()` and randomness are injected (`Clock`, an id port); no `if (env == "test")`. *major*

## Logging, errors and telemetry

- SLF4J placeholders, never concatenation, `String.format`, `System.out` or `printStackTrace()`; the exception is the last argument, logged once where handled. Log ids and counts, not entities. *major*
- Catch specific exceptions; no `catch (Exception e)` that swallows; a rethrow keeps the cause. *major*
- New behaviour (entry point, outbound call, job, business event) ships instrumented: a log per decision point, a span where auto-instrumentation misses, a metric per business event with low-cardinality labels, every silent skip counted. `MeterRegistry` is injected; correlate by trace id. *major*
- No secret or personal data in a log, span attribute or metric label; no secret or hard-coded URL in code. *blocker; major for a URL*

## Architecture

- Domain classes carry no Spring annotations. Controllers call application services, never `EntityManager` or a repository. Application code depends on ports it owns. *major*
- A module reaches another only through its public API package: no import of its `internal` package, no `@ManyToOne` to its entities, no join into its schema. *major*

## Comments

- No comments inside method bodies (step markers, restated lines, commented-out code, `TODO`); extract and name the step. A comment never claims an invariant the code does not enforce. *minor; major when wrong*
- Javadoc only where the name cannot carry it: a business rule, a caller constraint, a deliberate deviation, a `@throws` contract. *nit*
- `@SuppressWarnings` states its reason; IDE and archetype headers are removed. *minor*
