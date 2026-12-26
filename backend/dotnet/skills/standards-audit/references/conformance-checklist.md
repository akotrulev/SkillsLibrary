# be-dotnet Conformance Checklist — the 15 sections

The audit's spine. Section letters and check numbers are **permanent** — a finding is `<letter><n>` (`C3`, `G7`) and keeps that ID across every round, forever. Never renumber; append new checks at the end of a section with the next free number.

**Contents:** A — Build health, TFM & version lane · B — Pattern application · C — Dependency injection & composition · D — Async & concurrency · E — State & immutability · F — Layering & boundaries · G — Persistence (EF Core mechanics) · H — API contract & validation · I — Service-side auth · J — Error handling & resilience · K — Configuration & secrets · L — Observability · M — Testability & unit tests · N — Project structure, type safety & comments · O — Caching · Section index — for the report's applicability matrix

**How to read a row.** *Check* = the invariant. *Violation looks like* = what disqualifies it. *Find it with* = a mechanical lead (a hit is never a finding — read the code). *Sev* = the default severity; adjust for real impact and say why.

**Recipes** use `rg` (ripgrep), which honours `.gitignore` — so `bin/`, `obj/`, and `packages/` are skipped without flags. Without ripgrep, `grep -rn --include='*.cs' --exclude-dir=bin --exclude-dir=obj` is equivalent. A pattern with a look-around, `(?!…)` or `(?<!…)`, needs `rg -P`.

```bash
rg -n "<pattern>" --glob '*.cs'        # the shape every recipe below uses
rg -n "<pattern>" --glob '*.csproj'    # project-level checks
```

**The version lane gates everything.** .NET **10 LTS primary / 11 STS supported; 8 and 9 out of support since 2026-11-10** (one finding, A3). Rows tagged **[net9+]**, **[net10]**, **[EFC8+]** apply only in that lane. Never flag a down-level project for lacking an up-level API, and never propose one as a fix.

**Owning skills:** [`pattern-guide`](../../pattern-guide/SKILL.md) · [`pattern-writer`](../../pattern-writer/SKILL.md) · [`code-review`](../../code-review/SKILL.md) · [`api`](../../api/SKILL.md) · [`database-code`](../../database-code/SKILL.md) · [`caching`](../../caching/SKILL.md) · [`performance`](../../performance/SKILL.md) · [`concurrency`](../../concurrency/SKILL.md) · [`money-and-time`](../../money-and-time/SKILL.md) · [`unit-testing`](../../unit-testing/SKILL.md) · [`auth0`](../../auth0/SKILL.md) · [`cognito`](../../cognito/SKILL.md) · `backend/_shared/{reference,reviewer}` · the bundled `observability/{opentelemetry-dotnet,structured-logging-dotnet}`.

---

## A — Build health, TFM & version lane
*Owning skills: `pattern-guide`, `code-review`, `api` (A10)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| A1 | The solution builds and analyzers are clean | Red on arrival — build errors, analyzer warnings treated as noise | Opt-in run only (`dotnet build`); otherwise inspect CI config + recent failures. Report as arrival state | major |
| A2 | One TFM across the solution (or a deliberate, documented split) | Projects spread across net6/net8/net10 with no migration plan — and the audit can't pick one lane | `rg -n "TargetFramework" --glob '*.csproj' --glob '*.props' \| sort -u` | major |
| A3 | TFM is supported | net8 or net9 (out of support since 2026-11-10) or older, or a preview TFM in `main`. Report it once for the service; the upgrade is its own change, never part of another fix | same as A2 | major |
| A4 | EF Core major matches the TFM major | net10 project on EF Core 9 packages, or net11 on EF Core 10 | `rg -n "EntityFrameworkCore.*Version" --glob '*.csproj' --glob '*.props'` | major |
| A5 | `Nullable` enabled in every project | `<Nullable>` missing or `disable` | `rg -n "<Nullable>" --glob '*.csproj' --glob '*.props'` — count vs project count | major |
| A6 | Warnings are errors on CI at minimum | `TreatWarningsAsErrors` absent everywhere and CI ignores warnings | `rg -n "TreatWarningsAsErrors\|WarningsAsErrors" --glob '*.csproj' --glob '*.props'` | minor |
| A7 | Central package management or consistent versions | The same package pinned to three different versions across projects | `rg -o "Include=\"[^\"]+\" Version=\"[^\"]+\"" --glob '*.csproj' \| sort -u` | minor |
| A8 | SDK pinned for reproducible builds | No `global.json` on a multi-TFM or CI-built repo | `ls global.json` | nit |
| A9 | No up-level API on a down-level TFM | `Activity.AddException` **[net9+]**, or a net10-only API, compiled into a net8 project | `rg -n "AddException\(" --glob '*.cs'` + the detected TFM | blocker |
| A10 | Every restore checks the packages for known vulnerabilities | `NuGetAudit` set to `false`; `NU1903` or `NU1904` under `NoWarn` with no advisory named; below net10 the default covers direct packages only (`NuGetAuditMode`) | `rg -n "NuGetAudit\|NU190" --glob '*.csproj' --glob '*.props' --glob '*.targets'` | major |

---

## B — Pattern application
*Owning skills: `pattern-guide`, `pattern-writer`, `code-review`, `backend/_shared/pattern-guide`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| B1 | One pattern per problem — no stacking | Repository + Unit-of-Work + Specification + Mediator + Decorator on one CRUD slice | Read one slice end-to-end; `rg -l "IRepository\|ISpecification\|IUnitOfWork\|IRequestHandler" --glob '*.cs'` and look for overlap | major |
| B2 | Repository earns its keep | `IFooRepository` mirroring `DbSet<Foo>` 1:1 with `Get/Add/Update/Delete` — the `DbSet` again with extra cost | `rg -n "interface I\w+Repository" -A12 --glob '*.cs'` | major |
| B3 | A handler is a plain injected class; CQRS is justified by a real read/write asymmetry | MediatR added for handlers whose body is `_db.Add(x); await _db.SaveChangesAsync();`; separate read and write models with the same members. A service already built on MediatR is a convention, not a finding: judge only where it is stacked or thin | `rg -n "MediatR" --glob '*.csproj' --glob '*.props'`; `rg -l "IRequestHandler\|ICommandHandler\|IQueryHandler" --glob '*.cs'` then read the thinnest handlers | major |
| B4 | Strategy / Factory replace repeated `switch` chains | `switch (type)` or `if (provider == "stripe") … else if …` selecting behaviour, repeated across the codebase | `rg -n "switch \(\w+\.?\w*(Type\|Kind\|Mode\|Provider)" --glob '*.cs'` | major |
| B5 | Decorators have one responsibility | `LoggingAndRetryDecorator` / one class doing logging + retry + caching | `rg -n "class \w*(Decorator\|Decorated)" --glob '*.cs'` | major |
| B6 | Cross-cutting concerns in one place (a decorator; a pipeline behavior where MediatR is used) | Validation, logging, and metrics duplicated in every handler | `rg -n "IPipelineBehavior\|\.Decorate" --glob '*.cs'` vs handler count | major |
| B7 | No interface with one implementation forever | `IFooService`/`FooService` pairs with no second implementation and no test double need | `rg -o "interface I\w+" --glob '*.cs'` cross-checked against implementations | minor |
| B8 | No abstract base class where composition fits | `public abstract class XBase` with exactly one subclass | `rg -n "abstract class" --glob '*.cs'` | minor |
| B9 | No god service | `IOrderService` with 20+ methods spanning several bounded contexts | `rg -c "public (async )?Task" --glob '*Service.cs' \| sort -t: -k2 -rn \| head` | major |
| B10 | Pattern choice is recorded where non-obvious | CQRS/Mediator/Decorator adopted with no ADR/comment stating why | `ls docs/adr docs/decisions 2>/dev/null`; read the code | nit |

---

