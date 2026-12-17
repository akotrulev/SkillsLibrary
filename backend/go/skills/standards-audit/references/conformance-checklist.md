# be-go Conformance Checklist — the 15 sections

The audit's spine. Section letters and check numbers are **permanent** — a finding is `<letter><n>` (`C9`, `F20`) and keeps that ID across every round, forever. Never renumber; append new checks at the end of a section with the next free number.

**Contents:** A — Build health & version lane · B — Errors · C — Concurrency & context · D — State, types & zero values · E — Layering, simplicity & module boundaries · F — Persistence · G — API · H — Contracts & generated code · I — Jobs · J — Money · K — Tests · L — Config · M — Lint & module hygiene · N — Observability · O — Comments · Section index — for the report's applicability matrix

**How to read a row.** *Check* = the invariant. *Violation looks like* = what disqualifies it. *Find it with* = a mechanical lead (a hit is never a finding — read the code). *Sev* = the default severity; adjust for real impact and say why. Every row restates one rule of the nine be-go rule files (`.claude/rules/be-go/`, else `backend/go/skills/rules/`): `go.md` (A–E, N, O), `go-persistence.md` (F), `go-api.md` (G), `go-contracts.md` (H), `go-jobs.md` (I), `go-money.md` (J), `go-tests.md` (K), `go-config.md` (L), `go-lint.md` (M). The rule file wins over a row.

**Recipes** use `git grep`, which reads only tracked files — so `vendor/`, build output and anything ignored are skipped. In a table cell `\|` is a literal `|` (alternation under `-E`); paste it as `|`. Two pathspec shorthands stand after `--`:

- `<prod>` = `'*.go' ':!*_test.go' ':!*.gen.go' ':!*.sql.go'` — hand-written production code; a hit in generated code is never a finding.
- `<test>` = `'*_test.go'`.

```bash
git grep -nE '<pattern>' -- <prod>             # the shape every recipe below uses
git grep -nE '<pattern>' -- '*.sql'            # SQL and migrations
git grep -nE '<pattern>' -- '*.golangci.y*ml'  # lint config
```

A row that says *opt-in run* executes the project's code or tools (`go test`, `go vet`, `golangci-lint`, `govulncheck`): run it only when the audit's user opted in, and otherwise read CI's config and recent runs.

**The version lane gates everything.** Go **1.27 primary / 1.26 supported**; a `go` line below 1.26 is flagged and never targeted. A form the `go` line lacks is never proposed as a fix and its absence is never a finding.

**Owning skills:** [`patterns`](../../pattern-guide/SKILL.md) · [`patterns-apply`](../../pattern-writer/SKILL.md) · [`persistence`](../../database-code/SKILL.md) · [`unit-testing`](../../unit-testing/SKILL.md) · [`concurrency`](../../concurrency/SKILL.md) · [`performance`](../../performance/SKILL.md) · [`money`](../../money/SKILL.md) · [`conventions-review`](../../code-review/SKILL.md) · [`rules`](../../rules/SKILL.md) · `backend/_shared/{pattern-guide,code-review}` · the bundled `observability/{opentelemetry-go,structured-logging-go}`.

---

## A — Build health & version lane
*Owning skills: `rules` (`go.md`, `go-lint.md`), `conventions-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| A1 | The module builds and vets clean | Red on arrival — build errors, `go vet` findings treated as noise | Opt-in run: `go build ./... && go vet ./... && go vet -tags integration ./...`; otherwise read CI config and recent failures. Report as arrival state | major |
| A2 | One `go` line across the modules (or a deliberate, documented split) | `go 1.24` in one module and `go 1.27` in another with no migration plan; the audit cannot pick one lane | `git ls-files -- '*go.mod' '*go.work'`; `git grep -nE '^(go\|toolchain) ' -- '*go.mod' '*go.work'` | major |
| A3 | The `go` line is supported | A `go` line below 1.26 | same as A2 | major |
| A4 | The `go` and `toolchain` lines are never raised as a side effect | A feature commit whose `go.mod` diff moves the `go` line because `go get` of a dependency needed a newer Go | `git log -p --format='%h %s' -- '*go.mod' \| grep -nE '^[0-9a-f]{7,} \|^[+-](go\|toolchain) '` — a `go` line change inside a commit that is not about the toolchain | major |
| A5 | No form the `go` line lacks | The standard `uuid` package, `httptest.NewTestServer` or `synctest.Sleep` on a `go 1.26` line (they need 1.27), `errors.AsType` or `WaitGroup.Go` below their release | `git grep -nE '"uuid"\|httptest\.NewTestServer\|synctest\.Sleep\|errors\.AsType\|\.Go\(func' -- '*.go'` against the A2 line | blocker |
| A6 | The whole gate runs on CI | CI skips `go vet`, `golangci-lint run`, `go test -race`, `go mod tidy -diff`, `govulncheck` or the generated-code check | `git grep -nE 'go test\|golangci-lint\|go vet\|govulncheck\|tidy -diff\|git diff --exit-code' -- '.github' '.azuredevops' 'azure-pipelines*.yml' 'Makefile' '*.yml' '*.yaml'` | major |

---

## B — Errors
*Owning skills: `patterns` (error values), `conventions-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| B1 | No error is ignored | `_ = f()` on an error, an unchecked `Close`, an empty `if err != nil {}`; where the error decides money, authorization or deletion it is a blocker | `git grep -nE '^\s*_ (=\|:=) \|^\s*_, _ (=\|:=) ' -- <prod>`; `git grep -nE '^\s*(defer )?[A-Za-z.]+\.Close\(\)$' -- <prod>`; `git grep -nE -A1 'if err != nil \{$' -- <prod> \| grep -E -- '-\s*\}$'`; opt-in `golangci-lint run --enable-only errcheck` | major |
| B2 | Errors are wrapped with `%w` and say what was attempted | `fmt.Errorf("…: %v", err)` or a bare `return err` through three layers | `git grep -nE 'fmt\.Errorf\(.*%[vs].*\berr\b' -- <prod>` | major |
| B3 | An error is tested with `errors.Is` or `errors.As`, never `==` on a wrapped error or by its message | `err == ErrNotFound`, `err.Error() == "…"`, `strings.Contains(err.Error(), …)` | `git grep -nE '\berr (==\|!=) [A-Za-z.]*Err\|err\.Error\(\) (==\|!=)\|strings\.Contains\(err\.Error' -- <prod>` | major |
| B4 | An error is handled or returned, never both | A function that logs an error and then returns it, so the mapper logs it again | `git grep -nE -A3 'slog\.(Warn\|Error)(Context)?\(' -- <prod> \| grep -E -- '-\s*return .*err'` | major |
| B5 | A sentinel for a condition callers branch on; a typed error where the caller needs fields | `return errors.New("not found")` inline, so no caller can match it | `git grep -nE 'return .*errors\.New\(' -- <prod>` — the hits not declared as a package `var Err…` | minor |
| B6 | Error text is lower-case, has no trailing period and carries no secret or request body | `errors.New("Invalid token.")`; an error that embeds a token, connection string or body | `git grep -nE '(errors\.New\|fmt\.Errorf)\("[A-Z]\|(errors\.New\|fmt\.Errorf)\("[^"]*\."\)' -- <prod>`; read the error text that wraps config or a request | minor |
| B7 | A typed nil is never returned as an `error` | `func f() error { var e *MyErr; return e }`, or a function returning `*MyErr` assigned to an `error` | `git grep -nE 'var [a-z]+ \*[A-Za-z.]*Err(or)?$\|^func .*\) \*[A-Za-z]*Err(or)? \{' -- <prod>` | major |
| B8 | `panic` only for a programmer error at start-up; one `recover` at the HTTP edge and one at the top of each goroutine; a library never lets a panic cross its API | `panic(err)` on a runtime failure; a `recover` that swallows the value | `git grep -nE '\bpanic\(\|\brecover\(\)' -- <prod>` | major |
| B9 | A fix removes the cause: no `recover`, `_ =` or early `return nil` that turns a failure into a value | `if err != nil { return nil }`; a retry around a deterministic failure; a relaxed validator; a deliberate workaround with no label, owner, metric or removal condition | `git grep -nE -A1 'if err != nil \{$' -- <prod> \| grep -E -- '-\s*return (nil\|0\|false\|"")$'`; `git grep -niE 'workaround\|temporary\|hack' -- <prod>` | major |

---

