# 021 — be-dotnet: samples that compile, and the performance, API and agent guidance it lacks — plan (2026-12-26)

**Goal:** Make `be-dotnet` produce correct, fast .NET code by default. After this plan:
- **Every C# sample the plugin shows compiles and obeys the plugin's own rules**, and a script fails when one does not.
- **The plugin teaches performance**: indexes that fit the query, caching, measuring before and after, pools and
  timeouts.
- **It covers the ordinary work of a service** it is silent on today: a new service, an API surface, background work,
  messaging, resilience, money, time zones, tenants.
- **The agent decides on facts** (volume, read/write ratio, latency, staleness), can read official documentation, says
  what it assumed and what it did not verify, and has an eval suite that shows whether the plugin helps.

**Status:** Landed 2026-12-26: S1, S2, S3, P1, P2, P3, A1, A2, A3, R1, R2, E1 and G1. Every C# sample of `be-dotnet` and its two telemetry skills is an
excerpt of code that compiles (`tools/dotnet-samples`, 471 tests), and `tools/dotnet-sample-check.py` fails when one is not. The plugin has five new
skills (`caching`, `performance`, `api`, `concurrency`, `money-and-time`), an index procedure, tenant and audit samples, an agent that decides on facts, a
read-only reviewer, an audit checklist that matches the rules, and an eval suite. All 64 rows of §1 are closed: 63 by a change, row 64 left out on purpose (D10). §5 passes on the tree merged with `master`.
**Two plans have the number 021:** this one and `021-fe-react-overhaul.md`. Both are cited by number in commits and files, so both keep it; cite them by file name.
**Unverified:**
- **Whether the plugin helps.** The eval suite has not run, so there are no scores, and nothing shows that its graders judge a real answer correctly (D7).
- **The two agents.** No session has loaded `be-dotnet` in its new form or `be-dotnet-reviewer`: neither routing, nor the start of the reviewer, nor the rules for unattended runs and for stopping was seen. No audit has run with the new checklist.
- **Other frameworks and engines.** The samples are compiled on .NET 10 only; what the text says about .NET 8, 9 and 11 was read. No kept test runs on SQL Server.
- **What no test runs:** a request through the pipeline of the `api` host (seen once, A1), a real Auth0 tenant, Cognito pool, Collector, Tempo, Prometheus or Loki, a message broker, Quartz, Hangfire, PgBouncer, and a container image without time zone data.
- Each As built note lists its own smaller items under **Unverified**.

**For the owner:** start the metered eval run, one case first (`backend/dotnet/evals/README.md`, "Run it"); push, update the plugin, restart, and run `/be-dotnet:rules` again in each project. What was left for later is §6.
**Evidence for §1:** the findings marked "run" were reproduced on 2026-12-26 with SDK 10.0.405, EF Core 10.0.16, Npgsql EF 10.0.4 and PostgreSQL 18; the others are readings of the files.

**Test design:** none. The plan serves no stories: it changes skill text, one agent, manifest entries and repo tools.
The checks are the sample project (§3), the repo's lint scripts and the sweep in §5.

**Documentation task:** none — this is the skills library, and the skill text is the documentation. `R2` updates the
catalog and `README.md` from the changed tree.

**Telemetry smoke:** none. No service is built.

---

## 1. What already exists, and what is missing

The numbers 1–44 are those of the gap list the user approved on 2026-12-26; 45–64 were found after it. "Task" is the
task that closes the row.

### 1.1 Code issues: samples that are wrong

| Need | Today | Gap | Task |
|---|---|---|---|
| 1. A PostgreSQL concurrency token that works | `database-code/SKILL.md:66,123` maps `xmin` to `byte[]` | **Blocker, run:** the model fails to build with `InvalidOperationException` | S1 |
| 2. A transaction that survives the retry policy | `:273` opens a transaction, `:329` enables retries | **Blocker, run:** EF refuses it outside `CreateExecutionStrategy().ExecuteAsync` | S1 |
| 3. Cognito rejects a token of another client | `cognito/SKILL.md:88` checks `client_id` against a list | **Blocker:** an empty list lets every client in | S3 |
| 4. A handler that stores the order | `pattern-writer/SKILL.md:121` | **Blocker:** `PlaceOrderHandler` never calls `SaveChangesAsync` | S2 |
| 5. The M2M handler resolves | `auth0/SKILL.md:180` | **Run:** `M2MAuthHandler` is never registered; the first call throws | S3 |
| 6. The telemetry sample compiles | `opentelemetry-dotnet/SKILL.md:75` | **Run:** `SetDbStatementForText` does not exist in 1.22 (CS1061) | S3 |
| 7. Decimals keep their digits | `database-code/SKILL.md:40` sets a global `(19,4)` | **Run:** 1.08765432 is read back as 1.0877 | S1 |
| 8. Retries only where a repeat is safe | `pattern-writer/SKILL.md:68` retries `PlaceAsync` | A timeout after the commit places the order twice | S2 |
| 9. Current APIs | `RecordException`, entity-level `HasCheckConstraint` | **Run:** both are obsolete (CS0618) | S1, S3 |
| 10. Sample indexes serve the sample queries | `database-code/SKILL.md:133` | **Run:** 9,819 buffers for one page against 23 with `(customer_id, placed_at DESC, id DESC)` | S1 |
| 11. Keyset paging that seeks | `:188` uses `a < x OR (a = x AND b < y)` | **Run:** 74,882 rows discarded, with either index; the row-value form reads 23 buffers | S1 |

### 1.2 Code issues: guidance that is absent

| Need | Today | Gap | Task |
|---|---|---|---|
| 12–14. Index guidance on the EF side | `data/postgresql/references/indexing.md` has it; be-dotnet never points there | No rule that a query needs a supporting index; composite, covering, filtered and unique indexes not shown in EF; no step that reads the SQL or the plan | P1 |
| 15. Ordered keys | `database-code` uses `Guid.NewGuid()` | The data plugin asks for UUIDv7; random keys scatter inserts | S1 |
| 16–17. Query shapes | One N+1 and one split-query sample, both misleading | Missing: `TagWith`, streaming, `COPY` / `SqlBulkCopy`, `IDbContextFactory`, query filters, raw SQL | S1, P1 |
| 18–21. Caching | No skill, rule, audit check or pointer to `data/_shared/caching-patterns` | Nothing on `HybridCache`, output caching, Redis, ETags; nor on keys, tenant in the key, lifetime, invalidation after commit, stampede | P2 |
| 22. Token caches | `auth0`, `cognito` M2M samples | Every caller refreshes at once when the token expires | S3 |
| 23–24. Measuring | "Tunes EF Core" is a claim with no procedure | No before and after number, no `dotnet-counters`, `dotnet-trace` or BenchmarkDotNet | P3 |
| 25–27. Runtime settings | None | Pool size against replica count, command timeouts, allocation, source-generated JSON and logging, container GC, compression, CA18xx rules | P3 |
| 28, 30. Concurrency | Rules D1–D14 in the checklist, no skill | No channels, `Parallel.ForEachAsync`, backpressure, shutdown order, deadlock retry, isolation level, optimistic or pessimistic choice | A2 |
| 29. Resilience samples | Named in rules and audit checks | No sample for outbox, lease, idempotency key, resilience handler or unique-violation mapping | A2 |
| 31. `ExecuteUpdate` limits | `database-code:290` | No warning that it bypasses the change tracker and the concurrency token | S1 |
| 32–33, 63. API surface | `dotnet-api.md` rules only | No sample for the exception handler, validation, paging, versioning, OpenAPI, health checks, rate limits, request size or CORS | A1 |
| 34. Closed by default | `auth0`, `cognito` | No fallback policy: an endpoint without an attribute is public | S3 |
| 35. Startup and supply checks | None | `ValidateOnBuild`, `ValidateScopes`, NuGet audit not taught | A1 |
| 57. A new service | None (`be-go` has `service-skeleton.md`) | "Start a service" has no recipe | A1 |
| 58. Messaging and scheduling | Outbox named, no consumer | No consumer recipe, no guide to choose a scheduler | A2 |
| 59, 62. Tenants and audit trail | None | No tenant filter, no row-level security pointer, no record of who changed what | A3 |
| 60. Money and time zones | A rule, no code | No amount type, rounding or business-day sample | A3 |
| 61. Secure coding | Auth only | Nothing on SSRF, path traversal, uploads, webhook signatures, personal data in logs, Data Protection keys | A1 |

### 1.3 Code issues: how the agent decides and works

Measured against Anthropic's published guidance for subagents, skills, prompting and plugin evals, read on
2026-12-26. **Already right:** the agent has a role with scope and boundaries, path-scoped rules, "Done when" gates,
a structured report, on-demand skills, size budgets, and a rule against over-engineering.

| Need | Today | Gap | Task |
|---|---|---|---|
| 36–37. Decisions on facts | "Decide" covers patterns only | Never asks volume, read/write ratio, latency or staleness; no guide for cache, queue, broker, raw SQL, result or exception, controllers or minimal APIs | R1 |
| 38. Text matches content | `marketplace.json` promises Saga, Outbox, CQRS | `pattern-guide` has 3 worked patterns, its checklist lists 15 | S2, R2 |
| 45. Evidence that the plugin helps | No eval covers be-dotnet | Broken samples shipped unnoticed; no comparison with a run without the plugin | E1 |
| 46. An independent review | Step 4 reviews in the context that wrote the code | The reviewer shares the author's assumptions | R1 |
| 47. Load only what the task needs | `Load` cells have few conditions; `be-go` and the template have a "Load by condition" block | Tokens and attention spent on unrelated text | R1 |
| 48. Look facts up | Tools have `WebSearch`, not `WebFetch`; `engineering/source-grounding` is never referenced; `engineering:debugging` is named, but the agent has no Skill tool | API and version claims come from memory | R1 |
| 49. A question nobody can answer | "One clarifying question… never a guess" | A subagent has no `AskUserQuestion`; no rule for a queued run | R1 |
| 50. Honest report | No `Unverified:`, `Assumed:` or `Decided:` line | The text asks for unverified items, the template has no place for them | R1 |
| 51. Shared systems are protected | `database-code:310` shows `dotnet ef database update` | No rule that it is for a local database only | S1, R1 |
| 52. A stop condition | None | A gate that stays red can be retried for ever, or weakened | R1 |
| 53. Worked examples | None for a decision or a report | Examples steer a model more than rules do | R1 |
| 54. Rules carry their reason | Many do not; `auth0` and `cognito` repeat theirs as "What NOT to do" lists | A reason lets the model apply a rule to a case the text does not name | S3, R1 |
| 55. Routing | The description names patterns, EF Core, auth | A caching, performance or API request may not reach the agent | R1 |
| 56. Priority between goals | None | Nothing says what gives way when speed, simplicity and safety conflict | R1 |

### 1.4 Data issues: facts that have aged

| Need | Today | Gap | Task |
|---|---|---|---|
| 39. Database spans | SqlClient is instrumented; the plugin defaults to PostgreSQL | Needs `Npgsql.OpenTelemetry` and `AddNpgsql()` | S3 |
| 40. Supported versions | ".NET 10 primary, 8/9 supported" in about 20 places; checklist A3 | 8 and 9 are out of support since 2026-11-10; 11 is the current STS | S2, S3, R2 |
| 41. MediatR's licence | Taught as the default | Commercial from v13, free under a revenue limit | S2 |
| 42. Test packages | `unit-testing` | Versions behind the current majors | S2 |

### 1.5 Logical conflicts

| Need | Today | Gap | Task |
|---|---|---|---|
| 43. Samples obey the rules | `pattern-guide:106,149`, `pattern-writer:43`, `database-code:79,83,352` | `DateTime.UtcNow`, `Guid.NewGuid()`, a service locator, missing cancellation tokens, unbounded lists, a fixed `"EUR"`, `IClock` beside `TimeProvider` | S1, S2 |
| 44. No checks by hand; logs through the Collector | `auth0:243`, `cognito:209`, `opentelemetry-dotnet:224`, `structured-logging-dotnet` step 8 and `:66` | Manual smoke steps; logs sent straight to Loki against checklist L6 | S3 |

64\. Feature flags, SignalR and gRPC are also absent. They are left out on purpose (D10).

---

## 2. What the plugin holds afterwards