## C — Dependency injection & composition
*Owning skills: `pattern-writer`, `code-review`, `api` (C11)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| C1 | Constructor injection only | Property/field injection with no constructor source; `[Inject]`-style setters | `rg -n "public \w+ \w+ \{ get; set; \}" --glob '*Service.cs'` + read ctors | major |
| C2 | No service locator in business code | `IServiceProvider.GetService<T>()` / `GetRequiredService<T>()` inside a service or handler | `rg -n "GetRequiredService<\|GetService<" --glob '*.cs'` (registration + factories are fine) | major |
| C3 | Lifetimes match dependency lifetimes | **Singleton consuming Scoped** — the captured scope is wrong forever after (classic: singleton holding `DbContext`) | `rg -n "AddSingleton" -A2 --glob '*.cs'` then trace each singleton's ctor deps | blocker |
| C4 | One registration block per module | `services.Add*` calls sprinkled through `Program.cs` instead of `AddOrdersModule(...)` extensions | `rg -c "services\.Add" Program.cs` | minor |
| C5 | Decorator registration order is explicit and documented | Registration order inverted (real implementation outside the cache) or undocumented | `rg -n "Decorate\|Decorator" --glob '*.cs'` around registration | major |
| C6 | `IOptions<T>` over raw `IConfiguration` reads in business code | `_config["Section:Key"]` / `GetValue<string>` stringly-typed in a service | `rg -n "IConfiguration\b" --glob '*.cs'` outside `Program`/startup | major |
| C7 | The right `IOptions` flavour for the lifetime | Singleton holding `IOptions<T>` where config changes must be observed (`IOptionsMonitor`) | `rg -n "IOptions<\|IOptionsSnapshot<\|IOptionsMonitor<" --glob '*.cs'` | major |
| C8 | No dependency newed up inside a class | `new HttpClient()` / `new SmtpClient()` / `new FooService(...)` inside a consumer | `rg -n "new HttpClient\(\)\|new \w+Service\(" --glob '*.cs'` | major |
| C9 | Typed `HttpClient` via `IHttpClientFactory` | `static readonly HttpClient` hand-rolled, or a new client per call (socket exhaustion) | `rg -n "AddHttpClient\|new HttpClient" --glob '*.cs'` | major |
| C10 | Registrations are testable / verifiable | No composition-root test and a container that only fails at first request | `rg -l "BuildServiceProvider\|ValidateOnBuild" --glob '*.cs'` and test project presence | minor |
| C11 | The container is validated in every environment | `ValidateOnBuild` and `ValidateScopes` left at their default, which is on in Development only: a missing registration or a captured scoped service is found by a request in production | `rg -n "ValidateOnBuild\|ValidateScopes" --glob '*.cs'` | minor |

---

## D — Async & concurrency
*Owning skills: `code-review` (D1–D7, D9, D10) · `concurrency` (D8, D11–D14, D16–D21) · `performance` (D15)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| D1 | No sync-over-async | `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` in production code | `rg -n "\.Result\b\|\.Wait\(\)\|GetAwaiter\(\)\.GetResult\(\)" --glob '*.cs'` | blocker |
| D2 | No `async void` outside event handlers | `public async void HandleX(...)` — exceptions escape the caller and crash the process | `rg -n "async void" --glob '*.cs'` | blocker |
| D3 | `CancellationToken` threaded through every async method | `Task DoAsync()` with no token, or a token accepted and then not passed down | `rg -n "(async )?Task(<[^>]+>)? \w+Async\(" --glob '*.cs'` and read the signatures | major |
| D4 | No `Task.Run` to "make it async" | `await Task.Run(() => SyncWork())` around I/O that was already async | `rg -n "Task\.Run\(" --glob '*.cs'` | major |
| D5 | No fire-and-forget without a failure path | `_ = DoAsync();` / an unawaited call with no continuation, logging, or channel | `rg -nP "^\s*_ = \w+Async\(\|(?<!await )\w+Async\([^)]*\);$" --glob '*.cs'` | major |
| D6 | No `.ConfigureAwait` confusion / no sync blocking in a lock | `lock` around awaited work; `SemaphoreSlim.Wait()` in async code | `rg -n "lock \(" -A6 --glob '*.cs' \| rg "await"`; `rg -n "\.Wait\(\)" --glob '*.cs'` | major |
| D7 | No `*Sync` method returning `Task` (or the inverse) | `public Task DoSync()` — the name lies about the contract | `rg -n "Task\b[^;]*\bSync\(" --glob '*.cs'` | major |
| D8 | Background work uses `IHostedService` / `BackgroundService` | A `Thread`/`Timer` started in a constructor or controller | `rg -n "new Thread\(\|new Timer\(" --glob '*.cs'` | major |
| D9 | Concurrent collections where shared state is genuinely concurrent | `Dictionary`/`List` mutated from multiple requests (see also E1) | `rg -n "static.*Dictionary<\|static.*List<" --glob '*.cs'` | blocker |
| D10 | `IAsyncEnumerable` / streaming for large result sets | A whole table materialized into a `List<T>` and returned | `rg -n "ToListAsync\(\)" --glob '*.cs'` on unbounded queries | minor |
| D11 | Shutdown cancellation is rethrown, not logged as a failure | A broad `catch (Exception)` in a loop or handler with no `OperationCanceledException` filter before it; deploys show up as job errors | `rg -n "catch \(Exception" -B6 --glob '*.cs'` near `ExecuteAsync` / run methods | major |
| D12 | State-changing scheduled work runs once per cluster and is safe under overlap | The same job firing on every replica with no lease; a lease treated as a mutex, writes unguarded when a run outlives it | `rg -n "BackgroundService\|PeriodicTimer\|IJob\b" --glob '*.cs'`, then read each for a lease and a concurrency guard | major |
| D13 | Each background item is idempotent and gets its own scope | A rerun or redelivery repeats a side effect; one `DbContext` reused across a batch after a failed `SaveChangesAsync` | Read each run method and consumer | major; blocker for money or outbound side effects |
| D14 | A background loop's whole body is inside its error handling | One exception escapes `ExecuteAsync` and the host stops the service for good; a failure handler that can itself throw | `rg -n "ExecuteAsync" -A25 --glob '*.cs'` | blocker |
| D15 | No synchronous I/O call in an async method | `SaveChanges()` or `File.ReadAllText` on an async path; `ToList()`, `First()`, `Count()` or a `foreach` over an EF query, which `CA1849` does not see | `rg -n "\.(SaveChanges\|ToList\|ToArray\|First\|FirstOrDefault\|Single\|SingleOrDefault\|Any\|Count)\(\)" --glob '*.cs'`, then check that the receiver is a query | major |
| D16 | Parallel calls state how many run at once | `Task.WhenAll` over a list of unknown length; `Parallel.ForEachAsync` with no `MaxDegreeOfParallelism`, whose default is the number of processors | `rg -n "Task\.WhenAll\(\|Parallel\.ForEachAsync\(" -A4 --glob '*.cs'` | major |
| D17 | An in-process queue is bounded, and holds only work a crash may lose | `Channel.CreateUnbounded`; a `Drop…` mode that tells nobody; a promised email or payment kept only in memory | `rg -n "Channel\.Create\|BoundedChannelFullMode\|ConcurrentQueue<\|BlockingCollection<" --glob '*.cs'` | major |
| D18 | The proof that a message or request was handled commits with its effect | The inbox row or idempotency key saved in a transaction of its own: before the work, a failure loses the message; after it, a crash repeats the effect. A message acknowledged before the commit | `rg -n -i "inbox\|idempoten\|processed_?message\|message_?id" --glob '*.cs'`, then read where each one is saved | blocker for money or outbound side effects, major otherwise |
| D19 | A claim on a row outlasts the work it covers, and is committed before that work starts | A claim shorter than batch size × publish timeout, so two dispatchers hold one row; a transaction kept open around the publish | `rg -n "SKIP LOCKED\|READPAST" --glob '*.cs' --glob '*.sql'`, then multiply batch and timeout | major |
| D20 | A message counts as sent only once the broker has confirmed it | Kafka `Produce` without its delivery report; RabbitMQ without publisher confirmations; the row marked as sent before the publish returns | `rg -n "\.Produce\(\|BasicPublishAsync\|CreateChannelOptions\|SentAt" --glob '*.cs'` | major |
| D21 | What the service gives up on is seen by a person | A parked row or a dead letter with no alert and no way to send it again; a RabbitMQ quorum queue with no dead-letter exchange, which drops the message; no alert on the age of the oldest unsent row | `rg -n -i "parked\|dead-?letter\|MaxAttempts" --glob '*.cs' --glob '*.json' --glob '*.yml'`; read the alert rules | major |

---

