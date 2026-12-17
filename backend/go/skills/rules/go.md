---
paths:
  - "**/*.go"
---

<!-- be-go rules v1 (2026-12-17): core. Installed by /be-go:rules; edit the paths above to narrow them only for a repository that also holds Go it does not own, re-run to compare with the plugin's copy. -->

# Go backend code standards

Apply to every Go file you write, edit or review. Severity tags: **blocker** ships a bug or breaks security, **major** is a design or correctness problem, **minor** is style, **nit** is preference. Persistence, API, contracts, jobs, money, tests, config and lint have their own files.

**The codebase wins** where it consistently does otherwise. Read `go.mod` first: Go 1.27 is primary and 1.26 supported. Never use a form the `go` line lacks, never flag a 1.26 module for lacking a 1.27 one, never raise the `go` or `toolchain` line as a side effect (`go get` of a dependency that needs a newer Go rewrites it: diff `go.mod` after every `go get`). A `go` line below 1.26 is flagged, never targeted. *major*

## Simplicity and fixes

- The simplest thing that meets the requirement. No interface with one implementer that is not a fake at a process boundary, no forwarding layer, no unset config knob; every added parameter, field and option has a consumer. *major, fix by inlining*
- An interface is declared by the package that consumes it, holds one to three methods and is introduced for a second implementation or for a fake of a database, an outbound call or a clock. Functions return concrete types. No provider-side interface listing every method of a type, and no `StoreInterface` beside `Store`. *major*
- A single-method interface that holds no state is a `func` type. *minor*
- One pattern per problem. No DI container (`wire`, `fx`, `dig`), mediator, generic repository or base struct for reuse: constructors are wired in `cmd/<app>/main.go`. *major*
- A fix removes the cause, one failure mode per change, reusing the idiom already in the file: no hidden default, no retry past a bug, no relaxed validator, no `recover` or `_ =` that turns a failure into a value. A deliberate workaround is labelled, owned, measured and has a removal condition. *major*
- Cut structure, never correctness: validation, error handling, cancellation, disposal and tests stay.

## Errors

- No error is ignored: no `_ =` on an error result, no unchecked `Close`, no empty `if err != nil`. *major; blocker where the error decides money, authorization or deletion*
- Wrap with `%w` and say what was being attempted. Test an error with `errors.Is` or `errors.As` (`errors.AsType` from 1.26), never `==` on a wrapped error and never its message. *major*
- Handle an error or return it, never both: it is logged once, where it is handled, which is usually the HTTP error mapper. *major*
- A sentinel (`var ErrNotFound = errors.New(…)`) for a condition callers branch on, a typed error where the caller needs fields. A function documented to wrap a sentinel returns the wrapped form. *minor*
- Error text is lower-case, has no trailing period and never carries a secret or a request body. *minor; blocker for a secret*
- Never return a typed nil as an `error`: return the literal `nil` on the success path. *major*
- `panic` only for a programmer error found at start-up, in `main` or a constructor. One `recover` sits at the HTTP edge and one at the top of each goroutine the code starts; a library function never lets a panic cross its API. *major*

## `context`

- `ctx context.Context` is the first parameter and is never stored in a struct. *major*
- The request's context reaches every call that takes one. No `context.Background()` or `context.TODO()` in request code, and no new context built in a loop from the previous one. *major*
- Every outbound call runs under `context.WithTimeout` whose `cancel` is always called (`defer cancel()`), and the `*http.Client` has its own `Timeout` as the second line. *major*
- `context.WithoutCancel` only for work that must outlive the request and has a named owner that waits for it and a timeout of its own. *major*
- Context values carry request-scoped ids only (trace id, request id, tenant), under an unexported key type: never a dependency, a logger or an option. *major*
- Shutdown drains on a fresh timeout context, never the signal context that is already cancelled. *major*

## Goroutines and shared state

- Every goroutine has an owner that waits for it, can stop it and sees its error: `errgroup.WithContext` with `SetLimit`, or `sync.WaitGroup.Go` (1.25). No bare `go f()` in a handler: nothing waits, and a panic there ends the process. *blocker in a handler; major elsewhere*
- A `recover` at the top of every goroutine the code starts, turned into an error with the stack. *major*
- The sender closes a channel. Unbuffered by default; a buffer size is a stated capacity decision. Every send and receive that can block sits in a `select` with `ctx.Done()`. *major*
- A worker pool is an `errgroup` with a limit, never a hand-rolled `WaitGroup` with a jobs channel and a results channel. *minor*
- A `sync.Mutex` sits directly above the fields it guards, is held briefly and never across I/O or a channel operation; a getter returns a copy, never the map. A struct that holds a lock, a `WaitGroup` or any `sync` type is never copied and has pointer receivers (`copylocks`). *blocker for a copied lock; major otherwise*
- A data race is a blocker, and `go test -race` is the gate; no race is waved through as benign. *blocker*
- Typed `sync/atomic` values (`atomic.Int64`, `atomic.Pointer[T]`) for a counter or a published pointer, with no mixed atomic and plain access to one field. `sync.OnceValue` for lazy init that two goroutines may trigger; `OnceValues` caches the error too. *major*
- A `Ticker` is stopped, and a polling loop clamps its interval and jitters its first run (`go-jobs.md`). *minor*
- Shutdown runs in order: stop accepting, drain the servers on a fresh timeout context, stop the workers after the servers are down, flush telemetry on its own short budget, close the pool. *major*