## C — Concurrency & context
*Owning skills: `concurrency`, `conventions-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| C1 | `ctx context.Context` is the first parameter | `func Load(id string, ctx context.Context)` | `git grep -nE 'func .*\([^)]*[a-z]+ [^,)]+, ctx context\.Context' -- <prod>` | major |
| C2 | A `context.Context` is never stored in a struct | A struct field `ctx context.Context` | `git grep -nE 'ctx +context\.Context' -- '*.go'` on a struct field (an indented line, not a `func` signature); opt-in `golangci-lint run --enable-only containedctx` | major |
| C3 | The request's context reaches every call that takes one | `context.Background()` or `context.TODO()` in request code; a new context built in a loop from the previous one | `git grep -nE 'context\.(Background\|TODO)\(\)' -- <prod>` — each outside `main` and the shutdown path is a hit | major |
| C4 | Every outbound call runs under `context.WithTimeout`, and `cancel` is always called | A `WithTimeout` whose `cancel` is dropped or called on one path only | `git grep -nE -A2 'context\.With(Timeout\|Cancel\|Deadline)\(' -- <prod> \| grep -vE 'defer cancel\(\)'`; opt-in `go vet ./...` (`lostcancel`) | major |
| C5 | The `*http.Client` has its own `Timeout` as the second line | `&http.Client{}` or a client with a transport and no `Timeout` | `git grep -nE -A4 'http\.Client\{' -- <prod>` — no `Timeout:` in the literal | major |
| C6 | `context.WithoutCancel` only for work that outlives the request, with a named owner that waits for it and a timeout of its own | `WithoutCancel(ctx)` in a handler with a bare `go` beside it | `git grep -n 'WithoutCancel' -- '*.go'` — read for a named owner beside each | major |
| C7 | Context values carry request-scoped ids only, under an unexported key type | A dependency, logger or option in `context.WithValue`; a `string` key | `git grep -nE 'context\.WithValue\(' -- <prod>` | major |
| C8 | Shutdown drains on a fresh timeout context, never the signal context that is already cancelled | `srv.Shutdown(ctx)` with the `signal.NotifyContext` context | `git grep -nE -B4 '\.Shutdown\(' -- <prod>` | major |
| C9 | Every goroutine has an owner that waits for it, can stop it and sees its error (`errgroup` with `SetLimit`, or `WaitGroup.Go`) | A bare `go f()` in a handler — nothing waits and a panic there ends the process | `git grep -nE 'go func\(\|go [a-z]+\(' -- <prod>` (each needs an owner); files with a bare `go` and no owner at all: `git grep -lE 'go func\(\|go [a-z]+\(' -- <prod> \| xargs grep -LE 'errgroup\|WaitGroup\|\.Go\('` | blocker (handler) / major |
| C10 | A `recover` sits at the top of every goroutine the code starts | A goroutine body with no `defer` that turns a panic into an error with the stack | `git grep -nE -A3 'go func\(' -- <prod> \| grep -E 'recover\|defer'` against the C9 list | major |
| C11 | The sender closes a channel; unbuffered by default; every blocking send or receive sits in a `select` with `ctx.Done()` | A receiver that closes; `make(chan T, 100)` with no stated reason; a bare `<-ch` in a service loop | `git grep -nE 'close\(\|make\(chan [^)]*, *[0-9A-Za-z]+\)' -- <prod>`; `git grep -nE '<-[a-z]\|[a-z] <- ' -- <prod>` | major |
| C12 | A worker pool is an `errgroup` with a limit | A hand-rolled `WaitGroup` with a jobs channel and a results channel | `git grep -nE -A8 'sync\.WaitGroup' -- <prod> \| grep -E 'make\(chan'` | minor |
| C13 | A `sync.Mutex` sits above the fields it guards, is held briefly and never across I/O or a channel operation; a getter returns a copy; no embedded mutex | `defer mu.Unlock()` spanning an HTTP call; a getter returning the map; `type Cache struct{ sync.Mutex }` | `git grep -nE 'sync\.(RW)?Mutex' -- <prod>`; embedded: `git grep -nE '^\s+sync\.(RW)?Mutex$' -- <prod>` | major |
| C14 | A struct holding a lock, `WaitGroup` or any `sync` type is never copied and has pointer receivers | A value receiver or a by-value parameter on such a struct | opt-in `go vet ./...` (`copylocks`); `git grep -nE '^func \([a-z]+ [A-Z][A-Za-z]*\) ' -- <prod>` on the types C13 found | blocker |
| C15 | No data race — `go test -race` is the gate | A race waved through as benign; CI with no `-race` | opt-in `go test -race -shuffle=on -count=1 ./...`; `git grep -nE 'go test' -- '.github' 'Makefile' '*.yml' \| grep -v -- '-race'` | blocker |
| C16 | Typed `sync/atomic` values; `sync.OnceValue` for lazy init two goroutines may trigger | `atomic.AddInt64(&x, 1)` beside plain reads of `x`; `sync.Once` with a result in a field | `git grep -nE 'atomic\.(Add\|Load\|Store\|CompareAndSwap)(Int32\|Int64\|Uint32\|Uint64\|Pointer)\(\|sync\.Once\b' -- <prod>` | major |
| C17 | A `Ticker` is stopped; no `time.Tick` or `time.After` in a loop | `time.After` in a `for { select … }` that leaks a timer per turn; a ticker never stopped | `git grep -nE 'time\.(Tick\|After)\(' -- <prod>` in a loop; `git grep -nE -A3 'time\.NewTicker\(' -- <prod> \| grep -vE 'Stop\(\)'` | minor |
| C18 | Shutdown runs in order: stop accepting, drain the servers, stop the workers, flush telemetry on its own budget, close the pool | The pool closed before the servers drain; telemetry flushed on the cancelled context | Read `cmd/*/main.go` and the lifecycle service | major |
| C19 | `WaitGroup.Add` is never called inside the goroutine; no loop variable captured by a stale closure | `go func() { wg.Add(1); … }()` | opt-in `go vet ./...` (`waitgroup`); `git grep -nE -A2 'go func\(\) \{$' -- <prod> \| grep -E 'wg\.Add\('` | major |

---

## D — State, types & zero values
*Owning skills: `patterns`, `patterns-apply`, `conventions-review`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| D1 | No package-level mutable state | `var cache = map[string]T{}`; a strategy map in a package `var` | `git grep -nE '^var [a-z_][A-Za-z0-9_]* ' -- <prod> \| grep -vE ':var (Err\|_ )'`; opt-in `golangci-lint run --enable-only gochecknoglobals` | blocker (shared across requests) / major |
| D2 | No `init` that does work or starts a goroutine | `func init() { … }` registering, dialling or spawning | `git grep -nE '^func init\(\)' -- <prod>` | major |
| D3 | A dependency's package variable is never assigned | `decimal.DivisionPrecision = 10` — it changes every caller in the process and races | `git grep -nE '^\s*[a-z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]* += ' -- <prod>`; opt-in `golangci-lint run --enable-only reassign` | blocker |
| D4 | Unknown is not zero: an optional value is a pointer (or `omitzero`), a required one is validated by its constructor | A request struct whose missing `amount` decodes to `0` and is accepted | `git grep -nE 'json:"[^"]*,omitempty"' -- <prod>` and the request types in handlers — read each optional and required field | major |
| D5 | An enum's zero value is invalid (`iota + 1`), its `String` has an explicit default and every switch is exhaustive | `Pending Status = iota` as the first member; a `switch` with no case for a new member | `git grep -nE '= iota$' -- <prod>`; opt-in `golangci-lint run --enable-only exhaustive` | major |
| D6 | Ids, quantities and money are defined types built by `New…`/`Parse…` that return an error | `OrderID string`, `Quantity int` in a domain struct, converted nowhere | `git grep -nE '\b[A-Za-z]*(ID\|Id) +(string\|int64)\b\|\b(Quantity\|Qty\|Amount) +(int\|int64\|float64)\b' -- <prod>` | major |
| D7 | Validation errors are joined with `errors.Join`; no struct-tag validator | `validate:"required"` tags, `go-playground/validator`; the first failure returned alone | `git grep -nE 'go-playground/validator\|validate:"' -- '*.go' '*go.mod'`; `git grep -n 'errors.Join(' -- <prod>` | major |
| D8 | A value that changes the result is a required input, never an optional parameter or a default | A functional option or `WithX` that silently defaults currency, rounding or tenant | `git grep -nE '^func With[A-Z][A-Za-z]*\(\|\.\.\.[A-Za-z]*Option' -- <prod>` | major |
| D9 | No write to a nil map | A struct map field never `make`d in the constructor | `git grep -nE '^\s+[a-z][A-Za-z]* +map\[' -- <prod>`, then its constructor | major |
| D10 | A field's slice is never returned or appended to without `slices.Clone` | A getter returning the field; an `append` onto a caller's slice | `git grep -nE '^func \([a-z]+ \*?[A-Za-z]+\) [A-Z][A-Za-z]*\(\) \[\]' -- <prod>` | major |
| D11 | Map iteration order is never emitted | A response built by ranging over a map; `maps.Keys` unsorted | `git grep -nE 'maps\.(Keys\|Values)\(' -- <prod>` without `slices.Sorted`; read each `range` over a map that feeds output | major |
| D12 | No `:=` in an inner block shadowing `err` | `if x { v, err := f() … }` leaving the outer `err` nil | `git grep -nP '^\t{2,}.*\berr :=' -- <prod>` | major |
| D13 | No `defer` inside a loop | `for … { f, _ := os.Open(…); defer f.Close() }` | `git grep -nE -B4 '^\s+defer ' -- <prod> \| grep -E -- '-\s*for .*\{$'` | major |
| D14 | `time.Time` is compared with `Equal`, never `==` | `a.CreatedAt == b.CreatedAt` | `git grep -nE '[A-Za-z]+(At\|Time\|Date\|Deadline) (==\|!=) [a-z]' -- <prod>` | major |
| D15 | A nil slice is never marshalled as `null` where the contract says array | `var items []Item` returned when empty | `git grep -nE 'var [a-z]+ \[\][A-Za-z.]+$' -- <prod>` in response builders | major |
| D16 | Integer arithmetic and conversions on input-derived values are range-checked | `int32(n)`, `uint8(x)`, `a*b` on request values with no bound | `git grep -nE '\b(u?int(8\|16\|32))\(' -- <prod>`; opt-in `golangci-lint run --enable-only gosec` (`G115`) | major |
| D17 | Receivers of a type are all pointers or all values; embedding only for a real is-a of behaviour; generics on the second type | `func (o Order) A()` beside `func (o *Order) B()` | `git grep -hoE '^func \([a-z]+ \*?[A-Za-z]+\)' -- <prod> \| sed -E 's/^func \([a-z]+ (\*?)([A-Za-z]+)\)/\2 \1/' \| sort -u \| awk 'seen[$1]++'` | minor |
| D18 | Package names are short, lower-case, do not repeat the import path and are none of `util`, `common`, `helpers`, `models`, `http`; no `pkg/` | `internal/util`, `package models`, a top-level `pkg/` | `git ls-files -- '*.go' \| xargs -n1 dirname \| sort -u \| grep -E '(^\|/)(util\|utils\|common\|helpers\|models\|http\|pkg)$'` | minor |
| D19 | A time-dependent decision takes `now time.Time`; a new id and randomness come in as parameters; the environment is read in `main` only | `time.Now()` or `uuid.NewV7()` inside a service method; `if env == "test"` | `git grep -nE 'time\.Now\(\)\|uuid\.New\|rand\.(Int\|Intn\|Float64)\(' -- <prod>`; `git grep -nE 'if (env\|environment\|ENV) == ' -- <prod>` | major |

---

## E — Layering, simplicity & module boundaries
*Owning skills: `patterns`, `patterns-apply`, `backend/_shared/pattern-guide`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| E1 | The simplest thing: no interface with one implementer that is not a fake at a process boundary, no forwarding layer, no unread config knob or parameter | `type OrderService interface` with `orderService` as its only implementation | `git grep -nE '^type [A-Z][A-Za-z]* interface' -- <prod>` cross-checked against implementers and `New…` returns | major |
| E2 | An interface is declared by the consumer, holds one to three methods and functions return concrete types | `type StoreInterface interface` beside `Store`; `func New() Store` returning an interface of every method | `git grep -nE -A8 '^type [A-Za-z]*(Interface\|Store\|Repository) interface' -- <prod>`; opt-in `golangci-lint run --enable-only ireturn` | major |
| E3 | A single-method stateless interface is a `func` type | `type Clock interface { Now() time.Time }` with no state | `git grep -nE -A2 '^type [A-Z][A-Za-z]* interface \{$' -- <prod> \| grep -B1 -E -- '-\}$'` | minor |
| E4 | One pattern per problem: no DI container, mediator, generic repository or base struct | `wire`, `fx`, `dig`, `Repository[T any]`, a handler registry | `git grep -nE 'google/wire\|go\.uber\.org/(fx\|dig)\|samber/do\|Repository\[T' -- '*.go' '*go.mod'` | major |
| E5 | The domain package imports no pgx, chi, OTel SDK or HTTP client | `import "github.com/jackc/pgx/v5"` in `internal/orders/order.go` | `git grep -nE '"github\.com/(jackc/pgx\|go-chi/chi)\|"go\.opentelemetry\.io/otel/sdk\|"net/http"' -- <prod> ':!*store*.go' ':!*handler*.go' ':!*/httpapi/*' ':!*/postgres/*' ':!cmd/*'` | major |
| E6 | A module reaches another only through its exported API; no cross-module join or table read | An import of `internal/<module>/internal/…`; a query joining another module's table | `git grep -nE '/internal/[a-z]+/internal/' -- '*.go'`; `git grep -niE '\b(from\|join) [a-z_]+' -- '*.sql'` read against each module's own tables | major |
| E7 | One `*http.Client` per outbound dependency, built in `main` with a `Timeout` and `otelhttp.NewTransport`; never `http.DefaultClient`, `http.Get` or `http.Post` | `http.Get(url)` in a service | `git grep -nE 'http\.(DefaultClient\|Get\|Head\|Post\|PostForm)\b' -- <prod>`; `git grep -n 'otelhttp.NewTransport' -- <prod>` | major |
| E8 | Every outbound request carries a context and its body is always closed | `http.NewRequest(…)`; a response whose body is never closed | `git grep -nE 'http\.NewRequest\(' -- <prod>`; opt-in `golangci-lint run --enable-only bodyclose,noctx` | major |
| E9 | Retries only on idempotent calls, bounded, with backoff and jitter | An unbounded `for { … time.Sleep }`; a retry around a non-idempotent `POST` | `git grep -niE 'retry\|backoff\|attempt' -- <prod>` | major |
| E10 | Structure is cut, never correctness: validation, error handling, cancellation, disposal and tests stay | A change that drops a deadline, a `Close` or a test "to keep it simple" | Read the change's diff against the rule files; `git diff --stat origin/main...` for a deleted `_test.go` | major |

---

## F — Persistence
*Owning skill: [`persistence`](../../database-code/SKILL.md) · schema, index design and cross-engine migration → **peer** `data-architect`; `go-persistence.md`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| F1 | One `pgxpool.Pool`, built in one package from `pgxpool.ParseConfig`, in `main`, closed after the server | Two packages calling `pgxpool.New`; a pool built per request | `git grep -nE 'pgxpool\.(New\|NewWithConfig)\(\|pgxpool\.ParseConfig\(' -- '*.go'` | major |
| F2 | Every query takes the request's context and every call carries a deadline | `pool.Exec(context.Background(), …)` | `git grep -nE '\.(Exec\|Query\|QueryRow\|SendBatch\|Begin\|BeginTx)\(context\.(Background\|TODO)\(\)' -- '*.go'` | major |
| F3 | `statement_timeout` is a startup parameter in `RuntimeParams`; `PrepareConn`, not `BeforeAcquire`; `AfterConnect` registers every enum and its array type | No `statement_timeout`; `BeforeAcquire` set beside `PrepareConn`; an enum read as `string` with no registered type | `git grep -nE 'statement_timeout\|RuntimeParams\|BeforeAcquire\|PrepareConn\|AfterConnect\|LoadType' -- '*.go'` | major |
| F4 | The pool size is a budget (`replicas × MaxConns` under `max_connections` minus headroom); `NewPool` pings; readiness is `pool.Ping` | `MaxConns` left at the default on ten replicas; no ping at start | `git grep -nE 'MaxConns\|\.Ping\(' -- '*.go'`; read the deploy manifest's replica count | major |
| F5 | SQL lives in `.sql` files that sqlc compiles; never built by `fmt.Sprintf` or concatenation | `fmt.Sprintf("SELECT … WHERE id = %s", id)`; an inline SQL literal in a store | `git grep -niE 'fmt\.Sprintf\("[^"]*\b(select\|insert into\|update\|delete from)\b' -- '*.go'`; `git grep -niE '\.(Exec\|Query\|QueryRow)\(ctx, *"' -- <prod>` | blocker |
| F6 | No ORM, no generic repository, no stand-in for Postgres in a test | `gorm`, `ent`, `bun`, `go-sqlmock`, SQLite for Postgres | `git grep -nE 'gorm\.io\|entgo\.io\|uptrace/bun\|jmoiron/sqlx\|go-sqlmock\|mattn/go-sqlite3\|modernc\.org/sqlite' -- '*.go' '*go.mod'` | major |
| F7 | `sqlc.yaml` is version 2, `sql_package: pgx/v5`, one `sql:` block per module, the goose directory as the schema, `emit_pointers_for_null_types: true` | `sql_package: database/sql`; `pgtype.Text` leaking into the domain | `git grep -nE 'version:\|sql_package\|schema:\|emit_pointers_for_null_types' -- '*sqlc*.yaml' '*sqlc*.yml'` | major |
| F8 | No `emit_interface` | `emit_interface: true` | `git grep -n 'emit_interface' -- '*sqlc*.yaml' '*sqlc*.yml'` | major |
| F9 | Generated sqlc output is never edited; CI runs `sqlc diff` | A hand edit in `*.sql.go`; no `sqlc diff` step | opt-in `go tool sqlc diff`; `git grep -n 'sqlc diff' -- '.github' 'Makefile' '*.yml' '*.yaml'`; `git log --format='%h %s' --diff-filter=M -- '*.sql.go'` | blocker |
| F10 | Overrides name the domain's types (`uuid`, `timestamptz` with no `pg_catalog.` prefix); a `db_type` that matches nothing is read in the output | `pgtype.UUID` or `pgtype.Timestamptz` in generated code, with an override that silently matches nothing | `git grep -nE 'db_type' -- '*sqlc*.yaml' '*sqlc*.yml'`; `git grep -nE 'pgtype\.(UUID\|Timestamptz\|Numeric)' -- '*.sql.go' '*models.go'` | major |
| F11 | A parameter is never named after a SQL keyword | `@references`, `sqlc.arg(order)` | `git grep -niE '@(references\|order\|group\|user\|table\|select\|from)\b\|sqlc\.arg\((references\|order\|group\|user\|table)\)' -- '*.sql'` | minor |
| F12 | goose files, versions zero-padded | `9_add_x.sql` beside `10_add_y.sql` | `git ls-files -- '*migrations/*.sql' \| grep -vE '/[0-9]{5}_'` | major |
| F13 | Forward-only; a change to a live table is expand, migrate, contract; each migration works with the previous release's code | An applied migration edited; a column dropped or renamed in the release that stops reading it; `NOT NULL` added with no default | `git log --diff-filter=M --name-only --format= -- '*migrations/*.sql'`; `git grep -niE 'drop column\|rename (column\|to)\|alter column .* type\|set not null' -- '*migrations/*.sql'` | major |
| F14 | Constraints are named in the migration | `UNIQUE (reference)` with no `CONSTRAINT orders_reference_key` | `git grep -niE '\b(unique\|check *\(\|foreign key)' -- '*migrations/*.sql' \| grep -vi 'constraint'` | major |
| F15 | Migrations run from an operator verb or a one-shot container, never at app start | `goose.Up` called from `main` before `ListenAndServe` | `git grep -nE 'goose\.(Up\|UpContext\|Run)\(' -- <prod>` | major |
| F16 | The migrator owns the tables; the app role has `SELECT`, `INSERT`, `UPDATE`, `DELETE` only | The app connecting as the owner, a superuser or `BYPASSRLS`; `GRANT ALL` | `git grep -niE 'grant all\|owner to\|bypassrls\|superuser\|create role' -- '*.sql' '*.yml' '*.yaml'` | major |
| F17 | Errors are mapped at the store: `pgx.ErrNoRows` becomes `ErrNotFound`; a `*pgconn.PgError` is read with `errors.As` by `Code` and `ConstraintName`; nothing above the store imports pgx | A handler comparing `err == pgx.ErrNoRows`; `23505` treated as a conflict whatever the constraint | `git grep -nE 'pgx\.ErrNoRows\|pgconn\.PgError\|"github\.com/jackc/pgx' -- <prod> ':!*store*.go' ':!*/postgres/*' ':!cmd/*'`; `git grep -nE -A2 '"23505"' -- <prod>` | major |
| F18 | Every store transaction goes through one `InTx` over `pgx.BeginTxFunc` | A store method calling `Begin`, `Commit` or `Rollback` itself | `git grep -nE '\.(Begin\|BeginTx)\(\|\.Commit\(\|\.Rollback\(' -- <prod>` — outside the one helper | major |
| F19 | A transaction is never held around an outbound call, a publish or a long computation; a retry on `40001`/`40P01` only when the function has no effect outside the database | An HTTP call inside the `InTx` closure | `git grep -nE -A14 'InTx\(' -- <prod> \| grep -E 'http\.\|client\.\|Publish\|\.Do\('` | major |
| F20 | Per-request session settings are set inside the transaction with `set_config(name, value, true)`; never a session-level `SET` or `set_config(…, false)` | `SET app.tenant = …` on acquire and a reset on release | `git grep -nE 'set_config\(' -- '*.go' '*.sql'` — every one ends `, true)`; `git grep -niE '\bSET (SESSION )?[a-z_.]+ *=\|set_config\([^)]*false\)' -- '*.go' '*.sql'` | blocker |
| F21 | Row-level-security tables use `FORCE ROW LEVEL SECURITY`; the app role is neither the owner nor `BYPASSRLS` | `ENABLE ROW LEVEL SECURITY` with no `FORCE` | `git grep -niE 'enable row level security\|force row level security' -- '*migrations/*.sql'` — each `ENABLE` has a `FORCE` | major |
| F22 | `COPY FROM` (`:copyfrom`, `CopyFrom`) is never used on a table with row-level security | `CopyFrom` into a tenant table | `git grep -nE 'CopyFrom\(\|:copyfrom' -- '*.go' '*.sql'` — read each target for a policy | major |
| F23 | A concurrent write uses a `version` column and `UPDATE … WHERE id = @id AND version = @version` as `:execrows`; zero rows is a conflict | A read-modify-write on a shared aggregate with no version; `:exec` ignoring the count | `git grep -niE -A6 '^-- name: .* :exec' -- '*queries/*.sql' \| grep -i 'update'`; `git grep -n 'version' -- '*queries/*.sql'` | major |
| F24 | No query inside a loop over rows | `for _, o := range orders { store.Lines(ctx, o.ID) }` | `git grep -nE -A6 'for .* range ' -- <prod> \| grep -E '\.(Exec\|Query\|QueryRow\|Get\|Find\|List\|Load)[A-Za-z]*\(ctx'` | major |
| F25 | A paged read ends in a unique key (keyset); no `OFFSET` for deep pages; the page size is clamped before the query | `ORDER BY created_at DESC LIMIT 50 OFFSET 5000` | `git grep -niE '\boffset\b' -- '*.sql'`; `git grep -niE 'order by' -- '*queries/*.sql'` — each ends in the id | major |
| F26 | A hand-written query reads with `pgx.CollectRows`; a manual `rows.Next` loop closes the rows and checks `rows.Err()` | A loop with no `rows.Err()`; rows never closed | `git grep -nE -A10 'rows\.Next\(\)' -- <prod> \| grep -E 'rows\.Err\(\)'`; `git grep -nE 'defer rows\.Close\(\)' -- <prod>` — no linter checks Close on pgx v5 | major |
| F27 | A `timestamptz` read from pgx is converted with `.UTC()` | A `time.Time` handed up in the local zone | `git grep -nE 'time\.Time' -- '*store*.go' '*/postgres/*.go'` and `\.UTC\(\)` | minor |
| F28 | A state change and its event commit together (outbox row in the same transaction), or the event is published after commit with a retry | `InTx(save)` then `bus.Publish` with no recovery | `git grep -niE 'outbox' -- '*.go' '*.sql'`; `git grep -nE -A6 'InTx\(' -- <prod> \| grep -E 'Publish\|Send'` | major |
| F29 | The integration lane is behind `//go:build integration`, in `*_integration_test.go` | A real-Postgres test with no tag, so `go test ./...` needs Docker | `git grep -L '^//go:build integration' -- '*_integration_test.go'`; `git grep -n 'testcontainers' -- '*.go' ':!*_integration_test.go'` | major |
| F30 | One `testcontainers-go` Postgres per package in `TestMain`, on a database that is not `postgres`; migrate, create the app role, `Snapshot` once; each test `Restore`s and builds its own pool as the app role | A container per test; tests connecting as the superuser | `git grep -nE 'testcontainers\|Snapshot\(\|Restore\(\|postgres\.Run' -- '*_integration_test.go' '*main_test.go'` | major |
| F31 | No `t.Parallel` in the lane; a fault is a fixture object, not a branch in the test | `t.Parallel()` in an integration test | `git grep -n 't\.Parallel()' -- '*_integration_test.go'` | major |
| F32 | The default `go test ./...` never starts a container; the lane never counts toward the unit floor; `go vet -tags integration` and `run.build-tags` cover the tagged files | `testing.Short()` as the guard; `-tags integration` in the coverage command | `git grep -nE 'testing\.Short\(\)' -- <test>`; `git grep -nE 'tags integration' -- '.github' 'Makefile' '*.yml'`; `git grep -n 'build-tags' -- '*.golangci.y*ml'` | major |

---

## G — API
*Owning skills: `patterns-apply`, `conventions-review`; `go-api.md` · exploitability of authz → **peer** `qa-security` (this section inventories the gates, it does not attack them)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| G1 | A handler is transport only: converts the request to domain types, calls a service, maps the result; never calls pgx or `Queries`, never writes an error response itself | `h.q.GetOrder(ctx, id)` in a handler; `http.Error(w, …)` | `git grep -nE 'pgx\|\.Queries\b\|sqlc\|http\.Error\(\|w\.WriteHeader\(' -- '*handler*.go' '*/httpapi/*.go' ':!*_test.go' ':!*.gen.go'` | major |
| G2 | Handlers implement the generated `StrictServerInterface`; no embedded "unimplemented" struct | `api.Unimplemented` embedded so a new operation compiles with no handler | `git grep -nE 'Unimplemented\|StrictServerInterface' -- <prod>` | major |
| G3 | A generated, sqlc or domain row type is never a request body or a response | `json.NewEncoder(w).Encode(row)` of a `db.Order` | `git grep -nE 'json\.NewEncoder\(w\)\|json\.NewDecoder\(r\.Body\)\|json\.Marshal\(' -- <prod>` — read what type each takes | major |
| G4 | Every body is read through `http.MaxBytesReader` (the `MaxBody` decorator); an oversized body is `413` | `io.ReadAll(r.Body)`; no body limit on a route | `git grep -nE 'MaxBytesReader\|MaxBody' -- <prod>`; `git grep -nE 'io\.ReadAll\(r\.Body\)' -- <prod>` | major |
| G5 | Input is validated at the boundary: blank strings trimmed, every range bounded at both ends, field errors joined into one `400` | A blank string accepted as present; a date range with no upper bound; the first field error only | `git grep -nE 'strings\.TrimSpace\|errors\.Join\(' -- '*handler*.go' '*/httpapi/*.go'`; read the request parsers | major |
| G6 | A decision takes `now time.Time` and the new id as parameters; the handler reads the clock and id source once | `time.Now()` inside a service | `git grep -nE 'time\.Now\(\)\|uuid\.New' -- <prod> ':!*handler*.go' ':!*/httpapi/*' ':!cmd/*'` | minor |
| G7 | Every failure leaves through one `ErrorMapper` as RFC 9457 `application/problem+json`, with a stable `type` slug and `traceId` | Ad-hoc `{"error": …}` per endpoint | `git grep -nE 'application/problem\+json\|ErrorMapper' -- <prod>`; `git grep -nE 'http\.Error\(\|"error":' -- <prod>` | major |
| G8 | Every hook of the generated server is set to the mapper: the strict handler's request and response error functions, the router's parameter error function, `NotFound`, `MethodNotAllowed`, the recoverer, the token validator's error handler | A default `text/plain` response from an unknown route or a malformed path parameter | `git grep -nE 'StrictHTTPServerOptions\|RequestErrorHandlerFunc\|ResponseErrorHandlerFunc\|ErrorHandlerFunc\|\.NotFound\(\|\.MethodNotAllowed\(\|WithErrorHandler' -- <prod>` — all seven present | major |
| G9 | An unknown error is a `500` with no `detail`, its cause logged once in the mapper; no `err.Error()`, SQL text or stack trace reaches the caller | `Detail: err.Error()` | `git grep -nE 'err\.Error\(\)\|Detail *[:=]' -- '*handler*.go' '*/httpapi/*.go' ':!*_test.go'` | major (secret: blocker) |
| G10 | Status codes are honest and consistent; a stubbed operation answers `501` with the `not-implemented` slug | `200` with an error payload; `500` for bad input | `git grep -nE 'StatusOK\|not-implemented\|StatusNotImplemented' -- '*handler*.go' '*/httpapi/*.go'`; read each failure path | major |
| G11 | Deny by default, first line: authentication middleware on the route group, and every route outside it listed and anonymous on purpose | A route mounted outside the protected group; a hub or endpoint with no auth | `git grep -nE '\.(Group\|With\|Use\|Route\|Mount)\(' -- <prod>`; `git grep -nE 'r\.(Get\|Post\|Put\|Patch\|Delete)\(' -- <prod>` — each outside the group | blocker |
| G12 | Deny by default, second line: one strict middleware looks each `operationID` up in a table of permission constants; an operation missing from the table is a `403` | A new operation reachable by any authenticated caller | `git grep -nE 'StrictMiddlewareFunc\|operationID\|OperationID' -- <prod>` — the table against `api/*.yaml`'s `operationId`s | blocker |
| G13 | The token validator checks the issuer (exact), the audience and an RS256 allow-list, with a cached key set fetched by a client that has a timeout | `HS256` accepted; no audience; a JWKS fetched with `http.DefaultClient` | `git grep -nE 'WithIssuer\|WithAudience\|SigningAlgorithm\|RS256\|HS256\|SymmetricKey\|NewCachingProvider\|jwks' -- <prod>` | blocker |
| G14 | Authorization is a permission constant checked in one place, never a claim comparison inside a handler | `if claims.Role == "admin"` in a handler | `git grep -nE 'claims\.\|Claims\(\|"(admin\|owner)"\|IsAdmin' -- <prod>` | major |
| G15 | Row ownership is enforced in the query the service runs, before filtering, sorting or paging; another caller's row is a `404` or an empty page; a test proves a second caller cannot read the first one's rows | `WHERE id = @id` with no owner; the owner checked after paging; no cross-caller test | `git grep -niE -A8 '^(select\|update\|delete)' -- '*queries/*.sql'` — each has the owner predicate; `git grep -niE 'otherUser\|secondCaller\|OtherTenant\|cannot.*(see\|read)' -- <test>` | blocker |
| G16 | Service-to-service tokens come from `clientcredentials.Config`, whose client fetches, caches and refreshes the token | A hand-built `Authorization: Bearer` header; a token fetched per call | `git grep -nE 'clientcredentials\.Config\|"Bearer \|Header\.Set\("Authorization"' -- <prod>` | minor |
| G17 | A test-only or fault-injection endpoint is off in production configuration and still authorized | `/test/reset`, `/fault`, `/simulate` mounted unconditionally | `git grep -niE '"/[^"]*(test\|simulat\|fault\|seed\|debug)[^"]*"' -- <prod>` | blocker |
| G18 | A collection endpoint pages with a maximum size and a unique sort key; a caller-chosen filter or sort is on an allow-list the store indexes | An endpoint returning every row; `sort` taken straight into `ORDER BY` | `git grep -niE 'limit\|pageSize\|page_size\|maxPage' -- <prod> '*.sql'`; read each list handler | major |
| G19 | An export or bulk read has a row ceiling and says when it truncates; an empty selector never widens to "everything"; a CSV cell is guarded against formula injection | `csv.Writer` of an unbounded query; a cell starting `=`, `+`, `-` or `@` written raw | `git grep -nE 'csv\.NewWriter\|text/csv' -- <prod>` | major |
| G20 | A write clients may retry is idempotent: a key or a natural-key guard, a unique violation mapped to `409` or the existing result | `POST /orders` that creates a second order on a retry | `git grep -niE 'idempotency\|ON CONFLICT\|StatusConflict' -- '*.go' '*.sql'` | major (moves money: blocker) |
| G21 | Long work is queued, never run inside the request | A 30-second export in the handler; a bare `go` for it | `git grep -nE 'go func\(\|go [a-z]+\(' -- '*handler*.go' '*/httpapi/*.go' ':!*_test.go'` (C9) | major |
| G22 | `http.Server` sets `ReadHeaderTimeout`, `ReadTimeout`, `WriteTimeout` and `IdleTimeout`; `BaseContext` stays unset | `http.Server{Addr: …, Handler: …}`; `http.ListenAndServe`; the signal context as `BaseContext` | `git grep -nE -A10 'http\.Server\{' -- <prod>` — four timeouts, no `BaseContext`; `git grep -nE 'http\.ListenAndServe(TLS)?\(' -- <prod>` | major |
| G23 | Middleware order is recover, trace, log, auth, limits; the recoverer re-panics `http.ErrAbortHandler` and sends any other panic through the mapper | `Recoverer` after auth; a recoverer swallowing `ErrAbortHandler` | `git grep -nE 'ErrAbortHandler\|Recoverer\|\.Use\(' -- <prod>` | major |
| G24 | `net/http/pprof` is never served by the public server; the profiles get a second `http.Server` on its own mux, bound to loopback | A blank import of `net/http/pprof` with `http.ListenAndServe(addr, nil)` | `git grep -n 'net/http/pprof' -- '*.go'` beside `git grep -nE 'ListenAndServe\(.*, *nil\)\|DefaultServeMux' -- '*.go'` and the public listener | blocker |
| G25 | `/health/live` checks the process only; `/health/ready` checks the dependencies; both anonymous | One `/health` that pings the database and is the liveness probe | `git grep -nE '/health\|/ready\|/live\|\.Ping\(' -- <prod>`; the deploy probes | major |
| G26 | `main` calls `run(ctx, getenv, stdout) error` so start-up is testable | `main` building everything inline | `git grep -nE -A6 'func main\(\)' -- 'cmd/*'`; `git grep -n 'func run(' -- 'cmd/*'` | minor |
| G27 | The contract is `api/openapi.yaml`, documented and generated from, never hand-copied into code | No OpenAPI document; request types written twice | `git ls-files -- 'api/*.yaml' 'api/*.yml'`; `git grep -nE 'oapi-codegen' -- '*.go' '*go.mod'` | minor |

---

## H — Contracts & generated code
*Owning skills: `patterns-apply`, `rules` (`go-contracts.md`) · money on the wire is section J*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| H1 | A breaking change goes in three releases: add the new shape, move every consumer, remove the old; never rename or retype in place | A member renamed or retyped in one change | `git log -p --format='%h %s' -- 'api/*.yaml' \| grep -nE '^[0-9a-f]{7,} \|^[+-] +(operationId\|required\|type\|format\|enum\|properties):'` | blocker |
| H2 | Breaking means: a member removed, renamed or retyped; optional to required; a new required request member; a narrowed range or format; an enum member removed or renumbered; an `operationId` renamed | A new `required:` entry on a request body; a renamed `operationId` the permission table is keyed on | same as H1 | blocker |
| H3 | Published events and messages are additive only; a consumer ignores unknown members and handles an unknown enum value without failing | `DisallowUnknownFields` on an event consumer; a `switch` with a failing default | `git grep -nE 'DisallowUnknownFields' -- <prod>`; read the consumers | major |
| H4 | Enums cross the wire as strings, with an explicit name per member | `type: integer` with `enum: [0, 1, 2]` | `git grep -nE -B2 -A3 'enum:' -- 'api/*.yaml'` | minor |
| H5 | `PUT` replaces the whole resource: every member required, none defaulting, `null` never "leave unchanged" | A `PUT` body with optional members or `default:` | `git grep -nE -A30 '^\s+put:' -- 'api/*.yaml' \| grep -E 'default:\|nullable'` | major |
| H6 | Values with meaning (ids, money, codes) are typed, not bare primitives, where the project already has such types | `type: string` for an id the code holds as `OrderID` | `git grep -n 'x-go-type' -- 'api/*.yaml'` | minor |
| H7 | A member hidden from the response is hidden from filtering and sorting too | `sort=internalScore` accepted while `internalScore` is `writeOnly` | `git grep -nE 'readOnly\|writeOnly\|sort\|filter' -- 'api/*.yaml'` | major |
| H8 | A contract change lands with its OpenAPI change and a test that pins the serialized shape | A DTO changed with no `api/` diff and no golden test | `git diff --name-only origin/main... -- 'api/' '*.go'`; `git grep -nE 'goldentest\|testdata/.*\.json' -- <test>` | major |
| H9 | A `*.gen.go` or sqlc file is never edited by hand; `go generate ./...` runs the tool pinned by a `tool` directive | A generated file edited in a commit that touched no `api/*.yaml` or `oapi-codegen*.yaml`; a missing `DO NOT EDIT` header | `git log --format='%h %s' --name-only -- '*.gen.go'`; `git grep -L 'Code generated .* DO NOT EDIT' -- '*.gen.go'`; `git grep -nE '//go:generate' -- '*.go'` (`go tool oapi-codegen`); `git grep -nE '^tool ' -- '*go.mod'` | blocker |
| H10 | A freshness check runs in CI: `go generate ./... && git diff --exit-code` | No such step, so a stale generated file merges | opt-in `go generate ./... && git diff --exit-code`; `git grep -n 'git diff --exit-code' -- '.github' 'Makefile' '*.yml' '*.yaml'` | major |
| H11 | Shared failures are one `default` response with a `Problem` schema (`application/problem+json`) | A per-operation error schema | `git grep -nE -A4 'default:' -- 'api/*.yaml'` | minor |
| H12 | A required scalar a client may omit is a pointer in the generated type (`x-go-type: '*T'`) or validated by its constructor, and a `nil` is a field error | A required `quantity` that decodes to `0` when missing | `git grep -nE -A8 'required:' -- 'api/*.yaml'` against `git grep -n "x-go-type: '\*" -- 'api/*.yaml'` | major |
| H13 | A response slice is never `nil` where the contract says array: initialise `[]T{}` where the response is built | `var items []Item` returned as `null` | `git grep -nE 'var [a-z]+ \[\][A-Za-z.]+$' -- <prod>` in response builders | major |
| H14 | `type: integer` states its `format` (`int32` or `int64`) | `type: integer` alone, generated as `int` | `git grep -nE -A1 'type: integer' -- 'api/*.yaml' \| grep -vE 'format:\|type: integer'` | minor |

---

## I — Jobs
*Owning skills: `concurrency`; `go-jobs.md`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| I1 | Every loop has one owner: a worker the lifecycle service starts in its `errgroup` and stops on its own context | A bare `go` in a handler or an `init` starting a loop | `git grep -nE 'go func\(\|go [a-z]+\(' -- <prod>` (each needs an owner); `git grep -nE 'for \{\|NewTicker' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` | major |
| I2 | The loop honours its stopping context, its whole body sits inside `recover`, and a failed or panicking run never ends the loop; an error caused by the stopping signal is not logged as a failure | A `for` with no `ctx.Done()`; a panic in a run ending the worker; `context.Canceled` logged as `Error` | `git grep -nE -A14 'for \{\|<-ticker\.C\|range ticker\.C' -- <prod> \| grep -E 'ctx\.Done\(\)\|recover\(\)\|context\.Canceled'` | blocker |
| I3 | Workers run on a context cancelled only after the servers are down; the errgroup's own context is only the "something failed" signal | Workers stopped by the same signal that stops the servers, dropping in-flight requests' work | Read `cmd/*/main.go` shutdown order (C18) | major |
| I4 | A state-changing job runs once per cluster: an advisory lock held on one dedicated connection, or a lease row where PgBouncer pools by transaction | A job running on every replica; `pg_try_advisory_lock` through a transaction-pooled connection | `git grep -niE 'pg_(try_)?advisory\|lease' -- '*.go' '*.sql'` | major |
| I5 | A lease's TTL exceeds the run, the holder renews while it runs, and writes stay safe under overlap; a conflict fails the run visibly | A TTL shorter than the run; no renewal; no version guard | `git grep -niE 'ttl\|renew\|expires_at\|lease' -- '*worker*.go' '*job*.go' '*/jobs/*.go' '*.sql'` | major |
| I6 | Each item is idempotent; delivery is at least once, so consumers deduplicate on the event id | A rerun that charges twice; no processed-key table | `git grep -niE 'processed\|dedup\|event_id\|ON CONFLICT .* DO NOTHING' -- '*.go' '*.sql'` | blocker (money or outbound effect) / major |
| I7 | Each item runs in its own transaction (`InTx`); a connection or transaction is never reused after a failed statement | One transaction around the whole batch | `git grep -nE 'InTx\(' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` | major |
| I8 | Nothing is kept in memory between runs; state lives in the store | A worker struct holding a map of what it already did | `git grep -nE '^\s+[a-z][A-Za-z]* +(map\[\|\[\]\|sync\.Map)' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` | major |
| I9 | Retries are bounded, backed off and jittered, and classify the failure first; a poison item is parked, not retried forever | `for { if ok { break } }`; an item that never leaves the queue | `git grep -niE 'retry\|attempt\|backoff\|jitter\|poison\|parked\|dead' -- '*worker*.go' '*job*.go' '*/jobs/*.go' '*.sql'` | major |
| I10 | The interval is clamped between a minimum and a maximum, the first run waits a random share of the interval, and a `Ticker` is stopped | `time.NewTicker(cfg.Interval)` with a zero interval; every replica polling at second zero; `time.Tick` or `time.After` in the loop | `git grep -nE 'time\.(Tick\|After\|NewTicker)\(' -- '*worker*.go' '*job*.go' '*/jobs/*.go'`; `git grep -nE 'rand\.' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` | minor |
| I11 | A run is never overlapped by itself (a ticker drops ticks); a `time.Sleep` never paces a loop | `time.Sleep(interval)` at the bottom of the loop | `git grep -n 'time\.Sleep(' -- <prod>` | major |
| I12 | Each run records its start, end and the items done, skipped and failed; a condition needing attention is a metric with an alert plus one `Warn`, not an `Error` per item | An `Error` log inside the per-item loop; no run summary | `git grep -nE -B6 'slog\.ErrorContext' -- '*worker*.go' '*job*.go' '*/jobs/*.go' \| grep -E 'for '` | major |
| I13 | A best-effort side effect (a notification) never rolls back the state it announces | An email failure returning an error from the transaction closure | `git grep -niE 'notify\|email\|sms\|webhook' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` | major |
| I14 | Unit tests call the run method directly in a `synctest` bubble covering the trigger instant, the clamp, a held lock, a lock error, a failing and a panicking run, and a signal-stopped run; the lock and the jitter are fields a test replaces | A test of the loop or the lifecycle service; a `time.Sleep` in a job test | `git grep -nE 'synctest\.Test\|time\.Sleep' -- '*worker*_test.go' '*job*_test.go' '*/jobs/*_test.go'` | major |

---

## J — Money
*Owning skill: [`money`](../../money/SKILL.md) · `go-money.md` · the columns and the cast are `go-persistence.md`, the OpenAPI shapes `go-contracts.md`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| J1 | **No float touches money**, as an intermediate or in a test: no `float32`, `float64` or `big.Float` holding an amount or a rate, no `decimal.NewFromFloat*`, no `InexactFloat64` or `Float64` | `price := 19.99; int64(price * 100)` (`1998`) | `git grep -niE '(amount\|price\|fee\|total\|balance\|rate\|cost\|charge\|refund\|tax\|discount\|spread\|commission)[A-Za-z_]* +\*?float(32\|64)\|float(32\|64)\(.*(amount\|price\|fee\|total\|balance)' -- '*.go'`; `git grep -nE 'float(32\|64)\|big\.Float' -- '*.go'` beside an amount name; `git grep -nE 'NewFromFloat\|InexactFloat64\|\.Float64\(\)' -- '*.go'`; opt-in `golangci-lint run --enable-only forbidigo` | blocker |
| J2 | A money column is never `money`, `real` or `double precision` | `price double precision`; `amount money` | `git grep -niE '\b(money\|real\|double precision\|float4\|float8)\b' -- '*migrations/*.sql' '*.sql'`; `git grep -nE 'float(32\|64)' -- '*.sql.go' '*models.go'` | blocker |
| J3 | No scan target is a float: pgx reads `numeric` into a `float64` if the target asks | `row.Scan(&price)` with `price float64` | `git grep -niE 'Scan\(.*&[a-z]*(amount\|price\|rate\|fee\|total\|balance)' -- <prod>`; `git grep -nE 'float(32\|64)' -- '*.sql.go'` | blocker |
| J4 | The currency carries the scale: the scale and increment come from `currency.Standard.Rounding(unit)`, never a hard-coded `100`, `2` or `1e2` | `amount * 100`; `Shift(2)`; `Round(2)` beside a price | `git grep -nE '[*/] *100\b\|\b1e2\b\|100\.0\|math\.Pow10\(2\)\|Shift\(2\)\|Round\(2\)' -- <prod>`; `git grep -n 'currency.Standard' -- <prod>` | major |
| J5 | Arithmetic on two currencies returns an error; `Money` is built from an upper-case ISO code and `XXX` is refused | `Add` of EUR and USD succeeding | Read `internal/money` and its tests: `git grep -nE 'ErrCurrencyMismatch\|currency\.XXX\|ErrCurrency' -- '*/money/*.go'` | major |
| J6 | Arithmetic is checked: `Add`, `Sub` and `MulInt` return `(Money, error)`; outside the `Money` type no `+`, `-` or `*` on raw `int64` minor units | `total := a.Minor + b.Minor` in a service | `git grep -nE '[A-Za-z]*(Minor\|minor)[A-Za-z]* *[-+*] \|[-+*]= *[A-Za-z.]*(Minor\|minor)' -- <prod> ':!*/money/*'`; `git grep -n 'bits.Mul64' -- '*/money/*.go'` | major |
| J7 | Every division names its rounding: no `/` or `%` on an amount; `DivInt(n, mode)` | `total / 3` on minor units | `git grep -nE '[A-Za-z]*(Minor\|minor\|Amount\|amount\|Total\|total)[A-Za-z]* *[/%] ' -- <prod>`; `git grep -n 'DivInt(' -- <prod>` | major |
| J8 | Rounded once, in one named function per business rule, with the mode in its signature; never in SQL and in Go for the same figure | `Round` called again downstream; `round(x, 2)` in a query whose result Go rounds | `git grep -nE 'Round(Bank)?\(\|DivRound\(\|RoundHalf' -- <prod>`; `git grep -niE '\bround\(' -- '*.sql'` | major |
| J9 | A split sums to the whole: `Allocate(ratios ...int)` and `Split(n)` hand the leftover minor units out one at a time | A share computed as `total / n` | `git grep -nE 'Allocate\(\|Split\(' -- <prod>`; `git grep -nE '[A-Za-z]*(Minor\|Total\|total) */ *(n\|len\(\|count\|parts)' -- <prod>` | blocker (loses or invents a unit) / major |
| J10 | A rate is applied in decimal, then rounded once to the currency's scale; `Decimal` to `Money` names a mode and checks the range; `IntPart()` is never used | `d.IntPart()`; `Money` built from a decimal with no mode | `git grep -nE '\.IntPart\(\)' -- <prod>`; `git grep -nE 'ApplyRate\(\|FromDecimal\(' -- <prod>`; opt-in `golangci-lint run --enable-only forbidigo` | major |
| J11 | A decimal is built from a string or an integer, never a float | `decimal.NewFromFloat(x)` | `git grep -nE 'decimal\.NewFromFloat\|NewFromFloat32\|NewFromFloatWithExponent' -- '*.go'` | blocker |
| J12 | `Div` is never called on a decimal: `DivRound(d, places)` or `QuoRem`, with a zero divisor checked first | `a.Div(b)` — it reads the mutable global `DivisionPrecision` | `git grep -nE '\.Div\(' -- <prod>` | major |
| J13 | Decimals are compared with `Equal` or `Cmp`, never `==`, `reflect.DeepEqual` or `assert.Equal` | `rate == other` on `decimal.Decimal` | `git grep -lE 'shopspring/decimal' -- '*.go' \| xargs grep -nE '[A-Za-z.]+ (==\|!=) [A-Za-z.]+\|reflect\.DeepEqual' \| grep -vE 'nil\|err\|""\|[0-9]'` | major |
| J14 | The package globals (`DivisionPrecision`, `MarshalJSONWithoutQuotes`, `MaxDecodeExponent` and the rest) are never assigned | `decimal.DivisionPrecision = 8` in `init` | `git grep -nE '(DivisionPrecision\|MarshalJSONWithoutQuotes\|MaxDecodeExponent\|ExpMaxIterations\|PowPrecisionNegativeExponent) *=' -- '*.go'` | blocker |
| J15 | `RequireFromString` only in tests and package-level constants; one decimal library per module | `RequireFromString(req.Rate)` on input; `govalues/decimal` beside `shopspring` | `git grep -n 'RequireFromString' -- <prod>`; `git grep -nE 'govalues/decimal\|cockroachdb/apd\|ericlagergren/decimal\|bojanz/currency' -- '*.go' '*go.mod'` | major |
| J16 | The zero value is invalid: `Money{}` has no currency and every operation on it fails; an optional amount is `*Money`; `Money` refuses `math.MinInt64` | A required amount missing from the request becoming `0`; `Money` accepting `MinInt64` | `git grep -nE 'math\.MinInt64\|Money\{\}' -- '*.go'`; read the `Money` constructor and its tests | major |
| J17 | JSON and the contract: typed fields only; `amountMinor` accepts an integer only; a money value is never decoded into `any` | `map[string]any` holding an amount (a number becomes `float64`); `json.Number` | `git grep -nE 'map\[string\](any\|interface\{\})\|json\.Number\|UseNumber' -- <prod>` | blocker |
| J18 | An amount is `BIGINT` minor units beside a `CHAR(3)` currency with `CHECK (currency ~ '^[A-Z]{3}$')`; a rate or fractional quantity is `NUMERIC(p,s)` with both numbers stated | `amount numeric`; `currency text` | `git grep -niE 'amount[a-z_]* +(numeric\|decimal\|int\|integer\|bigint)\b' -- '*migrations/*.sql'`; `git grep -niE 'numeric( \|,\|$)' -- '*migrations/*.sql'` (no `(p,s)`); `git grep -niE 'currency +(text\|varchar)' -- '*migrations/*.sql'` | major |
| J19 | `sqlc.yaml` carries two overrides on `pg_catalog.numeric` — `shopspring/decimal` `Decimal`, and with `nullable: true` `NullDecimal` | `db_type: "numeric"` (matches nothing; `pgtype.Numeric` stays, no warning) | `git grep -n 'db_type: "\?numeric' -- '*sqlc*.yaml' '*sqlc*.yml'` — every hit lacks `pg_catalog.`; `git grep -c 'pg_catalog.numeric' -- '*sqlc*.yaml' '*sqlc*.yml'` — two per block | major |
| J20 | Every `SUM(` in a `.sql` file is `COALESCE(SUM(x), 0)` and cast: `::bigint` for a `BIGINT` column, `::numeric(p,s)` for a `NUMERIC` one | `SUM(amount_minor)` alone — compiles, fails at run time (`cannot scan NULL into *int64`); `SUM(rate)::bigint` | `git grep -nE 'SUM\(' -- '*.sql'` where the line has no `COALESCE` and no `::bigint` or `::numeric(`; the pipe `git grep -nE 'SUM\(' -- '*.sql' \| grep -vE 'COALESCE\(SUM\([^)]*\), *0\)::(bigint\|numeric\()'` | major (a `numeric` total cast to `bigint` or left bare: blocker) |
| J21 | In the contract a `type: number` money field is a blocker: oapi-codegen maps it to `float32` (`16777217` becomes `16777216`), `format: double` to `float64` | `amount: {type: number}` | `git grep -nE 'type: number\|format: (float\|double)' -- '*.yaml' '*.yml'` on a money field | blocker |
| J22 | An amount is `type: integer, format: int64` (minor units) or the `Money` object (`amountMinor` and `currency`, both required) mapped with `x-go-type: money.Money` | `amount` as `type: string` or a bare integer with no currency | `git grep -nE 'amountMinor\|x-go-type: money\.Money' -- 'api/*.yaml'` | blocker |
| J23 | A decimal is `type: string` with a `pattern`, never a JSON number | A rate as `type: number` | `git grep -nE -B2 -A3 'x-go-type: .*decimal' -- 'api/*.yaml'` — each is `type: string` with a `pattern` | blocker |
| J24 | A **required** decimal is `x-go-type: '*decimal.Decimal'`: the plain form generates a non-pointer, and a missing or `null` field decodes to `0` | `x-go-type: decimal.Decimal` on a required `rate` — an absent rate becomes a zero fee | `git grep -nE "x-go-type: ['\"]?decimal\.Decimal" -- '*.yaml' '*.yml'` — each hit without the `*` on a required field | blocker |
| J25 | On a span, money is `int64` minor units plus the currency; a total is an `Int64Counter` of minor units per currency; never a float and never a metric attribute | `attribute.Float64("amount", f)`; `Float64Counter` of an amount | `git grep -nE 'Float64(Counter\|Histogram\|Gauge)\|attribute\.Float64' -- <prod>` beside an amount name | major |
| J26 | A write that moves money carries an idempotency key | A transfer endpoint with no key | `git grep -niE 'idempotency' -- <prod> '*.sql'` against the money-moving operations in `api/*.yaml` | blocker |
| J27 | The expected value in a money test is a literal from the worked example, never a second formula or a `*Calculator` | `want := total * rate / 100` in a test | `git grep -niE 'Calculator\|func (calc\|compute\|expected)[A-Za-z]*\(' -- '*money*_test.go' '*/money/*_test.go'` | major |
| J28 | Table rows per tier, branch, boundary and sign: a negative refund, zero, one minor unit, the largest amount, a currency with no minor unit (JPY) and one with three (KWD) | A test with one positive EUR row | `git grep -nE 'JPY\|KWD\|MaxInt64\|-[0-9]+' -- '*/money/*_test.go'` | major |
| J29 | A `rapid` property for "a split sums to the whole" and for parse and JSON round trips; a fuzz target on `Parse`, its corpus committed | No `rapid.Check` on `Allocate`; no `FuzzParse` | `git grep -nE 'rapid\.Check\|func Fuzz' -- '*/money/*_test.go'`; `git ls-files -- '*/money/testdata/fuzz/*'` | minor |
| J30 | Coverage over the money files is at least 90% of statements | 82% over `internal/money` | opt-in `go test -covermode=atomic -coverprofile=m.out ./internal/money/... && go tool cover -func=m.out \| tail -1` | major |
| J31 | A `moneytest` package builds `Money` from literals (`Of`, `Parts`, `Total`); tests never build a `Money` from a float | `money.FromFloat(19.99)` in a test | `git grep -nE 'float(32\|64)\|NewFromFloat' -- <test>`; `git ls-files -- '*moneytest*'` | minor |
| J32 | A `Money` compares with `==` (and `assert.Equal`); a `decimal.Decimal` with `Equal` or `Cmp` | `assert.Equal(t, decimal.NewFromInt(1), got)` | `git grep -nE 'assert\.Equal\(t, decimal\.' -- <test>` | major |

---

## K — Tests
*Owning skill: [`unit-testing`](../../unit-testing/SKILL.md) · `go-tests.md` · API, integration over HTTP and E2E suites → **peer** `qa-api-dotnet` / `qa-dotnet:standards-audit`; this section audits the Go-side tests only*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| K1 | The fence is by what is under test: a unit test stays in-process and a real Postgres is the `integration` lane; no stand-in for Postgres | `pgxpool` or `testcontainers` in a default-lane test; SQLite standing in for SQL | `git grep -nE 'pgxpool\|testcontainers\|go-sqlmock\|sqlite' -- <test> ':!*_integration_test.go'` | major |
| K2 | A test body is linear: no `if`, `else`, `switch`, ternary, loop or `try` | An `if err != nil` branching assertions; a `for` over rows asserting each | `git grep -nE '^\t+(if \|switch \|for )' -- <test>` — only the `for … t.Run` table loop is allowed | major |
| K3 | A table row has no `wantErr bool` column that branches the body; success and failure cases are separate tests | `if tc.wantErr { … } else { … }` | `git grep -nE 'wantErr +bool\|tc\.wantErr' -- <test>` | major |
| K4 | Cleanup is `t.Cleanup`; `t.Context()`, `t.TempDir()`, `t.Setenv` and `t.Chdir` are the platform's; no `defer` or `recover` in a test body; a cleanup that talks to a database uses `context.WithoutCancel(t.Context())` | `defer db.Close()` in a test; `t.Cleanup` using the already-cancelled `t.Context()` | `git grep -nE '^\s+defer \|recover\(\)' -- <test>`; `git grep -nE -A3 't\.Cleanup\(' -- <test> \| grep 't\.Context()'` | major |
| K5 | Every assertion states one expected condition, never an `or`; `require` for what the next line needs, `assert` for the facts | `assert.Contains(t, []int{404, 409}, code)`; `code == 404 \|\| code == 409` | `git grep -nE '\[\]int\{[0-9]{3}, *[0-9]{3}\|(Code\|code) (==\|!=) [0-9]{3} *[\|][\|]' -- <test>` | major |
| K6 | An error is asserted with `require.ErrorIs` or `ErrorAs`, never by its message | `assert.EqualError(t, err, "not found")` | `git grep -nE 'EqualError\(\|ErrorContains\(\|err\.Error\(\)' -- <test>` | major |
| K7 | An expected value is a literal from the test case, never a re-implementation (no `*Calculator` beside the tests) | `want := price * qty * rate` | `git grep -niE 'Calculator\|func (calc\|compute\|expected)[A-Za-z]*\(' -- <test>` | major |
| K8 | Names state behaviour: `Test<Unit>_<Behaviour>`, a subtest's name is a sentence | `TestOrder1`, `TestOrderFunc` | `git grep -nE '^func Test[A-Za-z0-9]+\(' -- <test> \| grep -v '_'` | minor |
| K9 | Test data with four or more fields comes from a builder in `<module>test`, taking `testing.TB` | The same eight-field struct literal in six tests | `git grep -nE '[A-Z][A-Za-z]*\{[^{}]*,[^{}]*,[^{}]*,[^{}]*\}' -- <test>` | minor |
| K10 | No `t.Skip` without a linked issue; no random data without a fixed seed | `t.Skip("flaky")`; `rand.Intn` in a test | `git grep -nE 't\.Skip(f\|Now)?\(' -- <test>`; `git grep -nE 'rand\.(Intn?\|Float64\|Seed)\|UnixNano' -- <test>` | minor |
| K11 | A test is in `package foo_test` and reaches the code only through its exported API: no `export_test.go`, no widened visibility, no reflection | `package orders` in a test file; `export_test.go` | `git ls-files -- '*export_test.go'`; `git grep -L '^package [a-z0-9_]*_test$' -- <test>`; `git grep -nE '"reflect"\|"unsafe"' -- <test>` | major |
| K12 | Assert the value that comes out, the state that changed or the message sent, never a call on a collaborator the unit owns; no mock generator | `mock.AssertCalled(t, "Save", …)`; `gomock` | `git grep -nE 'AssertCalled\|AssertNumberOfCalls\|EXPECT\(\)\|testify/mock\|gomock\|mockery\|go\.uber\.org/mock' -- '*.go' '*go.mod'` | major |
| K13 | Test support lives in a package named for its role (`orderstest`, `goldentest`): never `testutil`, `helpers` or `common` | `internal/testutil` | `git ls-files \| grep -E '/(testutil\|testutils\|helpers\|common\|util)/'`; `git grep -nE '^package (testutil\|helpers\|common)$' -- '*.go'` | minor |
| K14 | A fixture is an object named for its role (`harness`, `stockServer`, `scriptedTransport`, `fakeLocker`); a free function that drives the app or builds data is not one | `func doRequest(t *testing.T, …)` calling the router; `func makeOrder(t *testing.T) …` | `git grep -nE -A8 '^func [a-z][A-Za-z0-9]*\(.*testing\.(T\|TB)' -- <test> \| grep -E 'ServeHTTP\|httptest\.NewRecorder\|\.Build\(\|New[A-Z][A-Za-z]*\('` — a free function; methods on a fixture are exempt | minor |
| K15 | Never fake a type you do not own (`pgxpool.Pool`, `*sql.DB`, an SDK client): wrap it in your own interface and fake that | A test struct embedding `*pgxpool.Pool` | `git grep -nE '^\s+\*?(pgxpool\.Pool\|sql\.DB)$' -- <test>`; `git grep -nE -A4 'type (fake\|stub\|spy)[A-Za-z]* struct' -- <test> \| grep -E 'pgx\|sql\.'` | major |
| K16 | A fake a goroutine writes uses a mutex or an atomic; assert the fake's state, not how it was called | A fake's slice appended from two goroutines with no lock | `git grep -nE -A8 'type (fake\|stub\|spy)[A-Za-z]* struct' -- <test>`; opt-in `go test -race` | major |
| K17 | Code that waits is tested in a `synctest.Test` bubble; no clock interface is injected; a test never calls `time.Sleep` | `time.Sleep(50 * time.Millisecond)` in a test; `type Clock interface` | `git grep -n 'time\.Sleep(' -- <test>`; `git grep -nE 'type (Clock\|Timer)[A-Za-z]* interface' -- <prod>`; `git grep -n 'synctest' -- <test>` | major |
| K18 | Inside a bubble `t.Run` and `t.Parallel` are forbidden and a loopback `httptest.NewServer` is not used (a network block is not durable); on a `go 1.26` line the bubble runs over a fake `RoundTripper` | A `t.Run` inside `synctest.Test`; `NewTestServer` on 1.26 | `git grep -nE -A25 'synctest\.Test\(' -- <test> \| grep -E 't\.Run\(\|t\.Parallel\(\|httptest\.NewServer\('` | major |
| K19 | Ids and randomness are parameters or a seeded source; outbound HTTP is a `httptest` server or a `RoundTripper` func; the store is a hand-written fake of the consumer's interface; a handler test builds the real router with a stub service | A handler test that calls the handler function directly; the real clock | `git grep -nE 'httptest\.NewRecorder' -- <test>` against `git grep -nE 'NewRouter\|chi\.NewRouter' -- <test>` | major |
| K20 | Any test runs alone and in any order: `go test -race -shuffle=on -count=1 ./...` is the gate | A test passing only after another; CI with no `-shuffle` | opt-in `go test -race -shuffle=on -count=1 ./...`; `git grep -nE 'go test' -- '.github' 'Makefile' '*.yml' \| grep -v 'shuffle'` | major |
| K21 | A test owns the data it changes; the only package variables in a test binary are the `-update` flag and the `TestMain` fixture | A package-level slice every test appends to | `git grep -nE '^var [a-z]' -- <test>` | major |
| K22 | `goleak.VerifyTestMain(m)` in `TestMain` of any package that starts goroutines | A package with `errgroup` code and no `goleak` | `git grep -ln 'goleak\.VerifyTestMain' -- <test>` against `git grep -lE 'go func\(\|errgroup' -- <prod>` | major |
| K23 | Every new test was seen failing once; a bug fix ships a test that fails without the fix | A fix commit with no test; a test that passes with the guarded line deleted | `git log --format='%h %s' --name-only -- '*.go' \| grep -E '^[0-9a-f]{7,} (fix\|Fix)'` — each fix commit touches a `_test.go` | major |
| K24 | A large output is a golden file under `testdata/` behind an `-update` flag placed after the package | An inline 200-line expected string | `git grep -nE 'flag\.Bool\("update"' -- <test>`; `git ls-files -- '*testdata/*'` | minor |
| K25 | A parser or encoder over open input has a table, then a `rapid` property, then a fuzz target with its corpus committed | A `Parse` with a table only | `git grep -nE 'func Fuzz[A-Z]\|rapid\.Check' -- <test>`; `git ls-files -- '*testdata/fuzz/*'` | minor |
| K26 | `assert.Equal` compares representation: a `time.Time` with `Equal`, `.UTC()` or `WithinDuration`; a `decimal.Decimal` with its own `Equal` or `Cmp` | `assert.Equal(t, want, got)` on two `time.Time` | `git grep -nE 'assert\.Equal\(t, .*(time\.\|decimal\.\|\.UTC\(\))' -- <test>` | major |
| K27 | The coverage floor is ≥ 80% of statements of the code the change wrote, 90% for money, authorization and deletion | 64% over the changed files | opt-in the rule file's command: `go test -race -covermode=atomic -coverprofile=cover.out ./...`, the changed files' lines (`grep -E '/internal/orders/(quantity\|order)\.go:'`), then `go tool cover -func=changed.out \| tail -1` | major |
| K28 | No `-coverpkg=./...` and no `-tags integration` in the unit coverage command | A handler test counted as covering the domain | `git grep -nE 'coverpkg=\./\.\.\.\|-cover.*tags integration\|tags integration.*-cover' -- '.github' 'Makefile' '*.yml' '*.sh'` | major |
| K29 | Generated files, `main.go`, the config struct and the `*test` support packages are left out of coverage by name, never by lowering the number or by a build tag on code with behaviour | `//go:build !coverage` on a service file | `git grep -nE '^//go:build' -- <prod>`; `git grep -nE 'cover' -- 'Makefile' '.github' '*.yml' \| grep -E 'grep -v\|exclude'` | major |
| K30 | Only an asserting test counts: a test written to move the number is a finding | A `Test` that calls the unit and asserts nothing | `git grep -L -E 'assert\.\|require\.\|t\.(Error\|Errorf\|Fatal\|Fatalf)\|Equal\(' -- <test>` | major |
| K31 | The mutation tool (Gremlins, pinned) runs when the floor is met suspiciously fast | A 95% floor reached by one test file | `git grep -n 'gremlins' -- 'Makefile' '.github' '*.yml'` | minor |

---

## L — Config
*Owning skills: `patterns-apply`, `conventions-review`; `go-config.md`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| L1 | Configuration is one struct, read once in `main` and passed down; `os.Getenv` and `os.LookupEnv` appear nowhere else; `run` takes an injected `getenv` | `os.Getenv("DB_URL")` in a store | `git grep -nE 'os\.(Getenv\|LookupEnv\|Environ)\(' -- <prod> ':!cmd/*' ':!*/config/*'` | major |
| L2 | No secret in code, in a committed `.env` or in an example file; `.env.example` holds placeholders only | A password in a struct literal; a connection string with credentials; a committed `.env` | `git grep -niE '(password\|secret\|api_?key\|token)[A-Za-z_]* *(:=\|=\|:) *"[^"]{6,}"\|postgres://[^:@/ ]+:[^@ ]+@\|AKIA[0-9A-Z]{16}' -- '*.go' '*.yaml' '*.yml' '*.env*'`; `git ls-files \| grep -E '(^\|/)\.env$'` | blocker |
| L3 | A required secret or URL carries `required,notEmpty` and no `envDefault` | `env:"DB_PASSWORD" envDefault:"postgres"` — masks a missing and an empty variable | `git grep -nE 'env:"[A-Z_0-9]*(SECRET\|PASSWORD\|TOKEN\|KEY\|URL\|DSN)[A-Z_0-9]*[^"]*".*envDefault' -- '*.go'`; `git grep -nE 'env:"' -- '*config*.go' \| grep -vE 'required\|envDefault'` | major (a real credential as the default: blocker) |
| L4 | Every field is validated for shape at start (an absolute URL, `https` outside local, a port range, a duration range), and every invalid key is reported at once through `errors.Join` | Presence checked only; a malformed URL found at first use; the first error returned alone | `git grep -nE 'errors\.Join\(\|url\.(Parse\|ParseRequestURI)\|IsAbs' -- '*config*.go' '*/config/*.go'` | major |
| L5 | A number that drives a loop or a limit (interval, batch size, timeout, pool size) is clamped | `time.NewTicker(cfg.Interval)` with `0` allowed | `git grep -nE 'min\(\|max\(\|clamp\|Clamp' -- '*config*.go' '*/config/*.go'` against `git grep -nE 'Interval\|BatchSize\|Timeout\|MaxConns\|PoolSize' -- '*config*.go'` | minor |
| L6 | Hosts, URLs and the OTLP endpoint that differ per environment come from the environment; public URLs come from configuration, never the request's `Host` | `"https://api.internal.example"` in a service; `r.Host` building a link | `git grep -nE '"https?://[A-Za-z0-9.-]+' -- <prod>`; `git grep -nE 'r\.Host\b' -- <prod>` | major |
| L7 | `Debug` is never the production minimum log level | `LOG_LEVEL` defaulting to `debug`; `slog.LevelDebug` hard-coded | `git grep -niE 'LevelDebug\|LOG_LEVEL[^\n]*debug\|envDefault:"debug' -- '*.go' '*.yaml' '*.yml' '.env.example' 'deploy/*'` | blocker |
| L8 | A per-developer `.env` is gitignored and has a tracked `.env.example` beside it | `.env` tracked, or no example | `git check-ignore .env`; `git ls-files -- '*.env.example'` | minor |
| L9 | A new variable, secret, flag or permission a change needs is listed per environment in its description | A change adding `env:"X_URL"` with nothing in the PR | `git diff origin/main... -- '*config*.go' '*.env.example'`; read the PR description (`gh pr view`) | major |
| L10 | Variable names are consistent and namespaced, one spelling across modules | `ORDERS_MAX_LINES` beside `MAXLINES` | `git grep -ohE 'env:"[A-Z_0-9]+' -- '*.go' \| sort -u` | nit |
| L11 | A test that sets the environment uses `t.Setenv`, never with `t.Parallel` (it panics), or passes the `getenv` map | `t.Setenv` in a parallel test | `git grep -lE 't\.Setenv\(' -- <test> \| xargs grep -nE 't\.Parallel\(\)'` | major |

---

## M — Lint & module hygiene
*Owning skill: `rules` (`go-lint.md`'s "Enforced by the build" table and its `.golangci.yml`) · each row reads the project's config against the table; a row the config does not enforce is **minor**, a row turned off to pass a gate is **major** (`engineering:quality-constraints`)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| M1 | The config is a golangci-lint **v2** file that passes `config verify` | No `.golangci.yml`; a v1 file (no `version: "2"`), so every row below is unenforced | `git ls-files -- '*.golangci.y*ml'`; `git grep -L '^version: "\?2"\?' -- '*.golangci.y*ml'`; opt-in `golangci-lint config verify` | major |
| M2 | Errors: `errcheck`, `errorlint`, `nilerr`, `nilnil` | `errorlint` missing | `git grep -nE '^\s+- (errorlint\|nilerr\|nilnil)$' -- '*.golangci.y*ml'` (`errcheck` is in `default: standard`) | minor |
| M3 | `context`: `contextcheck`, `containedctx`, `noctx`, `fatcontext` | `noctx` missing | `git grep -nE '^\s+- (contextcheck\|containedctx\|noctx\|fatcontext)$' -- '*.golangci.y*ml'` | minor |
| M4 | State: `gochecknoglobals`, `gochecknoinits`, and `reassign` with the `decimal` package variables listed | `reassign` on its defaults (`EOF`, `Err.*`), which match none of shopspring's variables | `git grep -nE '^\s+- (gochecknoglobals\|gochecknoinits\|reassign)$' -- '*.golangci.y*ml'`; `git grep -nE 'DivisionPrecision\|ExpMaxIterations\|MarshalJSONWithoutQuotes\|MaxDecodeExponent\|PowPrecisionNegativeExponent' -- '*.golangci.y*ml'` (five) | minor |
| M5 | `govet.enable` names `copylocks`, `lostcancel` and `waitgroup` (`waitgroup` is not in the default set) | `waitgroup` missing | `git grep -nE '^\s+- (copylocks\|lostcancel\|waitgroup)$' -- '*.golangci.y*ml'` | minor |
| M6 | Structured logging: `sloglint` with constant message, `context: all`, `no-global: all` | `sloglint` missing or with `static-msg: false` | `git grep -nE -A8 'sloglint:' -- '*.golangci.y*ml'` | minor |
| M7 | Spans: `spancheck` with `end`, `record-error` and `set-status` | `spancheck` missing | `git grep -nE -A5 'spancheck:' -- '*.golangci.y*ml'` | minor |
| M8 | Concrete returns: `ireturn`, with the generated `…ResponseObject` returns excluded | `ireturn` flagging the strict server | `git grep -nE 'ireturn\|ResponseObject' -- '*.golangci.y*ml'` | minor |
| M9 | `exhaustive`, `bodyclose`, `musttag` | any missing | `git grep -nE '^\s+- (exhaustive\|bodyclose\|musttag)$' -- '*.golangci.y*ml'` | minor |
| M10 | `nolintlint` with `require-explanation` and `require-specific` | A bare `//nolint` accepted | `git grep -nE -A3 'nolintlint:' -- '*.golangci.y*ml'` | minor |
| M11 | Rows from a pgx v5 query have `Err` checked: `rowserrcheck` with `packages: [github.com/jackc/pgx/v5]` (without `packages` it sees nothing) | `rowserrcheck` enabled with no `packages` | `git grep -nE -A3 'rowserrcheck:' -- '*.golangci.y*ml'` | minor |
| M12 | `sqlclosecheck` is not relied on: v2.16.0 does not report an unclosed pgx v5 `Rows`, so enabling it gives no cover | A project that treats `sqlclosecheck` as the guard for unclosed rows | none — no linter sees it; read F26 | nit |
| M13 | `forbidigo` with `analyze-types: true`, so it sees through an import alias and matches a method by its type; every ban carries a `msg` | `analyze-types` unset; a ban with no `msg` | `git grep -nE 'analyze-types\|msg:' -- '*.golangci.y*ml'` | minor |
| M14 | The bans are present: `fmt.Print*`, `os.Getenv`/`os.LookupEnv`, `log.Fatal*`, `os.Exit`, `http.DefaultClient`/`Get`/`Head`/`Post`/`PostForm`, `decimal.NewFromFloat*`, `Decimal.InexactFloat64`/`Float64`/`IntPart`/`Div`, `time.Sleep` in tests | `IntPart` or `Div` missing from the list | `git grep -nE 'pattern: \^' -- '*.golangci.y*ml'` — each ban against the table | minor |
| M15 | Each path-scoped exclusion names the message it lifts, so lifting one ban never lifts another | An exclusion on `forbidigo` for `cmd/` with no `text:` | `git grep -nE -B3 -A4 'exclusions:' -- '*.golangci.y*ml'` | minor |
| M16 | `depguard` bans `io/ioutil`, `math/rand` v1, `github.com/pkg/errors`, a second decimal library and `log` outside `main` | `log` importable everywhere | `git grep -nE 'io/ioutil\|math/rand\$\|pkg/errors\|govalues/decimal\|pkg: log\$' -- '*.golangci.y*ml'` | minor |
| M17 | Tests: `testifylint`, `tparallel`, `thelper`, `usetesting`, and `testpackage` with `skip-regexp: ^$` | `testpackage` on its default skip list, so `export_test.go` passes | `git grep -nE '^\s+- (testifylint\|tparallel\|thelper\|usetesting\|testpackage)$' -- '*.golangci.y*ml'`; `git grep -n 'skip-regexp' -- '*.golangci.y*ml'` | minor |
| M18 | The correctness and security baseline: `govet`, `staticcheck`, `ineffassign`, `unused` (`standard`), `gosec`, `gocritic`, `unparam`, `recvcheck`, `durationcheck`, `copyloopvar` | `gosec` missing | `git grep -nE '^\s+- (gosec\|gocritic\|unparam\|recvcheck\|durationcheck\|copyloopvar)$' -- '*.golangci.y*ml'`; `git grep -n 'default: standard' -- '*.golangci.y*ml'` | minor |
| M19 | Formatting is `formatters.enable: [gofumpt, goimports]`, run by `golangci-lint fmt` — in v2 a formatter is not a linter | `gofmt` listed under `linters.enable` | `git grep -nE -A4 '^formatters:' -- '*.golangci.y*ml'`; opt-in `golangci-lint fmt --diff` prints nothing | minor |
| M20 | The integration lane is linted too: `run.build-tags: [integration]` (and gopls `buildFlags`) | Tagged files invisible to lint | `git grep -nE -A2 'build-tags' -- '*.golangci.y*ml'` | minor |
| M21 | A row is never turned off to pass a gate | A linter removed, a `exclusions` block widened or a `nolint` added in the commit that turns CI green | `git log -p --format='%h %s' -- '*.golangci.y*ml' \| grep -nE '^[0-9a-f]{7,} \|^-\s+- [a-z]+$\|^\+\s+(path\|linters\|text):'` | major |
| M22 | The `go` and `toolchain` lines are never raised as a side effect of `go get` | `go.mod` diff after a dependency bump moves the `go` line | same as A4 | major |
| M23 | `go mod tidy -diff` prints nothing; CI fails on a diff | Unused requirements; a missing `go.sum` entry | opt-in `go mod tidy -diff`; `git grep -n 'tidy -diff' -- '.github' 'Makefile' '*.yml' '*.yaml'` | major |
| M24 | Dev tools are `tool` directives in `go.mod`, run as `go tool <name>`: no `tools.go`, no global install a pipeline assumes | A `tools.go` with blank imports; `go install …@latest` in CI | `git ls-files -- '*tools.go'`; `git grep -nE '^tool ' -- '*go.mod'`; `git grep -nE 'go install .*@' -- '.github' 'Makefile' '*.yml'` | minor |
| M25 | No `replace` directive is committed | `replace example.com/x => ../x` | `git grep -nE '^replace \|^\s+[^ ]+ (v[^ ]+ )?=> ' -- '*go.mod'` | major |
| M26 | `govulncheck ./...` runs in CI and fails the build on a vulnerability the code reaches | No `govulncheck` step | opt-in `govulncheck ./...`; `git grep -n 'govulncheck' -- '.github' 'Makefile' '*.yml' '*.yaml'` | major |
| M27 | `go vet ./...` and `go vet -tags integration ./...` are clean and `golangci-lint fmt --diff` prints nothing | Vet failures ignored in CI | opt-in the three commands; read CI | major |
| M28 | A module that publishes nothing keeps `go.sum` committed; a vendored tree is regenerated and never edited | `go.sum` in `.gitignore`; a hand-edited `vendor/` | `git ls-files -- '*go.sum'`; `git log --format='%h %s' --diff-filter=M -- 'vendor/*'` | minor |

---

## N — Observability
*Owning skills (bundled in this plugin): `observability/opentelemetry-go`, `observability/structured-logging-go` · agent sibling: `observability-engineer-go` · the two invariants are **N10 and N11***

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| N1 | The service emits telemetry at all | No OTel SDK, no `log/slog` JSON handler — only `fmt.Println` or the `log` package | `git grep -nE 'go\.opentelemetry\.io/otel' -- '*go.mod'`; `git grep -ln 'log/slog' -- <prod>` | major |
| N2 | `log/slog` only: every call is a `*Context` method with a constant message and typed attributes, never `fmt.Sprintf` in the message | `slog.Info(fmt.Sprintf("order %s created", id))`; `slog.Info("x")` with no context | `git grep -nE 'slog\.(Debug\|Info\|Warn\|Error)\(' -- <prod>`; `git grep -nE 'slog\.[A-Za-z]+Context\(ctx, *fmt\.Sprintf' -- <prod>`; opt-in `golangci-lint run --enable-only sloglint` | major |
| N3 | No `log` package and no `fmt.Print*` outside `cmd/` | `log.Printf` in a service | `git grep -nE '"log"$\|\blog\.(Print\|Fatal\|Panic)\|fmt\.Print' -- <prod> ':!cmd/*'` | major |
| N4 | A type that holds a secret implements `slog.LogValuer` | A config struct with a `Password` field logged whole | `git grep -nE 'LogValue\(\)' -- <prod>` against `git grep -nE '(Secret\|Password\|Token\|Key) +string' -- <prod>` | major |
| N5 | Logs correlate to traces by trace id only, through the house handler that adds `trace_id` and `span_id` | No `trace_id` on a log line, so it cannot be pivoted to its trace | `git grep -nE 'trace_id\|span_id\|TraceID\(\)' -- <prod>` | major |
| N6 | New behaviour ships instrumented: a log per decision point, a span around each operation the auto-instrumentation misses, a metric per business event, every silent skip counted | An item skipped with `continue` and no metric and no log | `git grep -nE -B3 '^\s+continue$' -- <prod>`; `git grep -nE 'Int64Counter\|Float64Histogram\|Int64Histogram' -- <prod>` | major |
| N7 | Every span is ended | `ctx, span := tracer.Start(ctx, …)` with no `defer span.End()` | `git grep -nE -A2 'tracer\.Start\(\|\.Start\(ctx, "' -- <prod> \| grep -vE 'span\.End\(\)'`; opt-in `golangci-lint run --enable-only spancheck` | major |
| N8 | An error span records the error and sets the status | A failure path with no `RecordError` or `SetStatus` | `git grep -nE 'RecordError\|SetStatus' -- <prod>` against the span count | major |
| N9 | A span name is the route pattern or an operation name, never built from data | `tracer.Start(ctx, "order.process."+id)` | `git grep -nE 'Start\(ctx, *(fmt\.Sprintf\|"[^"]*" *\+)' -- <prod>` | major |
| N10 | **Bounded metric cardinality** — a per-record id is a span attribute, never a metric attribute | `attribute.String("order.id", id)` on a counter or histogram — one series per order | `git grep -nE -B3 -A3 'metric\.WithAttributes\(\|attribute\.Set' -- <prod>`; `git grep -niE 'attribute\.(String\|Int\|Int64)\("[a-z_.]*(_id\|\.id)"' -- <prod>` — read whether each sits on a metric | blocker |
| N11 | **The Collector is the seam** — no exporter pointing straight at Tempo, Prometheus or Loki | `otlptracegrpc.WithEndpoint("tempo:4317")`; a Prometheus scrape endpoint standing in for the pipeline | `git grep -niE 'otlp(trace\|metric\|log)(grpc\|http)\.New\|WithEndpoint\|OTEL_EXPORTER_OTLP\|promhttp\|prometheus\.New\|tempo\|loki' -- '*.go' '*.yaml' '*.yml' '.env.example' 'deploy/*'` | major |
| N12 | No secret or personal data in logs, spans, attributes or error text | `slog.InfoContext(ctx, "login", "password", pw)`; a token in an attribute | `git grep -niE 'slog\.[A-Za-z]+(Context)?\(.*(password\|token\|secret\|authorization\|card\|iban\|ssn\|email)' -- <prod>`; read the widest log calls | blocker |

---

## O — Comments
*Owning skill: [`engineering/code-comments`](../../../../../engineering/code-comments/SKILL.md) · `go.md` (Comments) · family-versus-per-finding reporting is the engine's: O1 is one family with a count and 3–5 cited sites, each **O3** is its own finding*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| O1 | No comments inside function bodies: no step markers, restatements, commented-out code or `TODO`/`FIXME`; extract and name the step | `// validate input`, `// now save`, `// TODO: handle retries` | `git grep -nP '^\t{2,}//' -- <prod>`; `git grep -nE '//\s*(TODO\|FIXME\|XXX\|HACK)' -- '*.go'` — a hit is never a finding until read | minor |
| O2 | A doc comment on an exported name only where the name cannot carry it: a non-obvious rule, a caller constraint, a deliberate deviation, a contract | `// GetUserID returns the user id.` | `git grep -nE -B1 '^(func\|type) [A-Z]' -- <prod> \| grep -E -- '-[0-9]+-// [A-Z][A-Za-z]* (returns\|gets\|sets\|is\|creates)'` | nit |
| O3 | A comment never claims an invariant the code does not enforce; a surviving comment is true and load-bearing | A comment describing behaviour the function no longer has — the comment is the defect, deletion is the fix | Read the code around every comment O1 and O2 surfaced; grep cannot decide this one | major |
| O4 | `//nolint:<linter> // <reason>` names its linter and gives its reason; `//go:build`, `//go:generate` and `//go:embed` are directives and stay | A bare `//nolint`; `//nolint:gosec` with no reason | `git grep -nE '//nolint' -- '*.go' \| grep -vE '//nolint:[a-z0-9,]+ // .+'` | minor |

---

## Section index — for the report's applicability matrix

| Letter | Section | Conditional? |
|---|---|---|
| A | Build health & version lane | always |
| B | Errors | always |
| C | Concurrency & context | always |
| D | State, types & zero values | always |
| E | Layering, simplicity & module boundaries | always |
| F | Persistence | pgx, sqlc or goose present |
| G | API | the service exposes HTTP |
| H | Contracts & generated code | an OpenAPI document or a `*.gen.go` file exists |
| I | Jobs | a loop, worker, relay or consumer exists |
| J | Money | any amount, price, fee, rate or balance in code or schema — **a float amount is J1 even with no money package** |
| K | Tests | always |
| L | Config | always |
| M | Lint & module hygiene | always — **a missing config is M1**, not N/A |
| N | Observability | always — **absence is N1**, not N/A |
| O | Comments | always |