## E — State & immutability
*Owning skills: `code-review`, `backend/_shared/pattern-guide` · `money-and-time` (E9, E11–E14)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| E1 | No static mutable state | `private static List<Foo> _cache = new();` — shared across requests, unsynchronized | `rg -nP "static (?!readonly\|const)\w" --glob '*.cs'` | blocker |
| E2 | Constants are `const` / `static readonly` | A mutable `static` field used as if it were a constant | same as E1 | major |
| E3 | DTOs and value objects are immutable | `class Order { public List<Line> Lines { get; set; } }` — mutable collection exposed | `rg -n "public List<\w+> \w+ \{ get; set; \}" --glob '*.cs'` | major |
| E4 | `record` for value-shaped data | A mutable `class` with init-only props pretending to be a value type | `rg -n "public class \w+Dto\|public class \w+Request\|public class \w+Response" --glob '*.cs'` | minor |
| E5 | Read-only surfaces return read-only types | `List<T>` returned where callers must not mutate | `rg -n "public (List\|\w+\[\]) \w+" --glob '*.cs'` | minor |
| E6 | `sealed` by default on concrete classes | Public concrete class, no `sealed`, no real subclass | `rg -n "public class " --glob '*.cs'` vs `rg -c "public sealed class"` | minor |
| E7 | No `!` null-forgiving to silence the compiler | `x!.Foo` instead of a guard, `?.`, or a real fix | `rg -n "\w!\.\|\w!\)" --glob '*.cs'` | major |
| E8 | Domain invariants enforced in the type, not by convention | Public setters allowing an invalid aggregate; no factory/guard | Read 2–3 aggregates | major |
| E9 | Money is `decimal` or integer minor units, rounded once by one helper with an explicit `MidpointRounding` | `double`/`float` amounts; `Math.Round(x, 2)` with no mode, scattered across services; the same figure rounded in SQL and in C#; split parts that do not sum to the whole, a negative amount (a refund) included | `rg -n "(double\|float)\s+\w*(Amount\|Price\|Total\|Balance\|Fee\|Rate)" --glob '*.cs'`; `rg -n "(Math\|decimal)\.Round\(\|MidpointRounding" --glob '*.cs'`; read each split and its tests | blocker for float money, major otherwise |
| E10 | A value that changes the result is required; unknown is not zero | An optional parameter or config default silently deciding a rate or mode; `?? 0` on a missing part of a total | `rg -n "\?\? 0\b\|= 0m\)" --glob '*.cs'` | major |
| E11 | Calendar days are computed in code with an explicit time zone | `.Date` on a timestamp inside a query; a SQL cast to `date`; day boundaries taken from the server's or session's zone; a day's end computed as its start plus 24 h, while a day can have 23 or 25 | `rg -n "\.Date\b\|AS date\|::date\|AddHours\(24\)\|AddDays\(1\)\|FromDays\(1\)\|ConvertTimeToUtc" --glob '*.cs'` | major |
| E12 | Amounts of two currencies never add up | A sum in SQL or C# not grouped by currency; an amount column or DTO without its currency; a conversion that keeps no rate | `rg -n "Sum(Async)?\(" --glob '*.cs'`; `rg -n -i "sum\(" --glob '*.sql'` | blocker |
| E13 | Numbers and dates are parsed and written with a stated culture, amounts with stated styles | `decimal.Parse(text)`, where `"1,99"` is 1.99 or 199 by the machine's culture; an amount finer than its currency rounded instead of refused | `rg -n "(decimal\|double\|DateTime\|DateTimeOffset\|DateOnly)\.(Try)?Parse\(" --glob '*.cs'`, then look for `CultureInfo` and `NumberStyles` | major |
| E14 | A date has the type of what it means | A due date, birthday or holiday stored as midnight UTC instead of `DateOnly`; a future appointment stored only as an instant, without its local time and zone; an instant in a `DateTime` with no stated kind | `rg -n "DateTime(Offset)?\??\s+\w*(Due\|Birth\|Holiday\|Day\|Date\|Appointment)\|\bDateTime\??\s+\w+" --glob '*.cs'` | major |

---