## State, types and values

- No package-level mutable state and no `init` that does work or starts a goroutine; constants, error sentinels and `//go:embed` values are fine. A map of strategies is built in a constructor, never in a package-level `var`. *blocker for mutable state shared across requests; major for `init`*
- Never assign a dependency's package variable (`decimal.DivisionPrecision`, `decimal.MarshalJSONWithoutQuotes`): the assignment changes every caller in the process, and it races. *blocker*
- Unknown is not zero. A missing JSON field decodes to the zero value without an error, so an optional value is a pointer (or `omitzero` on the way out, 1.24), and a required value is validated by the constructor of its domain type. An enum's zero value is invalid (`iota + 1`), its `String` has an explicit default, and every switch over it is exhaustive. *major*
- Ids, quantities and money are defined types built by `New…` or `Parse…` that return an error; the handler converts the request's strings once, at the boundary, and the domain only holds valid values. Validation errors are joined with `errors.Join`; no struct-tag validator. *major*
- A value that changes the result is a required input, never an optional parameter or a default. *major*
- The pitfalls of the language, each its own finding: a write to a nil map (`make` it in the constructor); a field's slice returned or appended to (`slices.Clone`); map iteration order emitted (sort the keys); `:=` in an inner block shadowing `err`; `defer` inside a loop; `time.Time` compared with `==` (`Equal`); a nil slice marshalled as `null` where the contract says array. *major*
- Integer arithmetic on input-derived values is range-checked: Go wraps on overflow with no panic and a conversion truncates. *major*
- All receivers of a type are pointers or all are values. Embedding only for a real is-a of behaviour, never a `sync.Mutex`. Generics when the same body is written for a second type. *minor; major for an embedded mutex*
- Package names are short, lower-case and do not repeat the import path (`orders.Service`); none is `util`, `common`, `helpers`, `models` or `http`; there is no `pkg/`. *minor*
- A time-dependent decision takes `now time.Time` and a new id comes in as a parameter; randomness is a `*rand.Rand`; the environment is read in `main` only. No `if env == "test"` branch. *major*

## Money

- Money is `money.Money` (integer minor units and a currency) or `decimal.Decimal`, never `float32`, `float64` or `big.Float`, and rounded once by one named function with its mode in the signature. The rules, with their traps, are `go-money.md`. *blocker for float money; major otherwise*

## Layering and outbound calls

- The domain package imports no pgx, chi, OTel SDK or HTTP client. Infrastructure implements interfaces the consumer declares. *major*
- A module reaches another only through its exported API: never an import of `internal/<module>/internal/…` (the compiler refuses it), never a cross-module join or table read. *major*
- One `*http.Client` per outbound dependency, built in `main` with a `Timeout` and `otelhttp.NewTransport`. Never `http.DefaultClient` or `http.Get`: they have no timeout. Every request carries a context and its body is always closed. Retries only on idempotent calls, bounded, with backoff and jitter. *major*
- `http.Server` and `net/http/pprof` rules are in `go-api.md`.

## Logs, events and telemetry

- A state change and the event announcing it commit together (the outbox row is inserted in the same transaction), or the event is published after commit with a retry; never save-then-publish with no recovery. *major*
- `log/slog` only, JSON on stdout through the house handler: every call is a `*Context` method with a constant message and typed attributes, never `fmt.Sprintf` in the message, never `log` or `fmt.Print*`. A type that holds a secret implements `slog.LogValuer`. *major*
- New behaviour ships instrumented: a log per decision point, a span around each operation the auto-instrumentation misses, a metric per business event, and every silent skip counted. Correlate by trace id only. *major*
- Every span is ended (`defer span.End()`), an error span records the error and sets the status, and a span name is the route pattern or an operation name, never built from data. *major*
- A per-record id is a span attribute, never a metric attribute. *blocker*
- No secret or personal data in logs, spans, attributes or error text; no secret, connection string or hard-coded URL in code. *blocker; major for a URL*

## Generated code

- A file with a `// Code generated … DO NOT EDIT.` header (`*.gen.go`, sqlc output) is never edited by hand: change the contract, the query or the config and regenerate. CI regenerates and runs `git diff --exit-code`. *blocker*

## Comments

- No comments inside function bodies (step markers, restatements, commented-out code, `TODO`); extract and name the step. A comment never claims an invariant the code does not enforce. *minor; major when wrong*
- A doc comment on an exported name only where the name cannot carry it: a non-obvious rule, a caller constraint, a deliberate deviation, a contract. *nit*
- `//nolint:<linter> // <reason>` names its linter and gives its reason; `//go:build`, `//go:generate` and `//go:embed` are directives and stay. *minor*