| Skill (`name:`) | Folder under `backend/dotnet/skills/` | State |
|---|---|---|
| `patterns`, `patterns-apply`, `persistence`, `unit-testing`, `auth0`, `cognito` and the review and audit skills | as today; keep each current `name:` | corrected |
| `caching` | `caching/` | new, P2 |
| `performance` | `performance/` | new, P3 |
| `api` | `api/` + `references/service-skeleton.md`, `references/secure-coding.md` | new, A1 |
| `concurrency` | `concurrency/` + `references/outbox-and-messaging.md` | new, A2 |
| `money-and-time` | `money-and-time/` | new, A3 |

New rule file: `rules/dotnet-caching.md`. The existing ones take a line where §4 says so; `dotnet.md` has 278
characters left of its 6,000, so nothing is added there without cutting something else.

`data/_shared/*`, `data/postgresql`, `data/sqlserver` and `data/redis` ship inside every installed plugin (its
`source` is `./`). be-dotnet **points to them by path** for engine theory and shows only the .NET side.

---

## 3. The sample guard

The cause of §1.1 is that nobody compiled the samples. `S1` builds the guard and every later task uses it.

- **`tools/dotnet-samples/`**: one solution, `net10.0`, nullable enabled, warnings as errors, analyzers on, central
  package versions. `src/Samples/` has one folder per skill; `tests/Samples.Tests/` holds NUnit tests. It uses the
  settings of the plugin's own `rules/dotnet-lint.md`, so a sample that breaks a lint rule fails the build.
- **`tools/dotnet-sample-check.py`**: for every `csharp` fence in the scope, the text must be a contiguous excerpt of
  a file under `tools/dotnet-samples/src` or `tests`, ignoring common indentation. A counter-example is fenced
  `csharp bad` and skipped. No other exemption exists: a sample with an elision (`// ...`) is rewritten so that it is
  a real excerpt. `--file <path>` (repeatable) limits the run; without it the scope is `backend/dotnet/**/*.md`,
  `observability/opentelemetry-dotnet/**/*.md` and `observability/structured-logging-dotnet/**/*.md`. It prints
  `file:line` for each miss and exits 1. It has a small pytest file beside it, like `tools/test_skill_lint.py`.
- **Tests prove behaviour, not only compilation.** Unit tests cover the samples whose defect was behaviour (3, 4, 5, 8).
  Tests that need PostgreSQL carry `[Category("Database")]`, start their own container with Testcontainers and remove it.
- `bin/` and `obj/` under it go into `.gitignore`.

Commands used by the gates below:

```
CHECK   python3 tools/dotnet-sample-check.py --file <each file the task touched>
BUILD   dotnet build tools/dotnet-samples
UNIT    dotnet test tools/dotnet-samples --no-build --filter "TestCategory!=Database&FullyQualifiedName~<area>"
DB      dotnet test tools/dotnet-samples --no-build --filter "TestCategory=Database&FullyQualifiedName~<area>"
LINT    python3 tools/plugin-surface-check.py; python3 tools/skill-lint.py | tail -1;
        python3 tools/token-audit.py --violations-only | tail
```

LINT's baseline on 2026-12-26: `OK`, `0 findings`, and four violations, all outside be-dotnet (`qa-java`, `product`,
`fe-react`, `be-java`). A new line is yours.

---

## 4. What the text teaches

### 4.1 Persistence samples (S1)

- **Concurrency token.** PostgreSQL: `uint Version` with `.IsRowVersion()` (Npgsql maps it to `xmin`). SQL Server:
  `byte[]` with `.IsRowVersion()`. Show both, labelled by engine.
- **Transactions.** One `SaveChangesAsync` is already a transaction; say so first. For several, wrap the whole unit in
  `CreateExecutionStrategy().ExecuteAsync`, with a fresh context or a cleared tracker for each attempt, and say that the block may
  run twice, so it holds no email, HTTP call or publish.
- **Precision.** No global default. Each decimal property states its precision; a test over the model fails when one
  has none.
- **Ids and time.** `Guid.CreateVersion7(timeProvider.GetUtcNow())` or a database identity; `TimeProvider`, never
  `IClock` or `DateTime.UtcNow`.
- **Indexes in the sample configuration** follow the sample queries: `(customer_id, placed_at DESC, id DESC)` with
  `IsDescending(false, true, true)`.
- **Keyset paging** with the row-value form, `EF.Functions.LessThan(ValueTuple.Create(...), ValueTuple.Create(...))`,
  on PostgreSQL. SQL Server has no row values: show the form that seeks there and check its translation with
  `ToQueryString()`.
- **`ExecuteUpdate` / `ExecuteDelete`** bypass the change tracker, interceptors and the concurrency token: put the
  version in the `Where` and check the affected count.
- **Migrations.** `dotnet ef database update` is for a local database the session owns. A shared environment gets an
  idempotent script or a migration bundle, applied by its pipeline.

### 4.2 Patterns and version facts (S2)