## F — Layering & boundaries
*Owning skills: `code-review`, `backend/_shared/code-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| F1 | Domain has no infrastructure dependencies | `Domain/` project referencing `Microsoft.EntityFrameworkCore`, `HttpClient`, or a cloud SDK | `rg -n "PackageReference\|ProjectReference" Domain*/**/*.csproj` | major |
| F2 | Controllers/endpoints don't touch the `DbContext` | `AppDbContext` injected into a controller and queried inline | `rg -n "DbContext" --glob '*Controller.cs' --glob '*Endpoints.cs'` | major |
| F3 | Persistence types don't cross the API boundary | EF entities returned from an endpoint (lazy-load surprises, over-posting, coupling) | `rg -n "ActionResult<\w+>\|Results\.Ok\(" --glob '*Controller*.cs' --glob '*Endpoints*.cs'` then check the returned type | major |
| F4 | Application code doesn't `new` infrastructure types | `new SqlConnection(...)` / `new BlobServiceClient(...)` in a handler | `rg -n "new (Sql\|Npgsql\|Blob\|Queue\|S3\|AmazonS3)\w*(Connection\|Client)\(" --glob '*.cs'` | major |
| F5 | Cross-feature access goes through public contracts | Feature A reaching into Feature B's `Internal/` namespace | `rg -n "using .*\.Internal" --glob '*.cs'` | major |
| F6 | Infrastructure implements application-owned interfaces | The application project referencing the infrastructure project (dependency inverted the wrong way) | Read `ProjectReference` graph | major |
| F7 | One mapping seam, not scattered manual mapping | The same entity→DTO projection hand-written in six places | `rg -n "new \w+Dto\(" --glob '*.cs' \| sort \| uniq -c \| sort -rn \| head` | minor |
| F8 | `internal` by default for implementations | Everything `public` in an assembly with a small real contract surface | `rg -c "public (sealed )?class" --glob '*.cs'` vs `internal` | nit |

---

## G — Persistence (EF Core mechanics)
*Owning skills: `database-code`, its `references/query-shapes.md` and, for G32–G34, `references/tenancy-and-audit.md` · `concurrency` (G19, G22, G29) · deeper schema/index work → **peer** `data-architect`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| G1 | `DbContext` is Scoped, one per bounded context | Registered Singleton, or one god-context for the whole system | `rg -n "AddDbContext\|AddDbContextPool" -A3 --glob '*.cs'` | blocker |
| G2 | `DbContext` never shared across threads/tasks | The same context used in `Task.WhenAll` branches | `rg -n "Task\.WhenAll" -B8 --glob '*.cs'` and check for context reuse | blocker |
| G3 | Lazy loading is off | `UseLazyLoadingProxies()`, or `virtual` navigations + the proxies package | `rg -n "UseLazyLoadingProxies\|Proxies" --glob '*.cs' --glob '*.csproj'` | major |
| G4 | `AsNoTracking()` on read paths | Read queries hydrating tracked entities for no reason | `rg -c "AsNoTracking" --glob '*.cs'` vs read-query count | major |
| G5 | Projections instead of full-entity hydration | `ToListAsync()` of whole entities feeding a small DTO | `rg -n "Include\(" -A4 --glob '*.cs'` — `Include` + projection defeats the projection | major |
| G6 | No N+1 | A query in a `foreach` over a parent collection; a navigation walked after a projection | `rg -n "foreach" -A6 --glob '*.cs' \| rg "await .*(Async\(\)\|LoadAsync)"` | major |
| G7 | No client-side evaluation of filters | `ToList()`/`ToListAsync()` *before* `Where(...)` — pulls the table into memory | `rg -n "ToListAsync\(\)\s*\)?\s*\.\s*Where\|ToList\(\)\.Where" --glob '*.cs'` | major |
| G8 | Optimistic concurrency on shared-write aggregates | No `[Timestamp]`/`rowversion` (SQL Server) or `xmin` token (Npgsql) on aggregates several actors write | `rg -n "Timestamp\]\|IsRowVersion\|UseXminAsConcurrencyToken\|IsConcurrencyToken" --glob '*.cs'` | major |
| G9 | Concurrency token matches the provider | `[Timestamp] byte[]` mapped to Postgres `xmin` (Npgsql maps `xmin` as `uint`, not `byte[]`) — internally contradictory | Read the entity + its `IEntityTypeConfiguration` together | blocker |
| G10 | `IEntityTypeConfiguration<T>` per entity | Inline `modelBuilder.Entity<T>(...)` blocks accumulating in `OnModelCreating` | `rg -c "modelBuilder.Entity<" --glob '*Context.cs'` | minor |
| G11 | Migrations under source control, applied from the pipeline | `Database.Migrate()` / `EnsureCreated()` at app startup | `rg -n "Database\.Migrate\(\)\|EnsureCreated\(\)" --glob '*.cs'` | major |
| G12 | One migration tool | EF migrations + DbUp/Flyway in the same project | `ls **/Migrations 2>/dev/null`; `rg -n "DbUp\|Flyway\|FluentMigrator" --glob '*.csproj'` | major |
| G13 | No `SaveChanges` in a loop | `await _db.SaveChangesAsync()` inside `foreach` | `rg -n "foreach" -A8 --glob '*.cs' \| rg "SaveChangesAsync"` | major |
| G14 | Bulk paths use set-based operations **[EFC8+]** | Load-modify-save loops where `ExecuteUpdateAsync`/`ExecuteDeleteAsync` fits | `rg -n "ExecuteUpdateAsync\|ExecuteDeleteAsync" --glob '*.cs'` vs bulk loops | minor |
| G15 | Raw SQL is parameterized | String concatenation/interpolation into `FromSqlRaw`/`ExecuteSqlRaw`/`SqlQueryRaw` with user input | `rg -n "FromSqlRaw\|ExecuteSqlRaw\|SqlQueryRaw" --glob '*.cs'` | blocker |
| G16 | Transaction boundaries are explicit and minimal | Multi-aggregate writes with no transaction; or a transaction spanning an HTTP call | `rg -n "BeginTransactionAsync\|TransactionScope" --glob '*.cs'` | major |
| G17 | `Find`/`First` results are null-checked before mutation | `var x = await _db.Orders.FindAsync(id); x.Status = …` with no null guard | `rg -n "FindAsync\(\|FirstOrDefaultAsync\(" -A3 --glob '*.cs'` | major |
| G18 | Connection strings come from config/secret store | Literal connection string in `appsettings.json` or code | `rg -n "Server=\|Host=\|Data Source=" --glob '*.json' --glob '*.cs'` | blocker |
| G19 | Unique violations are caught by constraint name and mapped | A bare `catch (DbUpdateException)`; check-then-insert with no unique index behind it | `rg -n "catch \(DbUpdateException" --glob '*.cs'` | major |
| G20 | A sort feeding paging or first/last ends in a unique key | `OrderBy(x => x.CreatedAt).Skip(...)` — rows repeat or vanish across pages | `rg -n "OrderBy" -A3 --glob '*.cs' \| rg "Skip\|Take\|First\|Last"` | major |
| G21 | Each migration runs against the previous release's code | A column dropped or renamed in the release that stops reading it; a non-nullable column added with no default | `rg -n "DropColumn\|RenameColumn\|nullable: false" --glob '**/Migrations/*.cs'` | major |
| G22 | A state change and its event commit together | `SaveChangesAsync` followed by `Publish` with no outbox or retry — a broker blip loses the event | `rg -n "SaveChangesAsync" -A6 --glob '*.cs' \| rg "Publish\|Send"` | major |
| G23 | Every query has an index that serves it, and every index a query | A filter and sort with no composite index behind them (equality columns, then the sort columns ending in the key); a filtered foreign key kept as a bare id with no index; an index no query needs, which only slows writes | `rg -n "HasIndex\(\|\[Index\(" -A3 --glob '*.cs'` compared with the `Where`/`OrderBy` of each query. No plan was read in a static audit: tag it `#inferred` | major |
| G24 | Every list has a limit in the query | A growing table read with no `Take`, in a job as well as behind an endpoint (H5); an export with no period, or neither streamed nor paged; `AsAsyncEnumerable` under `EnableRetryOnFailure`, which reads everything into memory | `rg -n "To(List\|Array)Async\(\|AsAsyncEnumerable\(" -B8 --glob '*.cs'` and read those without `Take` | major |
| G25 | A long list is paged by keyset, in a form the index can seek | `Skip(n)` over a growing table; on PostgreSQL `a < x OR (a = x AND b < y)` instead of a row value (`EF.Functions.LessThan`); on SQL Server the same `OR` without the bound `a <= x` before it | `rg -n "\.Skip\(\|EF\.Functions\.(LessThan\|GreaterThan)" --glob '*.cs'` | major |
| G26 | Every `decimal` column states its own precision | A property with none, stored as `decimal(18,2)` on SQL Server; one default for all of them, which rounds an exchange rate without an error; no test over the model | `rg -n "HasPrecision\|HavePrecision\|\[Precision\|decimal\(\d" --glob '*.cs'` vs `rg -n "decimal\??\s+\w+ \{" --glob '*.cs'` | major |
| G27 | An explicit transaction runs inside the execution strategy | `BeginTransactionAsync` outside `CreateExecutionStrategy().ExecuteAsync` on a context with `EnableRetryOnFailure`: EF throws on its first use; a block that may run twice and does not clear the tracker, or sends an email or a request | `rg -n "EnableRetryOnFailure\|CreateExecutionStrategy\|BeginTransaction" --glob '*.cs'` | blocker |
| G28 | `ExecuteUpdate` and `ExecuteDelete` replace the checks they bypass | No version in the `Where` of a row others write; the affected count ignored; a tracked copy of the same row saved afterwards | `rg -n "Execute(Update\|Delete)" -B6 --glob '*.cs'` | major |
| G29 | A limit over several rows is decided under a lock or in a serializable transaction | "At most N" decided by a count and then an insert: two requests both find a free place; rows locked in a different order in two places | `rg -n "(Count\|Any)Async\(" -A8 --glob '*.cs'` followed by an `Add`; `rg -n "FOR UPDATE\|IsolationLevel" --glob '*.cs'` | major |
| G30 | An index on a table in use is built without blocking writes | A `CreateIndex` with neither `IsCreatedConcurrently()` (PostgreSQL) nor `IsCreatedOnline()` (SQL Server); a concurrent index shipped in the idempotent script, which cannot carry it | `rg -n "CreateIndex\(" -A8 --glob '**/Migrations/*.cs'`; `rg -n -i "concurrently\|online" --glob '**/Migrations/*.cs'` | major |
| G31 | Keys the application makes grow with time | `Guid.NewGuid()` as a key, whose inserts scatter over the index, instead of `Guid.CreateVersion7` **[net9+]** or a database identity | `rg -n "Guid\.NewGuid\(\)\|CreateVersion7" --glob '*.cs'` | minor |
| G32 | Where changes are recorded, the audit entry commits with the change | The entry written after the commit, by a separate call or only to the application's log; an interceptor that overrides only one of `SavingChanges` and `SavingChangesAsync` | `rg -n -i "SaveChangesInterceptor\|SavingChanges\|audit_?(entry\|log\|trail)" --glob '*.cs'` | major |
| G33 | The audit trail has a list of fields it never records | Every property serialized, a password, token, bank account or health field included; a sensitive column added later and missing from the list | Read the code that builds the entry against the audited entities | blocker |
| G34 | A change that goes past the interceptor leaves an audit entry too | `ExecuteUpdate`, `ExecuteDelete`, raw SQL or a bulk load on an audited table with no entry in the same transaction; a complex type (`Money`) missing from the entry, because only `entry.Properties` is read | `rg -n "Execute(Update\|Delete\|Sql)\|BeginBinaryImport\|SqlBulkCopy" --glob '*.cs'` over the audited tables | major |

---

## H — API contract & validation
*Owning skills: `api` and its `references/secure-coding.md` (H16–H20) · `code-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| H1 | Input validated at the boundary | A request DTO reaching domain logic with no FluentValidation validator / DataAnnotations / minimal-API filter; attributes on the request types of a minimal API that never calls `AddValidation()` **[net10]**, so they check nothing | `rg -l "AbstractValidator<" --glob '*.cs'` vs request-DTO count; `rg -n "AddValidation\(" --glob '*.cs'` | major |
| H2 | Errors are `ProblemDetails` (RFC 9457) with a stable `code` and the trace id | Ad-hoc `{ error: "..." }` shapes, or plain strings, per endpoint; a failure the framework writes (401, 404, 429) with no body | `rg -n "ProblemDetails\|AddProblemDetails\|UseStatusCodePages" --glob '*.cs'` | major |
| H3 | Status codes are honest | 200 with an error payload; 500 for a validation failure; 404 vs 403 confusion | Read each endpoint's failure paths | major |
| H4 | No over-posting | The EF entity bound directly as the request body; a price, rate, owner or status the server should look up taken from the request | `rg -n "\[FromBody\] \w+" --glob '*.cs'`, and the request parameters of minimal-API handlers — check the bound type | major |
| H5 | Collection endpoints are bounded | List endpoint with no pagination / no max page size | `rg -n "IEnumerable<\|List<" --glob '*Controller*.cs' --glob '*Endpoints*.cs'` | major |
| H6 | Retryable writes are idempotent | POST/PUT with no idempotency key or natural-key guard, exposed to client retries | Read the write endpoints; `rg -n -i "idempotency-?key" --glob '*.cs'` | major |
| H7 | The OpenAPI document is generated from the code; a second contract version exists only for a breaking change | No OpenAPI, or a document written by hand beside the code; two versions whose handlers are copies. A service with one contract and no version segment conforms (a breaking change in place is H10) | `rg -n "AddSwaggerGen\|AddOpenApi\|MapOpenApi\|MapGroup\(\"/v\d" --glob '*.cs'` | minor |
| H8 | Long operations don't block the request thread | A 30-second job run inline in the request instead of queued | Read the slowest endpoints | major |
| H9 | Health endpoints exist and are anonymous | No `/health`, or health requiring auth (breaks probes) | `rg -n "AddHealthChecks\|MapHealthChecks" --glob '*.cs'` | minor |
| H10 | Breaking contract changes go add, migrate, remove | A DTO or event member renamed, removed or retyped in place; a nullable member made required | `git log -p` over contract types; read event and DTO diffs | blocker |
| H11 | Liveness and readiness are separate, and readiness checks only what the service cannot work without | One health endpoint that checks the database is used as liveness, so an outage restarts every instance; readiness fails with a Redis that is only a cache, or with another team's API | `rg -n "MapHealthChecks\|AddHealthChecks" -A6 --glob '*.cs'` | major |
| H12 | Collections and exports are bounded | No unique sort key; caller-chosen filters or sorts beyond an indexed allow-list; an export with no row ceiling or truncation flag; an empty selector meaning "everything"; CSV cells unguarded against formula injection | Read list and export endpoints | major |
| H13 | Input is normalised and bounded | Blank strings treated as present; a date range or lookback with an open end | Read request validators | major |
| H14 | Every caller has a rate limit, every request a size and a time limit | No limiter; a limit counted by a header the caller writes, or by the proxy's address for everyone; the body left at 30 MB; no request timeout, which ASP.NET Core does not set by itself. A limit in the gateway counts: cite its configuration | `rg -n "AddRateLimiter\|GlobalLimiter\|MaxRequestBodySize\|RequestSizeLimit\|AddRequestTimeouts\|Known(Proxies\|Networks\|IPNetworks)" --glob '*.cs'` | major |
| H15 | CORS names its origins | `AllowAnyOrigin()` on data that is not public; `SetIsOriginAllowed(_ => true)`; an `http` origin outside local | `rg -n "AllowAnyOrigin\|SetIsOriginAllowed\|WithOrigins" --glob '*.cs'` | major |
| H16 | An outgoing URL that came from outside is checked where the connection opens | A URL from a user, a partner or a table given to `HttpClient`; a host compared with `EndsWith`; redirects followed; the address checked first and looked up again by the call | `rg -n "new Uri\(\|Uri\.TryCreate\|ConnectCallback\|AllowAutoRedirect" --glob '*.cs'`, then trace where each URL comes from | blocker |
| H17 | A file name from outside cannot leave its folder | `Path.Combine(root, name)`, where an absolute name replaces the root; a search for `..` instead of resolving; a prefix compared without its closing separator; archive entries unpacked under their own names | `rg -n "Path\.(Combine\|GetFullPath\|Join)\|ExtractToFile\|ZipArchive" --glob '*.cs'` | blocker |
| H18 | An upload is limited, judged by its content and stored under a new name | The caller's `FileName` or `ContentType` decides or names the file; no size limit; stored in a folder the application serves; `DisableAntiforgery()` where a cookie signs the caller in | `rg -n "IFormFile\|\.FileName\|DisableAntiforgery" --glob '*.cs'` | blocker |
| H19 | A webhook is verified before its body is used | No signature check, or one with `==` instead of `FixedTimeEquals`; the body parsed and written again before the check; no signed timestamp with a window; a repeated message id handled twice (D18) | `rg -n -i "webhook\|hmac\|FixedTimeEquals" --glob '*.cs'` | blocker |
| H20 | No personal data in a URL | An email, phone or identity number in a path or query string, which every proxy on the way logs | `rg -n -i "(Map\w+\|Http\w+\|Route)\(\"[^\"]*(email\|phone\|iban)\|FromQuery[^,)]*(email\|phone\|iban)" --glob '*.cs'` | major |

---

## I — Service-side auth
*Owning skills: `auth0`, `cognito` (+ `auth/_shared/{auth0-concepts,oidc-concepts}`) · tenants (I12, I16–I21): `database-code/references/tenancy-and-audit.md` · exploitability → **peer** `qa-security`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| I1 | JWT bearer validates issuer, audience, lifetime, signing key | `ValidateIssuer/ValidateAudience/ValidateLifetime = false`, or `SignatureValidator` short-circuited | `rg -n "TokenValidationParameters" -A12 --glob '*.cs'` | blocker |
| I2 | **Cognito lane:** `ValidateAudience = false` **plus** `token_use == "access"` and a `client_id` allow-list that may not be empty | Audience validated against a Cognito access token (no `aud` → always fails or mis-validates); `token_use` never checked (an ID token replays as an access token); an empty or blank list that lets every client in, or that does not stop the service at start | `rg -n "token_use\|client_id\|ValidateAudience\|AllowedClient" --glob '*.cs'` | blocker |
| I3 | RS256 only | `HS256`/symmetric key accepted | `rg -n "HS256\|SymmetricSecurityKey" --glob '*.cs'` | blocker |
| I4 | `RequireHttpsMetadata = true` outside local | Set `false` unconditionally | `rg -n "RequireHttpsMetadata" --glob '*.cs'` | major |
| I5 | Clock skew capped (~30s, not the 5-minute default) | `ClockSkew` untouched or widened to "fix" clock issues | `rg -n "ClockSkew" --glob '*.cs'` | minor |
| I6 | Authorization is policy-based, not string-branching | `if (user.IsInRole("admin"))` / permission strings compared inline in handlers | `rg -n "IsInRole\(\|HasClaim\(" --glob '*.cs'` | major |
| I7 | Every non-public endpoint carries an explicit policy | `[Authorize]` with no policy where a specific permission/scope is required; `[AllowAnonymous]` beyond health/metrics/discovery and signed webhooks (H19) | `rg -n "\[Authorize\]\|AllowAnonymous\|RequireAuthorization" --glob '*.cs'` | major |
| I8 | Claims are read by the exact name the token carries, custom ones via their full namespaced URI | Bare `tenant_id` lookup that silently returns null; `FindFirst("sub")` while inbound claim mapping is on, which returns null too | `rg -n "FindFirst(Value)?\(\"\|Claims.*==\s*\"\|MapInboundClaims" --glob '*.cs'` | major |
| I9 | M2M tokens cached with a safety margin, and refreshed by one caller at a time | A client-credentials token fetched per outbound call; every waiting call asking for its own when the token expires | `rg -n "client_credentials\|GetTokenAsync\|SemaphoreSlim" --glob '*.cs'` | major |
| I10 | Outbound auth via a `DelegatingHandler` on a typed client | Manual `Authorization` header construction in business code | `rg -n "Headers.Authorization\|Bearer " --glob '*.cs'` | minor |
| I11 | Client secrets only in a secret store | Secret in `appsettings*.json`, source, or a committed `.env` | `rg -ni "client_?secret" --glob '*.json' --glob '*.cs' --glob '*.yml'` | blocker |
| I12 | Tenant isolation enforced server-side | Tenant taken from a request field, the query string or a client header instead of the token claim | `rg -n -i "tenant_?id\|x-tenant" --glob '*.cs'` — trace the source | blocker |
| I13 | Deny by default | No fallback authorization policy and no `RequireAuthorization()` on route groups; a hub or endpoint mapped outside the protected group | `rg -n "FallbackPolicy\|RequireAuthorization\|MapHub" --glob '*.cs'` | blocker |
| I14 | Row ownership is enforced in the query the service returns | An unscoped `IQueryable` exposed to filtering or paging; ownership checked after paging; an admin bypass inside the ownership predicate; no test that a second caller cannot see the first one's rows | Read every list/get service method and its tests | blocker |
| I15 | Test-only and fault-injection endpoints are off in production | A simulator, seed or fault endpoint mapped unconditionally or anonymous | `rg -n "Map(Get\|Post\|Put\|Delete)\(\"[^\"]*(test\|simulat\|fault\|seed)" -i --glob '*.cs'` | blocker |
| I16 | Every tenant-owned entity has the tenant filter, and a test over the model proves it | An entity with a tenant column and no filter; the tenant copied into a local variable while the model is built, which makes it the first caller's for everyone; `AddDbContextPool` on a context that holds the tenant | `rg -n "HasQueryFilter\|AddDbContextPool" --glob '*.cs'` vs the entities `rg -l "TenantId" --glob '*.cs'` finds | blocker |
| I17 | The tenant is the first column of every index, the unique ones included | An index that starts with another column; a unique index without the tenant, so two tenants cannot use one name | `rg -n "HasIndex\(\|\[Index\(" -A3 --glob '*.cs'` on tenant-owned entities | major |
| I18 | The tenant is checked on writes too | `Update(entity)` on an entity built from a request, which takes over another tenant's row by its id: the tenant is no concurrency token and no guard runs in `SaveChanges`; a child accepted under another tenant's parent | `rg -n "\.(Update\|Attach)\(\|SavingChanges\|IsConcurrencyToken" --glob '*.cs'` | blocker |
| I19 | A job or consumer sets the tenant for each item, and a scope without one fails | A message that names no tenant; "no tenant" read as all tenants or as a default one; one scope that works through several tenants | `rg -n "Create(Async)?Scope\(" -A6 --glob '*.cs'`, then read who sets the tenant | blocker |
| I20 | Nothing steps over the tenant filter in silence | `IgnoreQueryFilters()` that names no filter, which drops the tenant's too (before EF Core 10 it always does); `SqlQuery`, `ExecuteSql` or `COPY`, which know no filters, with no tenant condition of their own | `rg -n "IgnoreQueryFilters\(\)\|SqlQuery\|ExecuteSql\|BeginBinaryImport\|SqlBulkCopy" --glob '*.cs'` | blocker |
| I21 | Row-level security, where it is the second barrier, binds the service's own role | The service connects as a superuser, with `BYPASSRLS`, or as the owner without `FORCE`: the policies are ignored without a word; `current_setting(…, true)`, where a missing tenant looks like an empty table; a session setting behind PgBouncer in transaction mode | `rg -n "ROW LEVEL SECURITY\|CREATE POLICY\|current_setting\|set_config\|BYPASSRLS" --glob '*.cs' --glob '*.sql'` | major |

---

## J — Error handling & resilience
*Owning skills: `code-review` · `concurrency` (J6–J8, J10, J12, J13)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| J1 | No swallowed exceptions | `catch (Exception) { }` / `catch { return default; }` — failure passes silently | `rg -n "catch\s*(\(\w+( \w+)?\))?\s*\{\s*\}" --glob '*.cs'`; `rg -n "catch" -A3 --glob '*.cs' \| rg "return (default\|null);"` | major |
| J2 | Specific exception types caught | `catch (Exception ex)` wrapping a block with three distinct failure modes | `rg -n "catch \(Exception" --glob '*.cs'` | major |
| J3 | No re-throw that loses the stack trace | `catch (Exception ex) { throw ex; }` | `rg -n "throw ex;" --glob '*.cs'` | major |
| J4 | One global exception handler maps to `ProblemDetails` | Try/catch repeated in every controller action; an `IExceptionHandler` that returns `true` and logs nothing: from .NET 10 the middleware does not log it either | `rg -n "IExceptionHandler\|UseExceptionHandler\|ExceptionFilter" --glob '*.cs'` | major |
| J5 | Internals never leak in responses | `ex.Message`/`ex.ToString()`/stack trace returned to callers | `rg -n "ex\.Message\|ex\.ToString\(\)\|StackTrace" --glob '*.cs'` — check response paths | major |
| J6 | Outbound calls have timeouts | `HttpClient` with the default 100s and no per-request timeout | `rg -n "AddHttpClient" -A6 --glob '*.cs'` | major |
| J7 | Retry/circuit-breaker on remote dependencies (Polly / `AddStandardResilienceHandler`) | No resilience policy on a chatty downstream dependency | `rg -n "AddStandardResilienceHandler\|AddPolicyHandler\|Polly" --glob '*.cs' --glob '*.csproj'` | major |
| J8 | Retries only on idempotent operations | A blind retry policy wrapping a non-idempotent POST; `AddStandardResilienceHandler`, which repeats a `POST` by default, without `DisableForUnsafeHttpMethods()` | `rg -n "Retry\|AddStandardResilienceHandler\|DisableForUnsafeHttpMethods" -B4 --glob '*.cs'` | major |
| J9 | Exceptions aren't control flow | Expected validation failures thrown and caught as flow | Read validation paths | minor |
| J10 | Graceful shutdown honoured | `IHostApplicationLifetime`/token ignored by background work; a worker that stops with items in its queue, neither finished nor counted in a log line; a `ShutdownTimeout` as long as the pod's grace period | `rg -n "BackgroundService\|ExecuteAsync\(CancellationToken\|StopAsync\|ShutdownTimeout" -A10 --glob '*.cs'`; `rg -n "terminationGracePeriodSeconds" --glob '*.yml' --glob '*.yaml'` | minor |
| J11 | Fixes remove the cause | A catch returning a default, a retry around a deterministic failure, a relaxed validator or a fallback that hides missing data; a deliberate workaround with no label, owner, metric or removal condition | `rg -n "catch[^{]*\{\s*return (default\|null\|0\|false)" -U --glob '*.cs'` | major |
| J12 | Every wait ends before the wait around it, retries counted | A command timeout, or (retries + 1) × timeout, longer than the request's limit; an attempt, the total and the client not in rising order; retries in the client, in its caller and in the gateway at once | `rg -n "Command ?Timeout\|EnableRetryOnFailure\|AttemptTimeout\|TotalRequestTimeout\|RequestTimeoutPolicy" --glob '*.cs' --glob '*.json' --glob '*.yml'` | major |
| J13 | `HttpClient.Timeout` is set after the resilience handler | A timeout set before `AddStandardResilienceHandler`, which makes it infinite: the value is lost, and nothing limits reading the body | `rg -n "AddStandardResilienceHandler\|\.Timeout = " --glob '*.cs'` and read the order | major |

---

## K — Configuration & secrets
*Owning skills: `pattern-writer`, `code-review` · `performance` (K9) · `money-and-time` (K10) · `api/references/secure-coding.md` (K11)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| K1 | No secrets in source or `appsettings*.json` | Connection strings with passwords, API keys, client secrets, tokens committed | `rg -ni "password=\|secret\|apikey\|api_key\|Bearer [A-Za-z0-9]" --glob '*.json' --glob '*.cs' --glob '*.yml'` | blocker |
| K2 | Secrets come from env vars + a secret store | The service reads a secret from a file checked into the repo | `rg -n "AddUserSecrets\|AddKeyVault\|AddSecretsManager\|GetEnvironmentVariable" --glob '*.cs'` | major |
| K3 | Typed options with validation | `IOptions<T>` registered without `ValidateDataAnnotations()`/`ValidateOnStart()`, so bad config fails at first use | `rg -n "AddOptions<\|Configure<" -A3 --glob '*.cs'` | major |
| K4 | Environment-specific config is layered, not branched in code | `if (env == "Production")` deciding behaviour inside services | `rg -n "IsProduction\(\)\|IsDevelopment\(\)" --glob '*.cs'` outside startup | minor |
| K5 | No hardcoded URLs / hosts / ports | Literal `https://api.internal…` in a service | `rg -n "https?://" --glob '*.cs'` | major |
| K6 | Feature toggles read through config, not recompiled constants | `const bool UseNewFlow = true` | `rg -n "const bool" --glob '*.cs'` | minor |
| K7 | Config keys are consistent and namespaced | Three spellings of the same section across projects | `rg -o "\"[A-Z]\w+:[A-Za-z:]+\"" --glob '*.cs' \| sort -u` | nit |
| K8 | Options are validated for shape and limits are clamped | Options checked for presence only; a URL that is not absolute; an interval or batch size of zero that spins a loop | `rg -n "ValidateOnStart\|ValidateDataAnnotations\|IValidateOptions" --glob '*.cs'` | major |
| K9 | The connection pool is a share of the server's limit | No maximum in the connection string: 100 for each replica, so a few replicas pass `max_connections`; two connection strings that differ in one option, which make two pools | `rg -n -i "max(imum)? pool size" --glob '*.json' --glob '*.yml' --glob '*.yaml' --glob '*.cs'` × the replicas in the deployment, one more during a rollout | major |
| K10 | A time zone is an IANA id, checked at start | An offset (`+02:00`) in the settings; an id first looked up inside a request; an Alpine or chiseled image without time zone data | `rg -n "FindSystemTimeZoneById\|TimeZone" --glob '*.cs' --glob 'appsettings*.json'`; the runtime image in the `Dockerfile` | major |
| K11 | Where the service issues a cookie or a protected value, its Data Protection keys are shared, stored and encrypted | No `PersistKeysTo…` in a container, so each restart signs everyone out and replicas refuse each other's values; keys stored with no `ProtectKeysWith…`; no `SetApplicationName`. A service that takes only bearer tokens needs none of it | `rg -n "AddDataProtection\|PersistKeysTo\|ProtectKeysWith\|IDataProtector\|AddCookie" --glob '*.cs'` | major |