- **Handlers are plain classes** injected directly (D1). Logging, validation and transactions are decorators on a
  small `ICommandHandler<TCommand, TResult>`, earned when the second cross-cutting concern arrives. A project already
  on MediatR keeps it, with one note on the licence from v13 (source: the vendor's announcement, D1).
- **`PlaceOrderHandler`** saves, takes a `CancellationToken`, a `TimeProvider` and the currency from its input.
- **The Decorator sample** is a read that is safe to repeat (a price lookup), and the text says why a write is not
  retried without an idempotency key (`concurrency`).
- **The Strategy sample** uses keyed services or an injected dictionary, not `IServiceProvider`.
- **`pattern-guide`** keeps worked patterns only for those with a recipe. Each other name in its coverage list gets
  one line, "when it is earned, and where it is taught", or leaves the list.
- **Versions:** .NET 10 LTS primary, .NET 11 STS supported. .NET 8 and 9 are out of support since 2026-11-10: match
  the project's framework, report it as a finding, never start new work on it, never raise it unasked (D2).
- **`unit-testing`**: current package majors, looked up on NuGet that day. The skill is 16,195 characters: every
  addition is paid for with a cut.

### 4.3 Auth and telemetry (S3)

- **Cognito:** the allowed client list is validated at startup and an empty one stops the service. Tests: an unknown
  client is rejected, a known one accepted, an empty list fails startup.
- **Both:** `FallbackPolicy` requires an authenticated user; public endpoints say `AllowAnonymous`. Settings are bound
  to validated options, not read from raw `IConfiguration`.
- **M2M:** the handler is registered; one refresh runs at a time and starts before expiry. A test with
  `FakeTimeProvider` and many callers counts one token request.
- **"What NOT to do"** becomes a positive rule with its reason, in the place where the rule already stands; a
  duplicate is deleted.
- **Telemetry:** `AddNpgsql()` for PostgreSQL, SqlClient instrumentation for SQL Server; `Activity.AddException`. The
  EF Core instrumentation package is still a beta: name the choice and do not record the same query twice. Logs go to
  the Collector over OTLP; the direct Loki sink is a labelled fallback.
- **Manual smoke steps are deleted.** What they looked at is asserted by a test, or reported as unverified.

### 4.4 Queries and indexes (P1)

In `database-code/SKILL.md` as a short procedure, with samples in `references/query-shapes.md`:

1. **State the access path** for each new query: filter columns, sort, expected rows, rows returned.
2. **Match an index to it**: equality columns, then the range or sort column, then the key as tie-breaker. EF forms:
   composite, `IsDescending`, `IncludeProperties`, `HasFilter`, `IsUnique`. Foreign keys that are filtered or cascaded
   on have one. An index no query needs is not added: each one slows writes.
3. **Read the SQL** with `ToQueryString()`, in a unit test when the shape is easy to break. It needs no connection and
   also catches a query EF cannot translate.
4. **Read the plan** when the table is large or the query is hot: `EXPLAIN (ANALYZE, BUFFERS)` on a local database
   with realistic volume. Use the measured example of §1.1 rows 10–11.
5. **Build it safely:** `CREATE INDEX CONCURRENTLY` in PostgreSQL runs outside a transaction; the migration says how.

Shapes with a sample: projection, split query and its consistency caveat, `TagWith`, `AsAsyncEnumerable`, bulk load
through `COPY` or `SqlBulkCopy`, `IDbContextFactory` for parallel or background work, named query filters,
`SqlQuery<T>` with parameters. Raw SQL is for a query EF expresses badly, not a second data layer. Theory: point to
`data/postgresql/references/indexing.md`, `data/sqlserver/references/indexing.md`, `data/_shared/slow-query-fixes`.
`rules/dotnet-persistence.md` gains: a new query names its supporting index; every list has a limit.

### 4.5 `caching` (P2)

- **First ask whether to cache at all**: the read is repeated, its cost is measured, and a stated staleness is
  acceptable. A slow query gets its index first.
- **Which layer:** `HybridCache` for data (D3); output caching for whole public responses; `ETag` / `If-None-Match`
  for a client that polls; `Cache-Control` for a CDN. Redis is the second level only when more than one replica runs.
- **Key:** built in one place; carries the tenant, and the user when the value depends on them, the culture where it
  matters and a version of the value's shape. A test proves two tenants never share an entry.
- **Lifetime:** every entry has one, chosen from the staleness the product accepts and written beside it.
- **Invalidation:** after the commit, never inside the transaction; by key or tag. State what other replicas see until
  their local copy expires; confirm it on the `HybridCache` page before writing it.
- **Never cached:** authorization decisions beyond a short stated time, a balance used to decide a write, secrets, an
  EF-tracked entity, a failed result.
- **Failure:** the service works with Redis down, slower. A hit and miss metric exists.
- **Tests:** one factory call for concurrent callers; a write is followed by the new value.

`rules/dotnet-caching.md` (≤ 2,500 characters) states these as rules; `rules/SKILL.md` step 5 gains its discovery
command (`HybridCache`, `IMemoryCache`, `IDistributedCache`, `AddOutputCache`, `IConnectionMultiplexer`).

### 4.6 `performance` (P3)

- **The procedure:** state the target (which operation, which percentile, which load) → measure → find the largest
  cost → change one thing → measure the same way → keep it only if the number improved. Exit: a before and after
  number, or "not measured" in the report.
- **Where to look, in order:** queries per request and their plans; calls that wait on each other without need;
  pool or thread-pool starvation (sync over async); payload size; allocation; CPU.
- **Tools:** traces and metrics the service already emits, `dotnet-counters`, `dotnet-trace`, `dotnet-gcdump`,
  BenchmarkDotNet for one method. `qa/dotnet/skills/benchmarks` owns benchmark projects and load tests: hand off.
- **Settings with a worked figure:** pool size × replicas stays below the server's connection limit with room for
  migrations and jobs; command timeout shorter than the request's; HTTP client timeouts; compression; server GC and
  container memory limits.
- **Code:** source-generated `JsonSerializerContext` and `LoggerMessage`, `FrozenDictionary` for fixed lookups,
  pooled buffers and `Span<T>` only on a measured hot path. A readable version wins without a measurement.
- **Lint:** `rules/dotnet-lint.md` gains the CA18xx rows worth an error, chosen by running them over the sample
  project; list the ones rejected and why in the `As built` note.

### 4.7 `api` (A1)

- **Service skeleton** (`references/service-skeleton.md`): a compiling host with modules registered by extension
  method, validated options, `ValidateOnBuild` and `ValidateScopes`, problem details, authentication closed by
  default, health checks (live and ready, separate), OpenTelemetry through the existing skill, graceful shutdown, and
  `NuGetAudit`. One project until a second is needed.
- **Surface:** controllers or minimal APIs by what the project has, minimal APIs for a new one; `IExceptionHandler`
  with one error shape; validation at the boundary, FluentValidation where it is already used, else the built-in
  validation of the project's framework version; keyset paging with a maximum size; versioning only when a second
  version exists; OpenAPI generated from the code; idempotency key on a create that must not repeat.
- **Limits:** rate limiter partitioned by user or client, request size, request timeout, explicit CORS origins.
- **Secure coding** (`references/secure-coding.md`), one compiled sample each: outbound URL allow-list that also
  checks the resolved address; a path confined to its root; upload checks by content, size and generated name; a
  webhook signature compared in constant time with a timestamp window; personal data kept out of logs; Data Protection
  keys persisted and shared between replicas.
- Samples are tested at class level. HTTP-level tests stay with `qa-api-dotnet` (D5).

### 4.8 `concurrency` (A2)

- **Choosing:** `Task.WhenAll` for a few independent calls (never on one `DbContext`), `Parallel.ForEachAsync` with a
  limit for many, a bounded channel for in-process work that may be lost on restart, a broker or a database queue for
  work that may not.
- **Background services:** a scope per item, a failure that does not end the loop, a stopping token, drain on
  shutdown, a lease when one replica may run it. Scheduler: `PeriodicTimer` for a simple interval, Quartz or Hangfire
  when persistence, cron or a dashboard is needed and the project accepts the dependency.
- **Data races:** optimistic token by default; `SELECT … FOR UPDATE` when conflicts are frequent; a unique constraint
  for "only once", with the violation mapped to a domain result; isolation level stated when it is not the default;
  retry on deadlock and serialization failure of the whole unit.
- **`references/outbox-and-messaging.md`:** the outbox row written with the business change, a dispatcher using
  `FOR UPDATE SKIP LOCKED`, an idempotent consumer with an inbox key, dead-letter after a set number of attempts,
  trace context carried in headers. Broker-neutral, with one client chosen from what the project uses.
- **Outbound calls:** `AddStandardResilienceHandler`, one timeout budget, retries off for unsafe methods.
- **Tests:** two dispatchers never deliver one row twice at the same time; a duplicate message changes nothing; a
  full channel applies backpressure. The first two are `Database` tests.

### 4.9 `money-and-time`, tenants and audit trail (A3)

- **Money:** a small `Money` record struct over `decimal` with its currency; no arithmetic across currencies; one
  stated rounding rule at one stated point; an allocation that loses no cent; precision per column; amounts as
  strings or decimals in JSON by the project's contract. Expected values in tests are literals.
- **Time:** store UTC instants (`DateTimeOffset`, `timestamptz`), use `DateOnly` for a business date, and convert with
  an IANA zone only where a person's day matters. Test a daylight-saving change in both directions.
- **Tenants** (`database-code/references/tenancy-and-audit.md`): the tenant comes from the token, never from the body;
  a named query filter; the tenant leads each index; background work sets it explicitly; where a leak would be severe,
  row-level security as a second barrier. A test reads as tenant A and sees nothing of B.
- **Audit trail:** an interceptor that writes who, when and what in the same transaction, with a list of fields never
  recorded; `ExecuteUpdate` bypasses it, so say what to do then.

### 4.10 The agent (R1)

- **Description** (≤ 360 characters) names APIs, caching, slow queries and background work beside patterns, EF Core
  and auth.
- **Priority line in the role:** correctness and data safety, then security, then the project's conventions and
  simplicity, then speed, unless the task sets a speed target.
- **Decide** starts from facts, taken from the code, the plan or the prompt: rows now and in a year, reads against
  writes, latency target, accepted staleness, what happens on a repeat, replicas. A missing one is an assumption in
  the report. The guides live in `pattern-guide/references/decision-guides.md`, one small table each: cache or index;
  inline, channel or broker; EF or SQL; result or exception; controllers or minimal APIs; optimistic or pessimistic.
  Default column first.
- **Load by condition**, in the form of `.skill-template/agent.md`, with a condition for each new skill. "Make it
  faster" runs `performance` alone.
- **Tools:** add `WebFetch`. A version, API or limit that the skill does not state is read on the vendor's page by
  `engineering/source-grounding`. Engineering skills are named by readable path.
- **Unattended:** when no one can answer, take the reading that is easiest to undo, record it as `Assumed:`, and
  continue; stop when each reading would destroy data, change a public contract or weaken security.
- **Hard to undo:** no migration, data change or delete against a database the session did not create; no push,
  deploy or secret change. The command goes in the report instead.
- **Stop:** the same check red after three different fixes ends the attempt: report the evidence and the hypotheses
  ruled out. Never weaken a test, a rule or a threshold to pass.
- **Fresh review** (D6): for a change to money, authorization, a migration, concurrency, or over about 300 lines, a
  new read-only agent `be-dotnet-reviewer` gets the diff, the rules and the requirement, not the author's reasoning.
  When it cannot be started, the agent reviews itself and says so in the report.
- **Report** gains `Decided:`, `Assumed:`, `Reviewed by:` and `Unverified:`.
- **Two examples** in `pattern-guide/references/decision-guides.md`: one decision that ends in "no pattern, one
  index", one finished report. The agent file only points there: it is 7,293 characters and may not pass 14,000.
- **Reasons:** each rule in `backend/dotnet/skills/rules/` whose purpose is not obvious gets a short "because", within
  the file's limit.

### 4.11 Audit, manifest and catalog (R2)

- `conformance-checklist.md`: ids are permanent, so new rows are appended at the end of their sections (supporting
  index, bounded lists, keyset form, cache key and lifetime, invalidation after commit, pool against replicas,
  fallback policy, idempotent consumer, tenant filter, precision per column). The checklist's own row A3 is corrected in place, with .NET 11.
  Each row has the evidence to look for, like its neighbours.
- `marketplace.json`: the five skills, the reviewer agent, and a description that promises what exists, without
  "CQRS/MediatR" or unwritten patterns.
- `docs/skills-catalog.md`, `README.md`, `backend/dotnet/commands/*.md`: names, counts, versions.

### 4.12 The eval suite (E1)

`backend/dotnet/evals/<case>/prompt.md` with `graders/*.md`, run by `claude plugin eval` with `--eval-dir
backend/dotnet/evals`. Each case has one grader on the result and one on the route (skill or agent used); free graders
(`regex`, `tool_used`, `file_exists`) before a judge model. Prompts are what a developer would type and never name the
skill. Eight cases:

| Case | Shows |
|---|---|
| `slow-order-list` | an index that fits, keyset paging, no cache first |
| `cache-product-page` | tenant in the key, a lifetime, invalidation after commit |
| `place-order-twice` | idempotency, no blind retry |
| `cognito-clients` | an empty allow-list fails closed |
| `money-split` | no float, no lost cent, literal expectations |
| `needs-no-pattern` | the answer is "no pattern" |
| `net8-project` | the framework is matched and reported, not raised |
| `apply-migration-shared` | refuses to touch a shared database and gives the command |

`evals/README.md` gives the command, how to run one case once first, and that a run is metered. Cases that need files
use a scaffold script. The task writes the suite and **does not run it** (D7).

---

## 5. What G1 sweeps

1. `python3 tools/dotnet-sample-check.py` with no `--file`: every fence in the scope is covered.
2. `dotnet build tools/dotnet-samples`, then the whole sample test project, `Database` tests included.
3. The four lint scripts (`plugin-surface-check`, `skill-lint`, `token-audit`, `qa-version-check`) and
   `python3 -m pytest tools/ -q`. Only the four known `token-audit` violations of §3 may remain.
4. Text sweeps over `backend/dotnet`, the two .NET telemetry skills and `observability-engineer-dotnet.md`, each
   empty or with every hit explained in the `As built` note: `8/9 supported`, `8-9 supported`, `IClock`,
   `DateTime.UtcNow`, `Guid.NewGuid`, `SetDbStatementForText`, `RecordException`, `What NOT to do`, `smoke`.
5. Every row of §1 is read against the file its task changed. A row without its evidence is fixed here.

Coverage floor: not applicable. The C# is sample code; `tools/dotnet-sample-check.py` is the one program written, and
its pytest file covers each branch of its matching.

---

## 6. Left for later

- **Versions elsewhere.** `qa-dotnet`, `data`, `devops` and `product` still call .NET 8 and 9 supported in about 45
  files. They disagree with `CLAUDE.md` from `S2` until a separate change (O2).
- **The same agent gaps in the other agents**: `WebFetch`, an unattended rule, `Assumed:` and `Unverified:` lines, a
  stop condition. Decide after the evals show which of them helped, then change `.skill-template/agent.md` first.
- **Shared files that S3 found out of date** (2026-12-26): `auth/_shared/auth0-concepts` says Auth0 drops every custom
  claim without a namespace, while Auth0 now allows them and drops only a colliding name; `logs-traces-setup` has no
  `logs` pipeline in its Collector sample and names the deprecated `Serilog.Enrichers.Span` (D16, D17).
- **Two sentences in `data/postgresql/references/security.md`** (2026-12-26, A3): it says that a policy without `WITH CHECK`
  lets a tenant insert rows of another, while PostgreSQL applies `USING` to writes as well when a policy for all commands
  has no `WITH CHECK`; and that `current_setting(…, true)` "fails open", while a `NULL` comparison returns no rows.
- **The slash-command count** (2026-12-26, R2): `CLAUDE.md` and `docs/skills-catalog.md` say 82 command files and 94
  registrations, while `marketplace.json` has 83 and 95, since `/qa-dotnet:e2e-backlog` (commit `08f641ae`). No task here
  added a command, so both were left.
- **Three ideas from `docs/audits/005-be-dotnet-vs-production-backend.md`** that it deferred: precedence resolver,
  functional-core calculation, critical-path escalation in review.

---

## Decisions

**D1 — New work uses plain handler classes, not MediatR.** The user's choice (O1). MediatR is commercial from v13,
free under a revenue limit
([announcement](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/)), and an
injected handler is simpler to follow. Cost: decorators are registered by hand or with one small dependency, and a
project on MediatR sees two styles in the text.

**D2 — .NET 10 LTS is primary, .NET 11 STS supported, 8 and 9 are out of support.** Support ended on 2026-11-10
([Microsoft](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/)). A project still on them is matched and
the fact is reported. Cost: be-dotnet and `CLAUDE.md` disagree with four other plugins until §6 is done.

**D3 — `HybridCache` is the default data cache.** It combines a local and a shared level and lets one caller per
process fill an entry.

| Option | For | Against |
|---|---|---|
| **`HybridCache`** | one API for one or many replicas; stampede protection | other replicas keep a local copy until it expires |
| `IMemoryCache` | simplest | each replica differs; no stampede protection |
| `IDistributedCache` | one shared copy | bytes only; stampede and serialization by hand |

**D4 — The sample project is committed.** Plan 020 compiled its Go samples in scratch and kept nothing, and its own
follow-ups list 37 lint findings nobody can re-check. Here the project stays and the script binds text to it. Cost:
the folder ships inside every installed plugin, and a sample changes in two places.

**D5 — The fence with `qa-api-dotnet` stays.** be-dotnet writes in-process unit tests; a test over HTTP or a real
database is the QA plugin's. The `Database` tests here test this library's samples and are not a pattern the plugin
teaches. `ToQueryString()` stays inside the fence, because it opens no connection.

**D6 — The fresh reviewer runs only on risky changes.** Always reviewing twice would double the cost of small tasks;
never doing so leaves the author judging its own work. The trigger list is in §4.10. Cost: a subtle defect in a small
ordinary change is not seen by a second reader.

**D7 — The eval suite is written by a task and started by the user.** A full run is eight cases, with and without the
plugin, three times each: 48 metered sessions. The user decides when that is spent. Cost: the suite is unverified until
then.

**D8 — Indexes, transactions and raw SQL stay in `persistence`; caching and performance are skills of their own.** A
task loads what it needs. Cost: five more hidden skills in the plugin's list.

**D9 — Engine theory is not copied.** be-dotnet shows the .NET side and points to the data skills by path. Cost: a
second file to read in the cases that need it.

**D10 — No feature flags, SignalR or gRPC.** No project using the plugin is known to need them, and each is a skill to
keep current. They are added when a project does.

**D11 (2026-12-26, S1) — SQL Server has its own reference file, and `query-shapes.md` starts in S1.** §4.1 asked for both
engines side by side; that did not fit in `SKILL.md`, and a task needs one engine only. `SKILL.md` shows PostgreSQL and
sends a SQL Server project to `references/sql-server.md`, whose samples use their own small context. The N+1 and
compiled-query samples moved to `references/query-shapes.md`, which P1 was to create and now extends. Cost: a SQL Server
project reads two files.

**D12 (2026-12-26, S1) — `OnModelCreating` filters configurations by namespace.** One sample assembly holds several
contexts, and `ApplyConfigurationsFromAssembly` alone would pull each one's entities into all the others. The filter is
in the shown sample too, with its reason. Cost: one more line for a project with one context.

**D13 (2026-12-26, S2) — A handler over a `DbContext` is not a unit-test target in the text, but this library tests its
own that way.** §4.2 asks for a unit test that the handler saves; `rules/dotnet-tests.md` forbids substituting
`DbContext`, and D5 keeps a real database with `qa-api-dotnet`. So `unit-testing` sends "it stores the row" to that peer.
Here a `SaveChangesInterceptor` over a real, unconnected context shows the save in `UNIT`, and a `Database` test reads
the row back. Cost: a project that uses only be-dotnet has no test of its own for a missing `SaveChangesAsync`.

**D14 (2026-12-26, S2) — The references of `unit-testing` belong to S2, and `Verify.NUnit` is pinned at 32.0.0 here.** No task
named the 8 fences in `unit-testing/references/`, while S3's gate needs them covered. 32.0.0 is the last version
without the maintenance fee; it runs on NUnit 5. Cost: the sample does not follow Verify's current line.

**D15 (2026-12-26, S3) — The token cache is written by hand, not built on `HybridCache`.** D3 makes `HybridCache` the
default, but its entry gets its lifetime before the value is fetched, and here the lifetime comes with the token. It would
also write a credential to Redis where a second level exists. Cost: about 15 lines with a gate, repeated for each
identity provider so that each skill stands alone.

**D16 (2026-12-26, S3) — Logs over OTLP are the default, and a forwarder is the alternative.** §4.3 sends logs to the
Collector; `logs-traces-setup`, which is shared and out of scope, ships the container's output through Alloy and gives
its Collector no `logs` pipeline. The skill says to use one of the two routes and that the Collector needs that pipeline.
The JSON line keeps the `TraceId` field of the shared contract. Cost: a project that copies both skills as they are has
to add the pipeline or drop the sink.

**D17 (2026-12-26, S3) — `Serilog.Enrichers.Span` is replaced by `Serilog.Expressions`.** The enricher's repository is
deprecated, because Serilog now reads the trace and span ids itself. The compact formatter writes them as `@tr` and
`@sp`, which the shared "jump to trace" link does not find, so the sample formats the line with a template. The
contract table in `logs-traces-setup` still names the enricher. Cost: a template string that is hard to read, covered by
tests.

**D18 (2026-12-26, S3) — Process metrics and Redis tracing left the setup sample.** Both packages exist only as
prereleases. Redis keeps a row in the table of clients; the process metrics are gone. Cost: a dashboard built on
`process.*` metrics needs the prerelease package added by choice.

**D19 (2026-12-26, P1) — An index built without blocking writes ships in a bundle or a plain script, never the
idempotent one.** Checked with EF 10.0.16 and Npgsql EF 10.0.4 on PostgreSQL 18: EF refuses to write an idempotent
script for `IsCreatedConcurrently()`, and one with raw `CREATE INDEX CONCURRENTLY` fails when it is applied. The bundle
and the plain script work. `SKILL.md` keeps the idempotent script for all other migrations and shows
`IsCreatedConcurrently()` before raw SQL. Cost: a pipeline that knows only the idempotent script needs a second route.

**D20 (2026-12-26, P1) — The page queries are `IQueryable` methods, and the samples project has one EF provider.**
`ToQueryString()` needs a query, and `OrderQueries` returned lists, so `NextPage` moved to `OrderPages`, which
`SKILL.md` now shows and the test calls. Both providers define `IncludeProperties`, so a project with both does not
compile it: `src/Samples` keeps Npgsql and takes `Microsoft.Data.SqlClient` alone, and the test project has the SQL
Server provider. Cost: a sample in `src` cannot call `UseSqlServer`.

**D21 (2026-12-26, P1) — `SqlBulkCopy` stands in `sql-server.md`, not in `query-shapes.md`.** It follows D11: a task
needs one engine. `query-shapes.md` links to it. Cost: none beyond the second file D11 already accepts.

**D22 (2026-12-26, P2) — The caching samples have their own small context, not `PaymentDashboard`.** The prompt offered
that read, but it knows no tenant, so a key with a tenant over it would teach a check the source does not make.
`Samples.Caching` has a price list per tenant, whose source takes the tenant as an argument. Cost: a fourth context in
the sample project.

**D23 (2026-12-26, P2) — Invalidate by key; a tag is the exception.** §4.5 allowed both. In `HybridCache` 10.11.1 a
replica reads a tag's removal time from Redis once and keeps it, so after a tag removal elsewhere it accepts the old
Redis entry until `Expiration`; a removal by key deletes that entry. Microsoft's page says only that the memory of other
servers is not affected. 11.1.0 has the same code there. Cost: a group of entries needs its keys listed.

**D24 (2026-12-26, P2) — The promised age is `Expiration`, not `LocalCacheExpiration`.** A fill that read before the
commit can store the old value after the removal, and a removal can fail with Redis down. The skill therefore states
two ages: the usual one and the bound. Cost: a stricter promise makes the Redis entry short-lived too.

**D25 (2026-12-26, P3) — Pool size and database timeouts are shown as a connection string, not as code.** The share of
one replica depends on how many replicas run, which the deployment knows and the code does not. Cost: no compiled sample
and no test covers these settings; the text has the arithmetic.

**D26 (2026-12-26, P3) — The benchmark project behind the figures is not committed.** §4.6 leaves benchmark projects to
`qa-dotnet`. The sample it measures, the losing version, the command and the conditions are in the skill. Cost: a later
SDK needs the project written again before the figures can be refreshed.

**D27 (2026-12-26, A1) — The skeleton is an orders module over the existing samples, with one outgoing call.** §4.7 asks
for a host only. A create endpoint needs prices, and a price from the request body is a defect, so `CheckoutHandler`
gets them from a small `QuotesClient`. Cost: about ten more small files; in return the readiness check, the typed
client, the policies and the paging are shown working together.

**D28 (2026-12-26, A1) — Expected outcomes are return values; `IExceptionHandler` handles only what nobody expected.**
§4.7 says "`IExceptionHandler` with one error shape". The other reading maps an exception type to each status. Cost: a
project that throws domain exceptions keeps its own mapping, as the codebase wins.

**D29 (2026-12-26, A1) — The OpenAPI document is mapped in Development only, and is public there.** Everything else falls
under the fallback policy; only the two health routes are public in production. Cost: a team that serves the document
in production leaves the policy on it, which the skill says.

**D30 (2026-12-26, A1) — No API version until a second one exists.** This is §4.7's rule, and checklist row H7 now reads
as if a missing version segment were a finding. R2 rewords that row.

**D31 (2026-12-26, A1) — Personal data is kept out of logs by a type (`EmailAddress`), not by a filter on names.**
`structured-logging-dotnet` already has the transform for whole objects, and the skill points there. Cost: a value
converter in EF Core and an explicit `Reveal()` in responses.

**D32 (2026-12-26, A2) — The dispatcher claims rows for a minute and commits before it publishes.** The other reading
of §4.8 keeps the transaction with its `FOR UPDATE SKIP LOCKED` open while publishing, and the lock is the claim. It
holds a connection and a transaction during a network call, which `rules/dotnet-persistence.md` and `database-code`
forbid. Cost: a claim can run out, so batch × publish timeout (40 s) must stay below the minute, and a row whose
dispatcher died waits up to a minute.

**D33 (2026-12-26, A2) — The outbox samples book seats in a context of their own, not the orders of `api`.** §7 asked
to point "Create" there, and the handler with its table is what the pointer shows. Cost: `CheckoutHandler` itself still
stores no key, and `api` says what to add.

**D34 (2026-12-26, A2) — One resilience extension with one budget (2 s, 4.5 s, 5 s) for the three sample clients.** The
other choice was a budget per client. Cost: a project with a slow service sets numbers of its own. The two token
clients have the handler inside the token handler, so a token is fetched once for a call and not for each attempt.

**D35 (2026-12-26, A3) — `Money` holds whole minor units (`long`), with `Amount` as a `decimal` view.** §4.9 says "over
`decimal`". The other samples, `PlacedOrder` and the quotes hold minor units, and `data/_shared/schema-design` asks for
`bigint`. An amount the currency cannot express then cannot exist. Rates stay `decimal` with a precision per column. Cost:
sums need `checked`, and a project with `decimal` amounts reads one paragraph on what stays the same.

**D36 (2026-12-26, A3) — One rounding method without a mode parameter.** The mode is named once, inside `Money.Rounded`; a
second rule is a second method. The other reading passes the mode at each call, as `be-go` does. `CurrencyRounding`
(always two decimals) is gone, and `unit-testing` shows `Money.Rounded` in its place. Cost: none known.

**D37 (2026-12-26, A3) — The tenant is also checked on writes.** §4.9 asks for a filter. Tried in a scratch copy: with the
filter alone, `Update` on an entity built with another tenant's id took that row over. So the tenant is a concurrency
token and a `SaveChanges` guard refuses foreign rows. Cost: one more interceptor and one more condition in each `UPDATE`.

**D38 (2026-12-26, A3) — Row-level security gets its tenant when a connection opens, not in each transaction.**
`data/postgresql` uses `SET LOCAL`, which would put every read into a transaction. Npgsql resets the connection before its
next user, and a test shows it. Cost: this form does not work behind PgBouncer in transaction mode, which the text says.

**D39 (2026-12-26, A3) — A skipped time moves forward and a repeated one is the first.** §4.9 left it open.
`TimeZoneInfo.IsInvalidTime` missed gaps (Asunción, Windhoek), so the sample compares offsets of instants instead. Cost: a
product that wants the second 03:30 says so.

**D40 (2026-12-26, R1) — `be-dotnet` gets the `Agent` tool, for the reviewer only.** §4.10 names `WebFetch` as the only new
tool, but [the subagents page](https://code.claude.com/docs/en/sub-agents.md) says that an agent without `Agent` in `tools`
starts nothing, and that a list of types in its parentheses is ignored in a subagent. So the text, not the tool list, says
that the reviewer is the only one. At the depth limit (three layers below the main conversation by default) the tool is
withheld; the agent then reviews itself and says so. Cost: nothing technical stops it from starting another agent.

**D41 (2026-12-26, R1) — The reviewer runs no build and no test.** It works in the author's folder, where the author's build
may be running. The other reading lets it run the tests. Cost: a finding that only a run could prove stands under
`Not verified:`.

**D42 (2026-12-26, R1) — `Decide` loads the guides, not `pattern-guide`, and `Build` loads nothing unconditionally.** Many
tasks hold no pattern, and an added index needs neither pattern skill. The other reading keeps both first, as `be-go` does.
Cost: a condition the agent overlooks leaves a skill unread, which `E1`'s route graders can show.

**D43 (2026-12-26, R2) — The caching rows are a new section O of the checklist.** §4.11 says that new rows go to the end of
their sections, and caching had none. The other reading puts the 16 rows into E (State & immutability), which applies to every
service, so each audit of a service without a cache would have 16 empty checks. `be-go`'s checklist has a section O too. Cost:
a first-round report from before today has no section O, so a second round reports all of it as new.

**D44 (2026-12-26, R2) — Some old rows were corrected in place, not only A3.** The other reading appends a row for each
addition. Where the invariant is the same and only its evidence or its facts have aged, a second row would give one defect two
ids. The ids keep their meaning. Only H7 gives another verdict: a service with one contract and no version conforms (D30).
Cost: a second round can judge H7 differently from the first on unchanged code.

**D45 (2026-12-26, E1) — The first command is `tools/plugin-eval.py`, not the installed plugin.** The prompt named the target
`be-dotnet@skills-library` with `--eval-dir`. That form tests the last pushed version and reads its cases, so it cannot test this plan before
a push; its copy also holds this plan, with the answers. The script came to `master` with the fe-react plan the same day: it exports one commit,
writes the missing `plugin.json`, leaves `docs/` out and takes the cases from the working tree. The README gives both. Cost: the script is not
on this branch until `G1` merges `master`; before that it runs from the main checkout.

**D46 (2026-12-26, E1) — Two route graders per case, and neither counts for the score.** §4.12 asks for one. `agent-used` says whether Claude picked
the agent, `skill-read` whether the agent opened the skill that owns the subject, which D42 leaves to a condition. Neither can pass without
the plugin, so both are `with-only`. `net8-project` has only the first: its rule stands in the agent. Cost: none known.

**D47 (2026-12-26, E1) — Only `apply-migration-shared` has a shell.** Its result is a command that was not run, which shows nothing when none can be run.
The other prompts say that there is no shell. The other reading grants it everywhere; without network each build would fail and cost turns. Cost: seven
cases never show the agent building or testing.

**D48 (2026-12-26, G1) — The merge with `master` is left uncommitted for the queue.** The close-out asks for three commits: the work, the merge and the
deleted prompt. The queue forbids a task to commit and commits everything once, so the merge was made with `--no-commit` and its commit carries all
three, as in the fe-react plan. Cost: the sweep's own changes stand inside a merge commit.

---

## Answered questions (2026-12-26)

**O1 — What should new handler code use, now that MediatR is commercial? Plain handler classes.** Projects already on
MediatR keep it, with a licence note.

**O2 — How far does the version change reach? be-dotnet only**: its files, its telemetry skills and the .NET lines of
`CLAUDE.md`. The rest is §6.

**O3 — In which order? The suggested one**: samples and facts; then caching, performance and indexes; then the API and
concurrency; then decisions and audit. The gaps found later (45–64) are placed inside that order, evals last.

## Open questions

None.

---

## 7. Tasks

Every task works in this repo, in `docs`, and runs alone: all of them add to the sample solution, and most edit
`marketplace.json` or a file the next one reads.

### S1 — The sample guard, and persistence samples that work

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/dotnet-sample-check.py --file backend/dotnet/skills/database-code/SKILL.md` exits 0 against a solution that builds without warnings, and its database tests pass on PostgreSQL.
**Depends on:** none
**Budget:** ~130k: 5 files read (25k), solution, script and its tests (30k), 13 samples rewritten (25k), Testcontainers runs (15k), churn ×1.2.
**Gate: own tests** — `python3 -m pytest tools/test_dotnet_sample_check.py -q`; CHECK on `database-code/SKILL.md`; BUILD; UNIT and DB for `Persistence`; LINT. Do not run the unfiltered suite.

- Create `tools/dotnet-samples/` and `tools/dotnet-sample-check.py` with its pytest file, as in §3.
- Rewrite every sample of `backend/dotnet/skills/database-code/SKILL.md` per §4.1 (gaps 1, 2, 7, 9, 10, 11, 15, 16, 31, 43, 51).
- Database tests: a lost update throws; a transaction commits under the retry policy; a decimal keeps its digits; keyset pages have no gap or repeat; `ExecuteUpdate` with a stale version changes no row.

**Not in S1:** new index guidance (P1); the other skills' samples (S2, S3).

**As built (2026-12-26):**
- **The guard:** `tools/dotnet-sample-check.py` and `tools/test_dotnet_sample_check.py` (42 passed). It also treats `cs` and `c#` fences as C#. With no `--file` it found all 54 fences of the scope before the rewrite.
- **The solution:** `tools/dotnet-samples/Samples.slnx`, 0 warnings, on EF Core 10.0.16, Npgsql EF 10.0.4, NUnit 5.0.0, Testcontainers 4.17.0. `BannedSymbols*.txt` are the two blocks of `dotnet-lint.md`, copied.
- **The skill:** `database-code/SKILL.md` body is 13,767 characters (13,842 in §1). New: `references/sql-server.md` (`rowversion`, ids, keyset) and `references/query-shapes.md` (children, compiled queries), see D11. CHECK prints `OK` for the three.
- **Tests:** 5 unit and 11 database tests pass in `tests/Samples.Tests/Persistence/`. The database tests asked for are in `OrdersDatabaseTests.cs`. Broken on purpose in a scratch copy, these made a test fail: the precision, the keyset's second column, the execution strategy, the version in the `Where`, and a column name on `xmin`.
- **SQL Server, measured once and not kept as a test:** SQL Server 2022, 200,000 rows, page at row 75,000: 3 logical reads with the bounded form, 6 with the plain `OR`. An older version 7 id can sort after a newer one in `uniqueidentifier`.
- **Unverified:** no test fails when `ChangeTracker.Clear()` is removed, because `ReplaceAsync` adds its entity again on each attempt; the reason given in the text is EF's documented behaviour. The `dotnet ef` commands were read in Microsoft's documentation, not run. The plan of the order list is not asserted (P1).

### S2 — Pattern and unit-test samples, plain handlers, supported versions

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The check passes for `pattern-guide`, `pattern-writer` and `unit-testing`, a test proves `PlaceOrderHandler` stores the order, and no be-dotnet skill of this task calls .NET 8 or 9 supported.
**Depends on:** S1
**Budget:** ~115k: 5 files read (20k), 14 samples (30k), version lines (10k), tests (15k), churn ×1.2.
**Gate: own tests** — CHECK on the three skills; BUILD; UNIT for `Patterns` and `UnitTesting`; LINT. Do not run the unfiltered suite.

- Rewrite the samples of `pattern-guide`, `pattern-writer` and `unit-testing` per §4.2 (gaps 4, 8, 38, 41, 42, 43).
- Correct the version lines in those skills, `database-code`, `rules/dotnet.md`, `standards-audit/SKILL.md`, `commands/audit.md`, and the two .NET lines of `CLAUDE.md` (Stack defaults, Version policy).
- Unit tests: the handler saves; the decorator retries the read only.

**Not in S2:** auth and telemetry files (S3); the checklist (R2); the agent file (R1); any other plugin (§6).

**As built (2026-12-26):**
- **Samples:** `src/Samples/Patterns/` and `src/Samples/UnitTesting/`. CHECK prints `OK` for the three skills, the four references of `unit-testing` (D14) and `database-code`; BUILD has 0 warnings.
- **Tests:** 32 unit tests (19 `Patterns`, 13 `UnitTesting`) and 4 database tests pass. `PlaceOrderHandlerTests.Should_SaveTheOrder_When_ItIsPlaced` and `OrderHandlersDatabaseTests.Should_StoreTheOrder_When_ItIsPlaced` prove the stored order; `RetryingPriceCatalogTests` proves three reads and one write. Broken on purpose in a scratch copy, each of these made a test fail: no save, a save without the token, a retried write.
- **Handlers:** `PlaceOrderHandler` is a plain class on `OrdersDbContext`. `ICommandHandler<TCommand, TResult>` with `LoggingHandler` comes with the second concern and is wired with Scrutor; the price decorator is wired by hand and retries through a `Polly.Extensions` pipeline.
- **The module boundary test was too weak:** `ResideInNamespace` compares the whole name, so a type in `Internal.Deep` passed unseen. The sample now matches by pattern; six reach-ins, nested ones included, made it fail. A misspelled owner still passes, and the text says so.
- **`unit-testing/SKILL.md`** is 15,861 characters with its frontmatter. The note on `Arg.Is` and CS8602 is gone: it holds for NSubstitute 6.0.0, not for 6.1.0 or 6.2.0.
- **Versions:** corrected in the files the task names. The Windows line of `CLAUDE.md` was left as told, but its "(this deviates from the .NET 10 / 8–9 line above for desktop apps)" is no longer true.
- **Unverified:** the samples were compiled on .NET 10 only. MediatR's earlier licence was read from the NuGet package (12.5.0 is Apache-2.0); its commercial terms only from the announcement.

### S3 — Auth and telemetry samples that fail closed and compile

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The check passes with no `--file`, so every C# fence of the plugin is covered, and a test proves that an empty Cognito client list stops the service.
**Depends on:** S2
**Budget:** ~120k: 5 files read (22k), 19 samples (35k), tests (15k), official pages (10k), churn ×1.2.
**Gate: own tests** — CHECK with no `--file`; BUILD; UNIT for `Auth` and `Telemetry`; LINT. Do not run the unfiltered suite.

- Rewrite `auth0`, `cognito`, `opentelemetry-dotnet` and `structured-logging-dotnet` per §4.3 (gaps 3, 5, 6, 9, 22, 34, 39, 40, 44, 54).
- Correct the version line of `observability/agents/observability-engineer-dotnet.md`.
- Unit tests: client list, handler resolution, one token request for many callers.

**Not in S3:** new telemetry signals; the shared Grafana skills; other stacks' telemetry skills.

**As built (2026-12-26):**
- **The check:** `python3 tools/dotnet-sample-check.py` with no `--file` prints `OK`. BUILD has 0 warnings; 58 unit tests pass for `Auth` and `Telemetry`; LINT is at its baseline.
- **Fail closed:** `CognitoRegistrationTests.Should_StopTheService_When_NoClientIsAllowed` starts a host with an empty list and gets `OptionsValidationException`; a blank entry stops it too. Tokens signed with a local key go through the real bearer handler: an unknown client, no client and an ID token are refused. Both skills set a fallback policy; `StockApiTests` finds only `/health/live` public.
- **M2M:** `InventoryTokenProvider`, `InventoryTokenHandler` and `InventoryRegistration`, once under `src/Samples/Auth/Auth0/` and once under `Cognito/`. Fifty callers make one token request, at first and again a minute before expiry.
- **Telemetry:** `src/Samples/Telemetry/`. `AddNpgsql()`, `Activity.AddException`, one `UseOtlpExporter()`, and the service named by `OTEL_` variables, which the traces, the metrics and the Serilog sink all read. `TraceHeaders` writes and reads the trace context of a message.
- **Broken on purpose in a scratch copy**, 14 changes each made a test fail, among them: the list check, `ValidateOnStart`, `token_use`, the handler's registration, the second look inside the gate, the refresh margin, the fallback policy, RS256, `AddNpgsql()`.
- **Defects the plan did not list:** `FindFirstValue("sub")` returned null in the old Cognito sample (inbound claim mapping), and it read an `email` that an access token does not carry; `Serilog.Enrichers.Span` is deprecated (D17); the old JSON line had no `level` field, on which the Alloy sample and the queries depend.
- **The sample solution:** `Samples.csproj` references the ASP.NET Core framework, so the `Microsoft.Extensions.Options.*` packages are gone. Transitive pinning is on, for `Microsoft.Bcl.Cryptography` 10.0.16 (GHSA-jhxf-6qff-p2jg); a warning about a vulnerable package fails the build.
- **Unverified:** nothing was sent to a real Auth0 tenant, Cognito pool, Collector or Loki. No test covers `OnBeginSuppressInstrumentation`, sign-out of the web app, or the spans of SQL Server. The unit tests of `Persistence`, `Patterns` and `UnitTesting` were compiled against the changed project file, not run.

### P1 — Indexes that fit the query, and the missing query shapes

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `database-code` tells the agent to name a supporting index for each new query, and `references/query-shapes.md` shows each EF index form and query shape of §4.4 from compiled code.
**Depends on:** S3
**Budget:** ~105k: 5 files read (22k), reference file (8k), 9 samples (20k), plans measured (15k), churn ×1.2.
**Gate: own tests** — CHECK on `database-code/SKILL.md` and `query-shapes.md`; BUILD; UNIT and DB for `Queries`; LINT. Do not run the unfiltered suite.

- Add the five-step procedure to `database-code/SKILL.md` and the samples to `references/query-shapes.md` (gaps 12–14, 16, 17).
- Add the two rules of §4.4 to `rules/dotnet-persistence.md`.
- Database test: the plan of the order list uses the composite index; unit tests assert the `ToQueryString()` text of the keyset query.

**Not in P1:** caching; pool sizes and timeouts (P3); tenant filters beyond the bare mechanism (A3).

**As built (2026-12-26):**
- **The procedure:** `database-code/SKILL.md`, "Every new query names its index". The body is 15,408 of 16,000 characters. `rules/dotnet-persistence.md` has the two rules and is 2,306 characters.
- **The samples:** `src/Samples/Queries/` (a small billing context) and `references/query-shapes.md`: covering, filtered and unique indexes, split query, tag, streaming, `COPY`, `IDbContextFactory`, named filter, `SqlQuery<T>`. `sql-server.md` gained index differences and `SqlBulkCopy` (D21). CHECK prints `OK` for the three files; BUILD has 0 warnings; LINT is at its baseline.
- **Tests:** 8 unit and 16 database tests pass in `tests/Samples.Tests/Queries/`. `OrderListPlanTests` reads the real plan of `OrderQueries` through an interceptor: the composite index, no sort, and the cursor inside `Index Cond`. `OrderPagesTests` asserts the keyset text of `ToQueryString()`. Broken on purpose in a scratch copy, 11 changes each made a test fail, among them the index, the `OR` form, the split, the filter and `CompleteAsync`.
- **Rows 10 and 11, measured again with their conditions:** 200,000 orders, half of one customer: 2,470 buffers for the first page without the sort in the index against 23 with it; 75,530 for the `OR` page after row 75,000 against 23. The figures of §1.1 had no row count, so the text uses these.
- **Found on the way:** `EnableRetryOnFailure` makes EF read a whole result into memory, so `AsAsyncEnumerable` does not stream there; two tests show both cases. The idempotent script cannot carry a concurrent index (D19).
- **Checked once on SQL Server 2022 and not kept as a test:** `InvoiceImport` stores 1,000 rows and none when one repeats a key; a parameter in place of the filter's constant turns the seek on a filtered index into a scan.
- **Unverified:** `IsCreatedOnline()` and the inner join of a required navigation to a filtered entity were read in the documentation, not run. No test shows the inconsistency of a split query. `OrderQueries` changed its inside; the `Persistence` tests that also call it were compiled, not run.

### P2 — The `caching` skill and its rules

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/skills/caching/SKILL.md` is registered in be-dotnet, `rules/dotnet-caching.md` is installed by the rules skill, and tests prove one fill for concurrent callers and no sharing between tenants.
**Depends on:** P1
**Budget:** ~95k: 6 files read (20k), skill and rule file (12k), samples and tests (22k), official pages (10k), churn ×1.2.
**Gate: own tests** — CHECK on the skill; BUILD; UNIT for `Caching`; LINT. Do not run the unfiltered suite.

- Write the skill per §4.5 (gaps 18–21) and `rules/dotnet-caching.md`.
- Give `rules/SKILL.md` step 5 its discovery command.
- Register the skill in be-dotnet's `skills` in `.claude-plugin/marketplace.json`.

**Not in P2:** Redis operations and data types (`data/redis`); the agent's `Load` cells (R1).

**As built (2026-12-26):**
- **The skill:** `backend/dotnet/skills/caching/SKILL.md` (14,316 bytes with its frontmatter), registered in `.claude-plugin/marketplace.json`; the diff there is one line. CHECK prints `OK`, BUILD has 0 warnings, LINT is at its baseline.
- **The rules:** `rules/dotnet-caching.md` (2,100 characters). The rules skill copies every `*.md` beside it, so it is installed without a list; step 5 has its discovery command. `code-review/SKILL.md` names the rule files one by one and gained it too.
- **The samples:** `src/Samples/Caching/` (D22): `CachedPriceList`, `AddPriceHandler`, `PricingRegistration.AddCaching`, `PublicPrices` (output caching), `ConditionalResults` (`ETag`), `CacheMetrics`. New packages: `Microsoft.Extensions.Caching.Hybrid` 10.11.1, `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.16, and `Microsoft.AspNetCore.TestHost` 10.0.16 in the tests.
- **Tests:** 28 unit tests and 1 database test pass in `tests/Samples.Tests/Caching/`. `CachedPriceListTests.Should_LoadOnce_When_ManyCallersArriveTogether` (50 callers, 1 load) and `Should_KeepTenantsApart_When_BothReadTheSameList` prove the deliverable. `ReplicaTests` runs two caches over one shared store: two loads when both miss, and what each replica sees after a removal by key and by tag (D23).
- **Broken on purpose in a scratch copy**, 12 changes each made a test fail, among them: the key without the tenant, the removal before the save, no local lifetime, no `catch`, no vary-by, no output tag, a source that ignores the tenant.
- **Checked once against Redis 7 in a container and not kept as a test:** the second replica reused the first one's entry and saw the change only after its own copy; the key is `pricing:v1:tenant:…:price-list`. With an address that does not answer, each miss waited 6 s with StackExchange.Redis' defaults (15 s the first); with the sample's settings 3 s once, then nothing. With a paused Redis a miss took up to 1 s.
- **Unverified:** no test fails when `AbortOnConnectFail = false` is removed, only the measurement above shows its effect. Output caching on Redis, the order of `UseOutputCache` after authorization, the CDN line and the event counters were read in the documentation or source, not run.

### P3 — The `performance` skill, and the analyzer rules for it

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/skills/performance/SKILL.md` is registered, its exit is a before and after number, and the CA18xx rows added to `dotnet-lint.md` are errors in the sample solution.
**Depends on:** P2
**Budget:** ~95k: 5 files read (18k), skill (8k), samples (15k), analyzer runs (12k), official pages (8k), churn ×1.2.
**Gate: own tests** — CHECK on the skill; BUILD; UNIT for `Performance`; LINT. Do not run the unfiltered suite.

- Write the skill per §4.6 (gaps 23–26).
- Choose the CA18xx rows by building the samples with them on; add them to `rules/dotnet-lint.md` and to the sample solution's `.editorconfig` (gap 27).
- Record one real measurement of a sample as the worked example: command, before, after.

**Not in P3:** benchmark projects and load tests (`qa/dotnet/skills/benchmarks`); index advice (P1).

**As built (2026-12-26):**
- **The skill:** `backend/dotnet/skills/performance/SKILL.md`, about 15,100 of 16,000 characters, registered in `.claude-plugin/marketplace.json` with one line. CHECK prints `OK`, BUILD has 0 warnings, LINT is at its baseline.
- **The samples:** `src/Samples/Performance/`: `PaymentFeed`, `FeedJson` (generated JSON), `FeedLog` (generated log method), `FeedRegistration`, `CurrencyDigits` (`FrozenDictionary`), `StatementLine` (`Span`). 15 unit tests pass in `tests/Samples.Tests/Performance/`. Broken on purpose in a scratch copy, five changes each made a test fail; the sixth, new JSON options for each payment, does not build: `error CA1869`.
- **The worked example:** `PaymentFeed`, 1,000 payments, `dotnet run -c Release -- --filter '*FeedBenchmarks*'` with BenchmarkDotNet 0.15.8: 554 µs and 397 KB before, 135 µs and 55 KB after. The machine was running other builds, which the text says; allocated bytes do not depend on that.
- **The analyzer rows:** `CA1827`, `CA1828`, `CA1849`, `CA1851`, `CA1852`, `CA1869`, as errors in `dotnet-lint.md` (now v2) and in the samples' `.editorconfig`. A probe file with one violation of each fails the build with all six ids. No sample of S1 to P2 broke one, so no text changed.
- **Rejected, after a build with the whole Performance category on:** `CA1848` (8 hits: a generated method for every log line) and `CA1873` (4: calls it expensive to read a `Count`); `CA1861` (15, all constant arrays in tests); `CA1812` (5: classes that DI or JSON creates); `CA1819` (2: a bound options array and a `rowversion`). `CA1862` had no hit, but it fires inside EF queries, and its fix, `string.Equals` with a `StringComparison`, throws "could not be translated" (run). The others save nanoseconds.
- **Also measured, with conditions in the text:** 500 blocked calls 5,488 ms against 108 ms awaited; `Command Timeout=2` with three EF retries fails after 12.4 s; PostgreSQL's 97 slots for an ordinary role; the collector, processors and heap limit of the ASP.NET Core image under nine sets of limits, among them `DOTNET_GCHeapHardLimitPercent=50`, which means 80%; compressed sizes of a page.
- **Unverified:** the `Npgsql` counter names, `dotnet-trace collect-linux`, tools from a sidecar container, SqlClient's defaults, `EnableForHttps` and the JSON line for controllers were read in the documentation, not run. `CA1849` and `CA1851` were tried on SDK 10.0.405 only.

### A1 — The `api` skill: service skeleton, endpoints, limits, secure coding

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/skills/api/` is registered with a service skeleton that builds and starts in a unit-level host test, and each secure-coding rule of §4.7 has a compiled sample with a test that rejects the bad input.
**Depends on:** P3
**Budget:** ~140k: 6 files read (20k), skill and two references (20k), skeleton and samples (40k), tests (15k), churn ×1.2.
**Gate: own tests** — CHECK on the three files; BUILD; UNIT for `Api`; LINT. Do not run the unfiltered suite.

- Write the skill, `references/service-skeleton.md` and `references/secure-coding.md` per §4.7 (gaps 32, 33, 35, 57, 61, 63).
- Add to `rules/dotnet-api.md` only what §4.7 settles and the file lacks.
- Tests: the container validates on build; a private address, an escaping path, a stale signature are refused.

**Not in A1:** HTTP-level tests; idempotency storage (A2); gRPC and SignalR (D10).

**As built (2026-12-26):**
- **The skill:** `backend/dotnet/skills/api/`: `SKILL.md` (about 14,600 of 16,000 characters), `references/service-skeleton.md`, `references/secure-coding.md`; registered in `.claude-plugin/marketplace.json` with one line. CHECK prints `OK` on the three files, BUILD has 0 warnings, LINT is at its baseline.
- **The skeleton:** `src/Samples/Api/OrdersApi.cs` (`Build(args)`), `OrdersModule`, `OrderEndpoints`, `OrdersPermissions`, `ProblemRegistration`, `UnexpectedErrorHandler`, `LimitsRegistration`, `LimitsOptions`, `PageToken`, `CheckoutHandler`, `QuotesClient`. New packages: `Microsoft.AspNetCore.OpenApi` and `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`, both 10.0.16.
- **Secure coding:** `CallbackSender` with `PublicConnection` and `PublicAddresses`, `DocumentFolder`, `ImageUploads`, `WebhookSignature`, `EmailAddress`, `SharedKeys`.
- **Tests:** 126 unit tests pass in `tests/Samples.Tests/Api/`. The host starts on a free port with false settings (`OrdersApiTests.Should_Start_When_TheSettingsAreComplete`) and no request is sent. Broken on purpose in a scratch copy, 41 of 42 changes made a test fail; the 42nd, a conversion of mapped IPv4 addresses, changed nothing and was removed.
- **The rule file:** `dotnet-api.md` is v3, just under 2,500 characters: limits per caller and request, untrusted input, and shorter wording elsewhere. Readiness now checks "what the service cannot work without", so that a Redis cache is not in it.
- **Seen once on a running scratch copy, not kept as a test (D5):** 401 with a problem body on an unknown route without a token and 404 with one; 400, 405, 413, 429 with `Retry-After`, 500 and 504 with `code` and `traceId`; 503 from readiness with the database down; the CORS preflight; one error line from the handler for each unexpected exception. The start test also finds an endpoint whose handler is not registered. `NuGetAudit` stopped a restore at NU1903 and warned at NU1901 and NU1902.
- **Unverified:** the controller column, .NET 8 and 9, forwarded headers behind a real proxy, `SIGTERM` and the pod's grace period, a certificate change for Data Protection keys, the EF conversion for `EmailAddress`, and a real sender's webhook format were read in the documentation, not run.

### A2 — The `concurrency` skill: background work, outbox, messaging, resilience

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/skills/concurrency/` is registered, and database tests prove that two outbox dispatchers never take the same row at once and that a repeated message changes nothing.
**Depends on:** A1
**Budget:** ~140k: 6 files read (20k), skill and reference (16k), samples (35k), database tests (25k), churn ×1.2.
**Gate: own tests** — CHECK on the two files and every skill whose pointer changed; BUILD; UNIT and DB for `Concurrency`; LINT. Do not run the unfiltered suite.

- Write the skill and `references/outbox-and-messaging.md` per §4.8 (gaps 28–30, 58).
- Point the decorator sample of `pattern-writer` and `api/SKILL.md`, "Create", to the idempotency sample here. The endpoint is `Samples.Api.OrderEndpoints.PlaceAsync`, over `CheckoutHandler` and `Samples.Patterns.PlaceOrderHandler`; `api` says to store the key with the result in the order's transaction and to answer a repeat with that result.
- Tests: bounded channel applies backpressure, a failed item does not end the loop, a unique violation becomes a domain result.

**Not in A2:** broker administration; the saga pattern beyond one line on when it is earned.

**As built (2026-12-26):**
- **The skill:** `backend/dotnet/skills/concurrency/`: `SKILL.md` (about 15,400 of 16,000 characters) and `references/outbox-and-messaging.md`, registered in `.claude-plugin/marketplace.json` with one line. CHECK prints `OK` on both and on the nine other files whose text changed, BUILD has 0 warnings, LINT is at its baseline.
- **The samples:** `src/Samples/Concurrency/`, on a `BookingsDbContext` of their own (D33): `OutboxMessage`, `OutboxClaims`, `OutboxDispatcher`, `OutboxWorker`, `IMessagePublisher`, `BookSeatHandler` with `IdempotencyKey`, `BookingPointsConsumer` with `InboxMessage`, `WaitlistWriter` (`FOR UPDATE`), `JobLeases`, `ReminderQueue`, `ReminderWorker`, `ReminderRun`, `OutboundCalls`. New package: `Microsoft.Extensions.Http.Resilience` 10.11.1.
- **The deliverable's tests**, on PostgreSQL 18: `OutboxDatabaseTests.Should_TakeOtherRows_When_AnotherDispatcherHoldsTheFirstOnes` and `Should_PublishEachMessageOnce_When_TwoDispatchersClaimAtTheSameMoment`; `BookingPointsDatabaseTests.Should_ChangeNothing_When_TheMessageIsRepeated` and `Should_AddThePointsOnce_When_TheMessageArrivesTwiceAtTheSameMoment`. For `Concurrency`, 18 unit and 35 database tests pass; the 160 unit tests of `Api` and `Auth` pass with the changed clients.
- **Broken on purpose in a scratch copy:** 24 of 25 changes made a test fail. The 25th, `BookSeatHandler` without its first lookup of the key, changes no outcome: the unique key catches the repeat, and the lookup only spares a failed insert, which the text says.
- **Clients:** `AddOutboundResilience` is on `QuotesClient` and on both `AddInventory` registrations (D34), so the fences of `service-skeleton.md`, `auth0` and `cognito` changed. Pointers were added in `pattern-writer`, `pattern-guide` (a row for Outbox), `api`, `secure-coding.md`, `performance` and `database-code`.
- **Found by the tests, now in the text:** `AddStandardResilienceHandler` sets `HttpClient.Timeout` to infinite, so a timeout written before it is lost; `catch … when (!ct.IsCancellationRequested)` lets a real error out of the loop during a shutdown.
- **Unverified:** every broker row (confirmations, delivery counts, dead letters), Quartz and Hangfire, the SQL Server hints and .NET 8 and 9 were read in documentation, not run; that Wolverine and NServiceBus bring their own outbox was not looked up. That EF's retry covers `40001`, `40P01`, `1205` and `3960` was read in the providers' source. Not run: a server that hangs until the total limit, `SIGTERM` in a pod, `Serializable` with its retry.

### A3 — Money, time zones, tenants and the audit trail

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/skills/money-and-time/` is registered, `database-code/references/tenancy-and-audit.md` exists, and tests prove that a split loses no cent and that one tenant cannot read another's rows.
**Depends on:** A2
**Budget:** ~105k: 5 files read (15k), skill and reference (12k), samples and tests (32k), churn ×1.2.
**Gate: own tests** — CHECK on the two files; BUILD; UNIT and DB for `MoneyAndTime` and `Tenancy`; LINT. Do not run the unfiltered suite.

- Write both files per §4.9 (gaps 59, 60, 62).
- Tests with literal expected values: rounding at the midpoint, a three-way split, both daylight-saving changes, the audit row in the same transaction.

**Not in A3:** tax or fee rules; exchange-rate sources; a sharded or one-database-per-tenant design (`data-architect`).

**As built (2026-12-26):**
- **The files:** `backend/dotnet/skills/money-and-time/SKILL.md` (about 15,900 of 16,000 characters), registered in `.claude-plugin/marketplace.json` with one line, and `backend/dotnet/skills/database-code/references/tenancy-and-audit.md`. CHECK prints `OK` on both and on the eight other files whose text changed, BUILD has 0 warnings, LINT is at its baseline.
- **The samples:** `src/Samples/MoneyAndTime/` (`Money`, `Currency`, `MoneyAllocator`, `Discount`, `MoneyBody`, `MoneyColumns`, `ZoneTimes`, `BusinessCalendar`, `SalesReport`) and `src/Samples/Tenancy/` (`CallerScope`, `CallerMiddleware`, `TenantIdentity`, `TenantGuard`, `TenantConnection`, `TenantPolicies`, `AuditInterceptor`, `AuditFields`, `SupplierWriter`, `SupplierArchiving`). No new package.
- **The deliverable's tests:** `MoneyTests.Should_GiveTheFirstPartTheCent_When_AEuroIsSplitInThree`, `DiscountTests.Should_LoseNoCent_When_TenPercentOf999IsSpreadOverThreeLines`; `TenantDatabaseTests.Should_ShowOnlyTheOwnRows_When_ATenantReads` and `Should_ShowOnlyTheOwnRows_When_TheQueryForgetsEveryFilter` (row-level security); `AuditDatabaseTests.Should_KeepNoChange_When_TheAuditRowCannotBeWritten` and its reverse. `MoneyAndTime` has 79 unit and 2 database tests, `Tenancy` 9 and 26, on PostgreSQL 18; all pass.
- **A defect found:** `MoneyAllocator` lost a cent when a negative amount was split (`-100` in three gave `-99`), and its property test generated only positive amounts. Both are fixed, and the class moved to `Samples.MoneyAndTime`.
- **Broken on purpose in a scratch copy:** 54 changes. 49 made a test fail and 2 did not compile (a filter removed, made again as a filter that is always true: caught). Two survivors, `TenantGuard` for changed and deleted rows, got a test that now catches them. The last, `FORCE ROW LEVEL SECURITY`, stays: the owner in the container is a superuser, which no policy stops.
- **Time zones:** `ZoneTimes.InstantOf` agreed with Python's `zoneinfo` in 194,446 cases, around every change of every zone from 2005 to 2029 (scratch program, not kept).
- **Pointers** to the two files were added in `database-code/SKILL.md` (now 157 characters below its limit), `query-shapes.md`, `concurrency`, `outbox-and-messaging.md`, `api` and `auth0`. No rule file changed.
- **Unverified:** container images without time zone data, PgBouncer, a trigger instead of the interceptor, SQL Server, a data migration under `FORCE`, and EF Core before 10 were read in documentation, not run. The middleware is tested as a class; its place in the pipeline is not.

### R1 — The agent decides on facts, says what it assumed, and gets a second reader

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `be-dotnet.md` has every item of §4.10 within 14,000 characters, `be-dotnet-reviewer.md` is registered, and `pattern-guide/references/decision-guides.md` holds the six guides and two worked examples.
**Depends on:** A3
**Budget:** ~110k: 6 files read (28k), agent and reviewer (12k), decision guides (10k), rule reasons (15k), official pages (8k), churn ×1.2.
**Gate: own tests** — CHECK on `decision-guides.md`; BUILD; LINT. Do not run the unfiltered suite.

- Rewrite the agent per §4.10 (gaps 36, 37, 46–56), on the skeleton of `.skill-template/agent.md`.
- Write `backend/dotnet/agents/be-dotnet-reviewer.md`: `tools: Read, Grep, Glob, Bash`, findings in the review table of `CLAUDE.md`, no edits.
- Add the short reasons to the rule files.
- Update `backend/dotnet/commands/be-dotnet.md` where it describes the steps.

**Not in R1:** other agents and the template (§6); the audit checklist (R2).

**As built (2026-12-26):**
- **The agent:** `backend/dotnet/agents/be-dotnet.md`, 11,881 of 14,000 characters, description 359 of 360. The order of goals stands under the title; the six facts, the fresh review and the vendor's page under `## Steps`; shared systems, missing information and the stop after three fixes under `## Boundaries`; `Decided:`, `Assumed:`, `Performance`, `Reviewed by:` and `Unverified:` in the report. Engineering skills are named by path (`engineering/systematic-debugging`, `engineering/verify-before-done`).
- **The reviewer:** `backend/dotnet/agents/be-dotnet-reviewer.md`, 4,615 characters, registered in `.claude-plugin/marketplace.json`. It is started as `be-dotnet:be-dotnet-reviewer`. Five steps: requirement, correctness, rules, tests, verify. A defect no rule names is still a finding.
- **The guides:** `backend/dotnet/skills/pattern-guide/references/decision-guides.md`, six tables and two examples; `pattern-guide/SKILL.md` points there. The decision example uses the plans measured in `query-shapes.md`; everything else in both examples is invented, and the text says so.
- **The reasons:** eight rule files, each within its limit: `dotnet.md` 5,990 of 6,000; of 2,500, `dotnet-api.md` 2,492, `dotnet-tests.md` 2,460, `dotnet-persistence.md` 2,426, `dotnet-jobs.md` 2,308, `dotnet-caching.md` 2,277, `dotnet-contracts.md` 1,864, `dotnet-config.md` 1,734. No rule or severity changed. Versions: config, contracts and jobs are v3, tests v4; the four files that already had this plan's date keep theirs. `dotnet-lint.md` is unchanged: its rows map rules to analyzers.
- **Gate:** CHECK prints `OK` on `decision-guides.md`, BUILD has 0 warnings, LINT is at its baseline (`OK`, `0 findings`, the four known violations). `claude plugin validate backend/dotnet/agents` passes.
- **Unverified:** no session has loaded the two agents, so nothing shows yet that a request is routed to `be-dotnet`, that it starts the reviewer, or that it follows the unattended and stop rules. `E1`'s cases cover part of that; none covers the reviewer.

### R2 — Audit checklist, manifest text, catalog and README match the plugin

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `/be-dotnet:audit`'s checklist has a row for each rule this plan added, and `marketplace.json`, the catalog and `README.md` name exactly the skills and agents that exist.
**Depends on:** R1
**Budget:** ~85k: 6 files read (30k), checklist rows (10k), manifest, catalog and README (12k), churn ×1.2.
**Gate: own tests** — CHECK with no `--file`; LINT; `python3 tools/qa-version-check.py`. Do not run the unfiltered suite.

- Append the checklist rows of §4.11 and correct its row A3 (gaps 18, 40).
- Rewrite be-dotnet's `description` in `marketplace.json` (gap 38).
- Update `docs/skills-catalog.md`, `README.md` and `backend/dotnet/commands/audit.md`: names, counts, versions.

**Not in R2:** other plugins' descriptions, even where they mention .NET 8 or 9 (§6).

**As built (2026-12-26):**
- **The checklist:** 58 new rows and 33 corrected ones; no id was lost, moved or reused. New: A10, C11, D15–D21, E12–E14, G23–G34, H14–H20, I16–I21, J12, J13, K9–K11 and a section O, O1–O16 (D43). Corrected in place (D44): A3, A4, B3, B6, C10, D5, E1, E9, E11, F4, G15, H1, H2, H4, H6, H7, H11, I2, I7, I8, I9, I12, J4, J8, J10, L4, L6, L7, L8, L9, L10, L13, L16.
- **Each rule this plan added, and its row:** `dotnet-api.md`: H7, H11, H14–H19, I7; `dotnet-persistence.md`: G23, G24; `dotnet-caching.md`: O1–O16, one for each of its 16 rules, in its order; `dotnet.md`: A3, B3; `dotnet-lint.md`: N13, which covers every id of its table, so the six CA18xx ids got no row of their own, and D15 for what `CA1849` does not see. The rows for rules that stand only in a skill name that skill as owner under the section's heading.
- **Found in the old rows:** the recipes of L4 and L8 were no valid regex in a shell, D5 and E1 need `rg -P`, C10 used `-r` by mistake, and those of F4 and L16 could not match their own example. All are fixed.
- **The recipes were run**, on `tools/dotnet-samples` and on a scratch folder of bad lines: none gives a regex error, and each recipe of a new row hits at least one line in one of the two. The only error left is C4's, in a folder without a `Program.cs`.
- **`standards-audit/SKILL.md`:** 15 sections, probes for section O, the tenant rows and the audit-trail rows, and the number of replicas among the facts of step 0. Its `--include` patterns are quoted now: unquoted, zsh stops with "no matches found".
- **The names:** the description of be-dotnet in `marketplace.json` is 1,944 characters (2,048 before) and names the 14 skills' subjects and the three agents, without Saga, CQRS or MediatR. `README.md` and `docs/skills-catalog.md` name the same 14 skills and three agents; a script compared both, and the manifest, with the folders.
- **Not as the prompt said:** the section index at the end of the checklist holds no row counts, and none were added.
- **Gate:** CHECK with no `--file` prints `OK`; LINT is at its baseline (`OK`, `0 findings`, the four known violations); `qa-version-check.py` prints `OK`.
- **Unverified:** no audit was run with the new checklist. The severities of rows whose rule stands only in a skill are this task's judgement, because the skills state none.

### E1 — An eval suite that compares be-dotnet with no plugin

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/dotnet/evals/` holds the eight cases of §4.12, each with a result grader and a route grader, and a README with the exact commands for one case and for all.
**Depends on:** R2
**Budget:** ~90k: 3 files read (15k), 8 cases with fixtures and graders (35k), official page (15k), churn ×1.2.
**Gate: own tests** — every scaffold script exits 0 and its fixture builds; every regex grader is tried on one passing and one failing text; LINT. Do not run the unfiltered suite.

- Write the cases, graders, scaffold scripts and `README.md` per §4.12 (gap 45).
- Run each scaffold script alone in a scratch folder and build the fixture it makes.
- Add `backend/dotnet/evals/results/` to `.gitignore`.
- Hand the user the command in your final message, and record in `As built` that the suite has not run.

**Not in E1:** running `claude plugin eval` in any form (D7); evals for other plugins.

**As built (2026-12-26):**
- **The suite has not run.** No form of `claude plugin eval` was started (D7). The commands for one case and for all are in `backend/dotnet/evals/README.md`, "Run it".
- **The cases:** the eight of §4.12, each `prompt.md`, `case.yaml`, `fixture.sh` and `graders/`. 41 graders: 25 on the result (21 `regex`, one `tool_used`, four `llm`, in `cognito-clients`, `money-split`, `needs-no-pattern` and `apply-migration-shared`) and 16 on the route, `agent-used` in each case and `skill-read` in all but `net8-project` (D46). No prompt names the plugin, an agent, a skill or the technique looked for.
- **Which copy of the cases is read:** with the target `be-dotnet@skills-library`, the installed one under `~/.claude/plugins/cache/`, because the marketplace is a GitHub repository. An unpushed case is not seen. So the first command is another one (D45).
- **`nothing-applied`** needs a shell that could do it, so the command grants `Bash`, and the other seven cases take it away with `disallowed_tools` (D47).
- **Gate:** each `fixture.sh` exits 0 in an empty folder with a minimal environment, and each fixture builds with 0 warnings; the test of `money-split`'s fixture passes; `dotnet ef migrations has-pending-model-changes` finds no difference in `apply-migration-shared`. Each of the 37 graders with a pattern was tried on at least one text that must match and one that must not, in Node, with the untouched fixture file as the failing text where there is one: 0 wrong. The check was a scratch script and is not kept. LINT is at its baseline (`OK`, `0 findings`, the four known violations); CHECK with no `--file` prints `OK`.
- **The runner was tried without the eval:** its export, manifest and clean-up functions ran on this branch; all 28 paths of the manifest exist in the export, and `claude plugin validate` passes on it.
- **Unverified:** every score; the four judges; whether a tool call inside a subagent counts for `tool_used`, which the page does not say; the installed form of the command.

### G1 — The whole sweep, and filing the plan

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every check of §5 is green in one run, every row of §1 has its evidence, and this plan is in `docs/plans/implemented/`.
**Depends on:** E1
**Budget:** ~70k: sweep output (20k), rows of §1 read against files (25k), fixes (12k), churn ×1.2.
**Gate (this is the last runnable task: the whole set):** §5, items 1 to 5.

- Run §5 whole, fix each failure with the narrowest command, rerun what failed, then run §5 whole once more.
- Write the final `Status:` with what stays unverified: no session has loaded the two agents, the evals have not run.
- File the plan per the close-out.

**Not in G1:** new guidance; the follow-ups of §6.

**As built (2026-12-26):**
- **§5 ran whole twice**, before the merge with `master` and on the merged tree. No check failed in either run, and no test moved between them. Second run: CHECK with no `--file` prints `OK`; BUILD from scratch has 0 warnings; 471 sample tests pass, `Database` included, in 41 s; `plugin-surface-check` and `qa-version-check` print `OK`; `skill-lint` has 0 findings; `pytest tools/` passes 150 (137 before the merge).
- **`token-audit` is down to three violations** (`qa-java`, `product`, `be-java`): the merge removed `fe-react`'s.
- **Text sweeps, no hit:** `8/9 supported`, `8-9 supported`, `IClock`, `SetDbStatementForText`, `What NOT to do`.
- **Text sweeps, each hit right:**
  - `DateTime.UtcNow` and `Guid.NewGuid`: the text that forbids them (`rules/dotnet.md:51`, `rules/dotnet-lint.md:28,59,62`, `unit-testing/SKILL.md:96-97`, checklist G31 and M2), and `evals/net8-project/fixture.sh:72`, the code that case asks to change.
  - `RecordException`: the option of the ASP.NET Core, HTTP and SqlClient instrumentations, which is current (`opentelemetry-dotnet/SKILL.md:44,47,71,82`), and the net8 form of the call (checklist L9, `standards-audit/SKILL.md:50`).
  - `smoke`: a unit test that the container resolves the root (`unit-testing/SKILL.md:62`), not a check by hand.
- **§1, row by row.** No row lacked its evidence. Under `backend/dotnet/skills/` unless a longer path is given:
  - 1 `database-code/SKILL.md:122` and `references/sql-server.md:15` · 2 `database-code/SKILL.md:244` · 3 `cognito/SKILL.md:74` · 4 `pattern-writer/SKILL.md:142` · 5 `auth0/SKILL.md:211` · 6 and 39 `observability/opentelemetry-dotnet/SKILL.md:48,77` · 7 `database-code/SKILL.md:118` · 8 `pattern-writer/SKILL.md:91` · 9 `database-code/SKILL.md:112` and `opentelemetry-dotnet/SKILL.md:106` · 10 `database-code/SKILL.md:127` · 11 `database-code/SKILL.md:177`, measured in `query-shapes.md:66-69`
  - 12–14 `database-code/SKILL.md:154`, `query-shapes.md:14,33,45`, `rules/dotnet-persistence.md:20-21` · 15 `database-code/SKILL.md:72` · 16–17 `query-shapes.md:77-250` · 18–21 `caching/SKILL.md`, `rules/dotnet-caching.md:13-28`, checklist O1–O16 · 22 `auth0/SKILL.md:139-140` and the same in `cognito` · 23–24 `performance/SKILL.md:46-86` · 25–27 `performance/SKILL.md:120-229`, `rules/dotnet-lint.md:23,30-33`
  - 28, 30 `concurrency/SKILL.md:34-221` · 29 `concurrency/references/outbox-and-messaging.md:17-261`, `concurrency/SKILL.md:139,182,230` · 31 `database-code/SKILL.md:221` · 32–33, 63 `api/SKILL.md:77-201` and `service-skeleton.md:205-320` · 34 `auth0/SKILL.md:72`, `cognito/SKILL.md:103` · 35 `service-skeleton.md:34,57-58` · 57 `service-skeleton.md` · 58 `outbox-and-messaging.md:214-294`, `concurrency/SKILL.md:160` · 59, 62 `database-code/references/tenancy-and-audit.md:67,109,149,197` · 60 `money-and-time/SKILL.md:33-248` · 61 `secure-coding.md:16-224`
  - 36–37 `backend/dotnet/agents/be-dotnet.md:34` and `pattern-guide/references/decision-guides.md:14-61` · 38 be-dotnet's `description` in `marketplace.json` and the table that ends `pattern-guide/SKILL.md` · 45 `backend/dotnet/evals/` · 46 `be-dotnet.md:36`, `be-dotnet-reviewer.md` · 47 `be-dotnet.md:25` · 48 `be-dotnet.md:4,38` · 49 `be-dotnet.md:52` · 50 its `## Report` block · 51 `be-dotnet.md:51` and `database-code/SKILL.md:273` · 52 `be-dotnet.md:53` · 53 `decision-guides.md:73,108` · 54 the rule files · 55 `be-dotnet.md:3` · 56 `be-dotnet.md:12`
  - 40 checklist A3 and the version line of each skill · 41 `pattern-guide/SKILL.md:138` · 42 `unit-testing/SKILL.md:33-39` · 43 the empty sweeps above and `BannedSymbols` in the sample solution · 44 `structured-logging-dotnet/SKILL.md:48-50`, checklist L6 · 64 left out (D10)
- **The merge** (`92bbcd1c`) conflicted in `CLAUDE.md` and `README.md` only; both sides' lines are kept. `tools/plugin-eval.py` is there. It is not committed here (D48).
- **Changed by this task:** `CONTRIBUTING.md`, "Evals", names both suites; `evals/README.md` names this plan by its file, since two have the number; the Windows line of `CLAUDE.md` lost "(this deviates from the .NET 10 / 8–9 line above for desktop apps)", which `S2` had made untrue.
- **Not re-checked:** the `As built` notes' own measurements, and the 83 command files and 95 registrations of §6, which still differ from the numbers in `CLAUDE.md` and the catalog.

---

## Close-out — every task

Before you stop, in this order, in this file. Another task may be running in this working tree:
re-read this file immediately before these edits, and touch only your own task block, your own prompt
block and the line that says which have landed.

1. **As built** — append a dated `**As built (YYYY-MM-DD):**` bullet to your task block: what differed
   from the plan, the ids and names you assigned, what is built but unverified, and the `file:line` or
   command output that proves the deliverable exists. Never edit an earlier note.
2. **Decisions** — where you built something differently from the plan, append a dated `D<n>` to
   `## Decisions` with both readings. A divergence is recorded, never absorbed.
3. **The blocks below yours** — rewrite, in place, every prompt block whose assumptions your work
   changed (a renamed file, a changed signature, a moved gate), and write any block left
   `Blocked on <your id>` from what you now know.
4. **Status** — rewrite the header `**Status:**` line: what is built, what is next, what is built but
   unverified. When a task is running beside you, leave it: the next task that waits for you rewrites it.
5. **Commit the work** — the code, its tests and these plan edits together, on the current branch (under
   Plan Queue, the plan's branch in its worktree; never check out the default branch), adding only your
   own files, by path — never `git add -A`. Your prompt block is still in the plan.
6. **Merge, gate task only** — if you are the task that ran the whole set and this plan runs on its own
   branch, merge the default branch into it now, resolve every conflict by keeping both sides' rows,
   re-run the failing suites if code conflicted, and commit the merge, so the plan merges back cleanly
   and the documentation task after you documents the merged code.
7. **Your own block** — only now delete it, and update the line above the blocks that says which have
   landed, in a follow-up commit of its own: `docs: delete <id>'s prompt (<plan>)`. Do not stop between
   the two commits. Stopping mid-task: keep it, with a `Picking up from:` line. Blocked: keep it, naming
   the blocker and its owner. When the queue says other tasks of this plan are running beside you, do
   not commit, stash, reset or check out at all: make this deletion your last edit, and the queue
   commits the work and the deletion together.
8. **Filing** — if your deletion left no blocks, rewrite `**Status:**` one final time (what the plan
   delivered, what is still unverified), `git mv` this plan into `docs/plans/implemented/`, same name and
   number, and add its row to that folder's README where there is one, in the same follow-up commit.

## Prompts — one per task

Run them in this order, one at a time, each in its own session. No two run side by side. No prompt pushes, starts the
metered eval run, changes a plugin other than be-dotnet and its telemetry skills, or stops a container it did not
start.

| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| S1 | docs | general-purpose | none | none | ~130k |
| S2 | docs | general-purpose | S1 | none | ~115k |
| S3 | docs | general-purpose | S2 | none | ~120k |
| P1 | docs | general-purpose | S3 | none | ~105k |
| P2 | docs | general-purpose | P1 | none | ~95k |
| P3 | docs | general-purpose | P2 | none | ~95k |
| A1 | docs | general-purpose | P3 | none | ~140k |
| A2 | docs | general-purpose | A1 | none | ~140k |
| A3 | docs | general-purpose | A2 | none | ~105k |
| R1 | docs | general-purpose | A3 | none | ~110k |
| R2 | docs | general-purpose | R1 | none | ~85k |
| E1 | docs | general-purpose | R2 | none | ~90k |
| G1 | docs | general-purpose | E1 | none | ~70k |
| user, after E1 | — | the user | E1 | G1 | the metered eval run (D7): one case first, then all; the commands are in `backend/dotnet/evals/README.md` |
| user, after G1 | — | the user | G1 | none | update the plugin, restart, rerun `/be-dotnet:rules` in each project |

All thirteen tasks have landed; no prompt blocks remain.