---

## L — Observability
*Owning skills (bundled in this plugin): `observability/opentelemetry-dotnet`, `observability/structured-logging-dotnet` · agent sibling: `observability-engineer-dotnet`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| L1 | The service emits telemetry at all | No OTel, no structured logging — only `Console.WriteLine` / default MEL console | `rg -n "OpenTelemetry\|Serilog" --glob '*.csproj'` | major |
| L2 | Structured logging uses **message templates**, never interpolation | `_logger.LogInformation($"Order {id} created")` — destroys the structured field | `rg -n "Log(Information\|Warning\|Error\|Debug\|Critical)\(\\$\"" --glob '*.cs'` | major |
| L3 | `ILogger<T>` injected; the static logger only in host setup | `Serilog.Log.Information(...)` in service code | `rg -n "Log\.(Information\|Error\|Warning)\(" --glob '*.cs'` | minor |
| L4 | Exceptions passed as the exception parameter | `_logger.LogError(ex.ToString())` — loses structure and stack | `rg -n "LogError\(ex\.ToString\|LogError\(\\\$?\"" --glob '*.cs'` | major |
| L5 | **Bounded metric cardinality** — per-record ids are span attributes, never metric labels/tags | `order.id` / `user.id` / a trace id as a counter or histogram tag — explodes the series count | `rg -n "\.Add\(1,\|RecordHistogram\|Record\(" -A3 --glob '*.cs'`; `rg -n "new KeyValuePair<string, object" --glob '*.cs'` | blocker |
| L6 | **The Collector is the seam** — no exporter pointing straight at Tempo/Prometheus/Loki | `AddOtlpExporter` configured with a backend URL instead of the Collector; a Prometheus scrape endpoint standing in for the pipeline; a Loki sink in the app where a Collector or a forwarder exists | `rg -n "OtlpExporter\|Grafana\.Loki\|Endpoint = \|OTEL_EXPORTER_OTLP_ENDPOINT" --glob '*.cs' --glob '*.json' --glob '*.yml'` | major |
| L7 | One `ActivitySource` per subsystem, `static readonly`, reused; one `Meter` per subsystem, created once | A new `ActivitySource`, or a meter and its instruments, constructed per call or per request (where a meter comes from is L17) | `rg -n "new ActivitySource\(\|new Meter\(\|\.Create(Counter\|Histogram\|UpDownCounter)" --glob '*.cs'` | major |
| L8 | Span names are operation names, not data | `order.process.42` / a name built by interpolation | `rg -n "StartActivity\(\\\$?\"" --glob '*.cs'` | major |
| L9 | Error spans are marked | Exception path with no `SetStatus(ActivityStatusCode.Error)` and no `Activity.AddException` **[net9+]**. On net8 `RecordException` is the only form; from net9 it is obsolete | `rg -n "SetStatus\|AddException\(\|RecordException\(" --glob '*.cs'` vs catch blocks | major |
| L10 | Logs correlate to traces | No `TraceId` field in the written line, so it can't be pivoted to its trace. Serilog reads the ids itself: the output format has to write them, and `Serilog.Enrichers.Span` is deprecated | `rg -n "TraceId\|@tr\b\|CompactJsonFormatter\|ExpressionTemplate\|Enrichers\.Span" --glob '*.cs' --glob '*.json' --glob '*.csproj'` | major |
| L11 | Health/metrics/swagger excluded from instrumentation | `/health` dominating traces and sampling | `rg -n "Filter = \|FilterHttpRequestMessage\|RequestFilter" --glob '*.cs'` | minor |
| L12 | Sampling configured for production | `AlwaysOnSampler` in production | `rg -n "AlwaysOnSampler\|SetSampler\|TraceIdRatioBased" --glob '*.cs'` | major |
| L13 | Log levels sane; no PII/secrets in logs | `Debug`/`Verbose` as the production minimum; whole request DTOs, tokens, or card numbers logged; an email, phone or name as plain text, where a type that hides its value would keep it out of every line | `rg -n "MinimumLevel\|\"Default\": \"Debug\"" --glob '*.cs' --glob '*.json'`; `rg -n "\{@?(Email\|Phone\|Name\|Iban\|Token\|Request)" --glob '*.cs'`; read the widest log calls | blocker |
| L14 | Loki labels stay low-cardinality | `order_id`/`user_id` configured as Loki **labels** rather than JSON fields | `rg -n "Labels\|labels:" --glob '*.json' --glob '*.yml'` | major |
| L15 | Trace context propagated across async boundaries | Queue/bus messages published with no `traceparent` injected — the trace breaks at the hop | `rg -n "Propagators\|Inject\(" --glob '*.cs'` vs publish sites | major |
| L16 | OTel package versions pinned as one train | Instrumentation packages at a different major than `OpenTelemetry` core | `rg -n "OpenTelemetry.*Version" --glob '*.csproj' --glob '*.props'` | minor |
| L17 | Meters come from `IMeterFactory`; silent skips are counted | `new Meter(` in application code [net8+]; an item skipped with no metric and no log | `rg -n "new Meter\(" --glob '*.cs'`; `rg -n "continue;" -B3 --glob '*.cs'` | minor |

---

## M — Testability & unit tests
*Owning skills: `unit-testing` (M7–M9, and the constructive half of M2) · `code-review` (M1–M6) · the **contract/integration/E2E** suite → **peer** `qa-api-dotnet` / `qa-dotnet:standards-audit`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| M1 | Every public API has a contract test | Endpoints with no test project reference at all | `ls **/*Tests.csproj`; compare endpoint list with test coverage | major |
| M2 | Seams are injectable/fakeable | `DateTime.Now`/`Guid.NewGuid()`/`Environment.*` called directly in logic — untestable time and identity | `rg -n "DateTime\.(Now\|UtcNow)\|Guid\.NewGuid\(\)" --glob '*.cs'` | major |
| M3 | No test-only hooks in production code | `if (env == "Test")` branches, `internal` back doors used only by tests without `InternalsVisibleTo` discipline | `rg -n "IsTest\|\"Test\"\|InternalsVisibleTo" --glob '*.cs' --glob '*.csproj'` | major |
| M4 | Business logic is reachable without HTTP | All logic inside controller actions, so nothing can be tested below the transport | Read 2–3 controllers | major |
| M5 | Static/sealed choices don't block test doubles | Sealed concrete with no interface where a test must substitute it | Cross-reference E6 findings with test needs | minor |
| M6 | Integration tests can run against a real dependency | No `WebApplicationFactory`/Testcontainers path — only mocks all the way down | `rg -n "WebApplicationFactory\|Testcontainers" --glob '*.cs' --glob '*.csproj'` | minor |
| M7 | Logic-bearing types have unit tests | Handlers, strategies, resolvers, decorators, calculators, validators, mappers with no test class — per `unit-testing`'s selection matrix | List logic-bearing types, compare with `rg -l "Tests" --glob '*Tests.cs'`; spot-check 3 handlers/strategies | major |
| M8 | The unit-test project stays in-process | `WebApplicationFactory`, Testcontainers, or a real connection string inside a project named `*.UnitTests`/beside the unit fixtures — the fence has moved | `rg -n "WebApplicationFactory\|Testcontainers\|ConnectionString" --glob '*UnitTests*'` | major |
| M9 | No assertion-free or in-memory-DB "unit" tests | A `[Test]` whose body only exercises code, or `UseInMemoryDatabase` standing in for a repository test (a false-negative machine) | `rg -n "UseInMemoryDatabase" --glob '*.cs'`; scan fixtures for bodies with no `Assert`/`Received`/`Should` | major |
| M10 | Every new test was seen failing; a fix ships its regression test | A bug-fix change with no test that fails without it; a test that passes with the guarded line deleted | Read the change's tests against its diff | major |

---

## N — Project structure, type safety & comments
*Owning skills: `pattern-guide`, `pattern-writer`, [`code-review`](../../code-review/SKILL.md) (N9–N12)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| N1 | Consistent project topology | Half the solution layered, half vertical-slice, no stated convention | `ls **/*.csproj`; read the folder tree | minor |
| N2 | One type per file; namespace matches folder | Several public types in one file; namespace drift | `rg -c "^(public\|internal) (sealed )?(class\|record\|interface)" --glob '*.cs' \| rg -v ":1$"` | minor |
| N3 | No god file | A 1000-line service or `Program.cs` doing everything | `find . -name '*.cs' -not -path '*/obj/*' -exec wc -l {} + \| sort -rn \| head` | minor |
| N4 | Nullability honoured, not suppressed | `#nullable disable` sprinkled to quiet warnings | `rg -n "#nullable disable" --glob '*.cs'` | major |
| N5 | No `dynamic` / `object` where a type exists | `dynamic` in a contract or handler | `rg -n "\bdynamic\b" --glob '*.cs'` | major |
| N6 | Primary constructors / records used where they reduce noise **[net8+]** | Hand-rolled backing-field ctor boilerplate everywhere | `rg -n "private readonly \w+ _\w+;" --glob '*.cs'` | nit |
| N7 | No dead code / commented-out blocks shipped | Large commented-out regions, unused classes | `rg -n "^\s*//\s*(public\|private\|var\|await)" --glob '*.cs'` | nit |
| N8 | Analyzer/style config committed | No `.editorconfig`, so style is argued in review instead of enforced | `ls .editorconfig` | minor |
| N9 | No inline comments inside method bodies | Step markers (`// validate input`, `// now save`), a line restating the line below, banner comments, leftover `TODO`/`FIXME` with no ticket | `rg -n "^\s+//" --glob '*.cs'` then read the hits that sit inside a body — a hit is never a finding | minor |
| N10 | XML doc only where the name genuinely cannot carry the meaning | `/// <summary>Gets the user id.</summary>` on a property; `///` blocks on DTOs, records, expression-bodied members, assign-only ctors, `override`s | `rg -n -B1 "^\s*/// <summary>" --glob '*.cs'` — check what each sits above | minor |
| N11 | Surviving comments are true and load-bearing | A comment describing behaviour the method no longer has — the comment is the defect, and deletion is the fix | Read the code around every comment N9/N10 surfaced; grep cannot decide this one | major |
| N12 | Suppressions carry their justification | `#pragma warning disable` or `[SuppressMessage]` with no `Justification` and no reason recorded | `rg -n "#pragma warning disable\|SuppressMessage" --glob '*.cs'` | minor |
| N13 | Every row of the `## Enforced by the build` table in `dotnet-lint.md` (the project's copy in `.claude/rules/be-dotnet/`) is on at error level | A table id missing from `.editorconfig` or `.globalconfig`, or set below `error`; a `BannedSymbols*.txt` no project references; `<Nullable>` missing. Major when a row was turned off to pass a gate | `rg -n "dotnet_diagnostic\.\w+\.severity" -g '.editorconfig' -g '.globalconfig'`; `rg -n "BannedSymbols\|Analyzers" -g '*.csproj' -g '*.props'`; compare each id with the table | minor |

**N9–N12 are the audit face of [`engineering/code-comments`](../../../../../engineering/code-comments/SKILL.md)** — read it for the rule, the complex-flow test that earns XML doc, the never-comment trivia list, and the family-vs-per-finding reporting split (N9 is one family with a count and 3–5 cited sites; each **N11** stale comment is its own finding). Two local notes: attributes, serializer/OpenAPI annotations, and analyzer directives are **not** comments, and **N7 already owns commented-out code** — don't double-file it.

---

## O — Caching
*Owning skill: `caching` · the rule file `dotnet-caching.md`, one row for each of its rules · Redis itself → `data/redis`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| O1 | Only a repeated read with a measured cost and an accepted age is cached | A cache in front of a query that lacks its index (G23); a key that never repeats within its lifetime; nobody can say how old the value may be | Read each cached read with its query; where nobody states the cost or the age, tag it `#inferred` | major |
| O2 | Data goes through `HybridCache`, or through the one cache the project already uses | `IMemoryCache.GetOrCreateAsync`, which runs the fill once for each concurrent caller, or bytes by hand in `IDistributedCache`, with no reason; two cache APIs side by side | `rg -n "HybridCache\|IMemoryCache\|IDistributedCache\|IFusionCache" --glob '*.cs'` | minor |
| O3 | The key names everything the value depends on | A key without the tenant, or without the user or culture where the value differs by them: one tenant gets another's data | `rg -n "GetOrCreate(Async)?\(\|GetOrSet\|StringSet\|SetAsync\(" -A4 --glob '*.cs'` and compare each key with the arguments of its fill | blocker |
| O4 | One place builds the key; it starts with a version of the value's shape and holds no free text from a request | The same key spelled in the reader and in the writer; a changed DTO read back in its old shape during a rollout; a search text in the key, a new entry for each | the search of O3; `rg -n "Remove(ByTag)?Async\(" --glob '*.cs'` and compare the strings | major |
| O5 | Every entry states its lifetime, and the age it promises stands beside it | The library's default lifetime; a sliding expiration that never ends; `LocalCacheExpiration` taken for the promised age, which is `Expiration` | `rg -n "HybridCacheEntryOptions\|AbsoluteExpiration\|SlidingExpiration" --glob '*.cs'` | major |
| O6 | Invalidation runs after the commit, on every path that changes the data | A removal before `SaveChangesAsync` or inside the transaction, where a reader puts the old value back; a job, an import or an `ExecuteUpdate` that removes nothing; the new value written into the cache instead of a removal | `rg -n "RemoveAsync\(\|RemoveByTagAsync\(\|EvictByTagAsync\(" -B8 --glob '*.cs'`; list every write to the cached table | major |
| O7 | Entries are removed by key where several replicas run | `RemoveByTagAsync` with more than one replica: another one may accept the old Redis entry until `Expiration`. Conforms where the promised age is `Expiration` anyway | `rg -n "RemoveByTagAsync" --glob '*.cs'` and the replicas in the deployment | major |
| O8 | A failed invalidation is logged and does not fail the write that succeeded | A Redis error after the commit that answers `500`; the request's token passed to the removal, so a client that leaves keeps the old value alive | the hits of O6: read what surrounds each one | major |
| O9 | A value that decides a write is read from the database | A balance, stock level or price taken from the cache in the handler that charges, reserves or orders | Trace the callers of each cached read; a write handler among them is the finding | blocker |
| O10 | Access is checked before the cache is read | The permission or ownership check inside the fill, which a hit never runs; a cached authorization decision with no short, stated lifetime | Read what stands before each cached read, and what is inside its fill | blocker |
| O11 | No secret, token, EF entity or failed result in a cache | An access token written to Redis; an entity that comes back untracked and without its private members; a `null` or an error kept as the answer for the whole lifetime | `rg -n "HybridCache\|IDistributedCache\|IMemoryCache" --glob '*.cs'` and read the cached type | major |
| O12 | A fill holds nothing of one request | A lambda that captures a scoped service, a `DbContext` or `HttpContext`, or reads the tenant from the scope: the fill serves several callers and outlives the first. The caller's token used in it instead of the fill's own | the search of O3: read what each lambda captures | major |
| O13 | The service answers with Redis down | Default timeouts, which make every miss wait for seconds; `AbortOnConnectFail` left on; a readiness check on a Redis that is only a cache (H11) | `rg -n "AbortOnConnectFail\|ConnectTimeout\|AsyncTimeout\|AddRedis\(\|AddStackExchangeRedisCache" --glob '*.cs'`; the connection string | major |
| O14 | Output caching only for a response equal for every caller, placed after authorization | `UseOutputCache()` before `UseAuthentication()` or `UseAuthorization()`, which answers anyone; a policy that caches for signed-in callers; the query parameters that vary it not named | `rg -n "UseOutputCache\|UseAuthorization\|CacheOutput\|OutputCache\(\|SetVaryByQuery" --glob '*.cs'` | blocker |
| O15 | Each cache counts its reads and fills, tagged with its name | No hit ratio, so nobody knows whether the cache helps; the key or the tenant as a tag (L5) | `rg -n "cache\.(reads\|fills\|hits\|misses)" --glob '*.cs'` | minor |
| O16 | Each cached value has its tests | No test for one fill with concurrent callers, for two tenants kept apart, or for a write followed by the new value; a substitute for `HybridCache`, which proves none of them | `rg -l "HybridCache\|AddHybridCache" --glob '*Tests.cs'` | major |

---

## Section index — for the report's applicability matrix

| Letter | Section | Conditional? |
|---|---|---|
| A | Build health, TFM & version lane | always |
| B | Pattern application | always (B3 and B6 need handlers) |
| C | Dependency injection & composition | always |
| D | Async & concurrency | always |
| E | State & immutability | always |
| F | Layering & boundaries | always |
| G | Persistence (EF Core mechanics) | EF Core present |
| H | API contract & validation | service exposes HTTP |
| I | Service-side auth | auth wiring present, or several tenants in one database (I12, I16–I21) |
| J | Error handling & resilience | always |
| K | Configuration & secrets | always |
| L | Observability | always — **absence is L1**, not N/A |
| M | Testability & unit tests | always |
| N | Project structure, type safety & comments | always |
| O | Caching | a cache is used |
