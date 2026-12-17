---
name: patterns
description: Use when deciding a design shape in Go (interface placement, strategy, error type, zero values). Triggers "interface or func here", "sentinel or typed error". Not for scaffolding (patterns-apply).
disable-model-invocation: true
---

# Go Design Patterns — Reference

Conceptual reference for patterns as Go expresses them. Most GoF patterns collapse into a language feature: Strategy is a `func` value, Decorator is a wrapper function, Factory is a `New…` constructor, Observer is a channel, Null Object is a usable zero value. **Reach for the language feature first; an interface, a generic or a new type is the last resort, not the default.**

Load `backend/_shared/pattern-guide` for the language-agnostic card (intent, when not to use, failure mode); this skill holds the Go "how". The house layout and stack are in the `be-go` rule files; this skill decides shapes, `patterns-apply` places them.

## Version policy

Detect the language version before answering: the `go` line and the `toolchain` line of `go.mod`, and the image in CI. **Go 1.27 primary, 1.26 supported.** Go supports a major release until two newer ones exist (go.dev/doc/devel/release, read 2026-12-17: 1.27 on 2026-08-19, 1.26 on 2026-02-10; 1.25 is out of support). A `go` line below 1.26 is flagged and never targeted. Never recommend a form newer than the project's `go` line, never flag a 1.26 module for lacking a 1.27 one, and never raise the `go` line as a side effect: `go get` of a dependency that needs a newer Go rewrites it, so diff `go.mod` after every `go get`. The version table at the end gives the line each form needs.

## Interfaces — declared where they are used

An interface is declared by the package that **consumes** it, holds one to three methods, and is introduced for a second implementation or for a fake at a process boundary (a database, an outbound HTTP call, a clock). The stdlib shows the size: Effective Go notes that interfaces with one or two methods are common and named for the method (go.dev/doc/effective_go, "Interfaces").

```go
type OrderStore interface {
	Find(ctx context.Context, id OrderID) (Order, error)
}

type Service struct {
	store OrderStore
}

func NewService(store OrderStore) *Service {
	return &Service{store: store}
}
```

- **Accept the small interface, return the concrete type.** The caller gets every method of what you built and decides which seam it needs. A constructor that returns an interface hides the type from the caller who needs its other methods. Effective Go makes one exception, for an unexported type that exists only to satisfy an interface (`crc32.NewIEEE` returns `hash.Hash32`); the house lint `ireturn` flags that form, so use it only with a recorded reason.
- **The earn-it criterion:** a second implementation exists now, or a test needs a fake of an outbound seam. "We might switch databases" does not earn one. A store type with methods is the default; extract the interface in the package that calls it when the second need arrives.
- **A `func` type replaces a one-method interface that holds no state** (`type FeeFunc func(subtotal money.Money) (money.Money, error)`), and `http.HandlerFunc` is the model.
- **No provider-side interface listing every method of a type.** The package that defines `Store` does not also define `StoreInterface`; each consumer declares the two or three methods it calls.

## The GoF names, in Go

| Pattern | Go form | Earned when |
|---|---|---|
| Strategy | A `func` value, or a map from the discriminator to a `func`, built in the constructor | Two or more behaviours chosen at run time by a value. One behaviour is a function |
| Decorator | `func(http.Handler) http.Handler`, or a struct wrapping the consumer's interface | A cross-cutting concern (limits, timing, auth) wraps many handlers or one seam, and the wrapped code stays unaware |
| Factory | A `New…` constructor returning `(T, error)`; `Parse…` for text input | Construction can fail or must establish an invariant. A struct literal with no invariant needs none |
| Options | A config struct passed to the constructor | Two or more settings. Functional options only for a constructor with three or more optional settings and a public API that outlives its callers |
| Builder | Test data only (`OrderBuilder` with `With…` methods) | A test type with four or more fields; production code uses the constructor |
| Observer | A channel, or a `func` callback registered once | Several receivers of one event, with an owner for the goroutine that delivers it (`concurrency`) |
| Null Object | The usable zero value, or a no-op implementation of the consumer's interface | The caller would otherwise test for `nil` on every call |

```go
type FeeFunc func(subtotal money.Money) (money.Money, error)

type Shipping struct {
	fees map[string]FeeFunc
}

func NewShipping() Shipping {
	return Shipping{fees: map[string]FeeFunc{
		"standard": func(subtotal money.Money) (money.Money, error) { return subtotal.DivInt(100, money.HalfToEven) },
		"express":  func(subtotal money.Money) (money.Money, error) { return subtotal.DivInt(50, money.HalfToEven) },
	}}
}

func (s Shipping) Fee(method string, subtotal money.Money) (money.Money, error) {
	fee, ok := s.fees[method]
	if !ok {
		return money.Money{}, fmt.Errorf("shipping method %q: %w", method, ErrNotFound)
	}
	return fee(subtotal)
}
```

The map lives in a constructor, never in a package-level `var`: package-level mutable state is a finding. An unknown key is an error, never a silent default.

```go
func MaxBody(limit int64) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			r.Body = http.MaxBytesReader(w, r.Body, limit)
			next.ServeHTTP(w, r)
		})
	}
}
```

```go
type Option func(*Client)

func WithTimeout(seconds int) Option { return func(c *Client) { c.timeout = seconds } }

func NewClient(baseURL string, opts ...Option) *Client {
	c := &Client{baseURL: baseURL, timeout: 5}
	for _, opt := range opts {
		opt(c)
	}
	return c
}
```

**Not used in this house:** a DI container (`wire`, `fx`, `dig`: constructors are wired in `cmd/<app>/main.go`), a mediator, a generic repository, a base struct for reuse. sqlc's `*Queries` is the data access; a store type wraps it only to map errors and own transactions. Validation is the constructors of domain types, joined with `errors.Join`, not a struct-tag validator.

## Errors are values

| Situation | Use |
|---|---|
| A condition callers branch on, with no extra data | A sentinel: `var ErrNotFound = errors.New("not found")` |
| A caller needs fields from the failure | A typed error with an `Error() string` method, matched with `errors.AsType` |
| Context for the reader | Wrap with `%w` and say what was being attempted |
| A broken invariant at start-up | `panic`, in `main` or a constructor only |

```go
func (s *Service) Order(ctx context.Context, id OrderID) (Order, error) {
	order, err := s.store.Find(ctx, id)
	if err != nil {
		return Order{}, fmt.Errorf("find order %s: %w", id, err)
	}
	return order, nil
}

func Describe(err error) string {
	if errors.Is(err, ErrNotFound) {
		return "missing"
	}
	if conflict, ok := errors.AsType[*ConflictError](err); ok {
		return "conflict: " + conflict.Constraint
	}
	return "unexpected"
}
```

- **Test an error with `errors.Is` or `errors.As`, never `==` on a wrapped error and never its message.** `errors.AsType[E]` (1.26) is the generic, type-safe form of `As` (pkg.go.dev/errors).
- **Handle an error or return it, never both.** It is logged once, where it is handled, which is usually the HTTP edge's error mapper. A function that logs and returns makes one failure three log lines.
- **A function documented to wrap a sentinel returns the wrapped form**, never the underlying error directly, so callers match on the sentinel (go.dev/blog/go1.13-errors).
- **`panic` is for a programmer error found at start-up.** One `recover` sits at the HTTP edge and one at the top of each goroutine the service owns (`concurrency`); a library function never lets a panic cross its API.
- **Error text is lower-case, has no trailing period, and never carries a secret or a request body.**

## Zero values — unknown is not zero

A missing JSON field decodes to the zero value without an error, so `{}` is a valid `Order` with amount `0` unless the code says otherwise.

- **An optional value is a pointer** (`Note *string`), or `omitzero` on the way out (1.24+, go.dev/doc/go1.24). **A required value is validated** by the constructor of its domain type.
- **An enum's zero value is invalid**: start at `iota + 1`, give the type a `String` method with an explicit error default, and run `exhaustive` on every switch over it.

```go
type Status int

const (
	StatusPending Status = iota + 1
	StatusPaid
	StatusCancelled
)

func (s Status) String() string {
	switch s {
	case StatusPending:
		return "pending"
	case StatusPaid:
		return "paid"
	case StatusCancelled:
		return "cancelled"
	default:
		return fmt.Sprintf("status(%d)", int(s))
	}
}
```

- **Make the zero value usable where it can be** (`sync.Mutex`, `bytes.Buffer`, a struct whose zero fields are valid), and say in the doc comment when it cannot be.

## Domain types — parse at the edge

Ids, money and quantities are defined types (`type OrderID string`), built by a `New…` or `Parse…` that returns an error. The handler converts the request's strings once, at the boundary; the domain only ever holds valid values. Money follows the `money` skill, never a bare `int64` or `float64`.

```go
type OrderID string

var ErrInvalidOrderID = errors.New("invalid order id")

func ParseOrderID(raw string) (OrderID, error) {
	id, err := uuid.Parse(raw)
	if err != nil {
		return "", fmt.Errorf("parse order id %q: %w", raw, ErrInvalidOrderID)
	}
	return OrderID(id.String()), nil
}
```

`uuid.Parse` accepts braced, `urn:uuid:` and unhyphenated forms (go.dev/doc/go1.27, the new `uuid` package); the constructor returns the canonical form, so equal ids compare equal.

## Embedding, generics, receivers, packages

- **Embedding is for a real is-a of behaviour**: a struct that must expose every method of the embedded type. Never embed a `sync.Mutex` (its `Lock` and `Unlock` become exported API), and never embed to save typing; name the field and call through it (Effective Go, "Embedding").
- **Generics when the same body is written for a second type** (`Map`, `Filter`-style helpers, a typed cache). Methods of an interface can never have type parameters, so a generic repository interface does not exist in Go. Generic methods on concrete types arrive in 1.27 (go.dev/doc/go1.27).
- **Receivers: all pointer or all value per type.** A type holding a `sync.Mutex`, a `WaitGroup` or any `sync` type is never copied (pkg.go.dev/sync: values of its types should not be copied); `go vet`'s `copylocks` finds it.
- **Packages have short lower-case names that do not repeat the import path** (`orders.Service`, not `orders.OrdersService`), and none is named `util`, `common`, `helpers`, `models` or `http`. Dependencies point inwards; **an import cycle is design feedback** — extract the shared type or move the dependency behind the consumer's interface, never an `init` workaround. `internal/` is the boundary: the compiler refuses an import of it from outside the module (go.dev/doc/modules/layout). There is no `pkg/`; the official layout never uses it.

## Language pitfalls — the short list

| Pitfall | Consequence | Instead |
|---|---|---|
| Write to a nil map (`var m map[string]int; m["a"] = 1`) | Panics | `make` the map in the constructor |
| A typed nil returned as `error` (`var e *MyErr; return e`) | The interface is not `nil`, so `err != nil` is true | Return the literal `nil` on the success path |
| `append` onto a slice with spare capacity, or returning a field's slice | Two slices share storage; a write shows through | `slices.Clone` before returning or before appending (pkg.go.dev/slices) |
| Relying on map iteration order | Different order on each run, flaky output | Sort the keys (`slices.Sorted(maps.Keys(m))`) before emitting |
| `err :=` inside an `if` or `for` block | A new `err` shadows the outer one; the outer stays `nil` | Assign with `=` to the declared `err`, or return inside the block |
| `defer` inside a loop | Runs at function end, so files and locks pile up | Move the loop body into a function |
| `a == b` on `time.Time` | Compares location and the monotonic reading; equal instants differ (pkg.go.dev/time) | `a.Equal(b)` |
| Integer arithmetic on input-derived values | Wraps on overflow with no panic; a conversion (`int32(x)`) truncates | Checked arithmetic and a range check before converting; money in the `money` skill |
| A `float64` variable holding a money value | `price := 19.99; int64(price * 100)` is `1998` | Parse to minor units from the string |
| A closure over the loop variable on a `go` line before 1.22 | Every goroutine sees the last value | 1.22 and later give each iteration its own variable (go.dev/doc/go1.22); on an older line, copy it |
| A nil slice marshalled by `encoding/json` | Encodes as `null`, which a contract that says "array" rejects | Initialise as `[]T{}` where the response is built (pkg.go.dev/encoding/json) |
| Decoding with `encoding/json` | Field names match case-insensitively and unknown fields are ignored (v1 behaviour, pkg.go.dev/encoding/json) | `Decoder.DisallowUnknownFields` where the contract says so; a typed request struct |
| Reading an optional JSON field into a value type | A missing field is the zero value | A pointer, or a `Valid` flag set by the decoder |
| `time.Sleep` to wait for a condition | Slow and flaky | A channel, a `context` deadline, or `synctest` in tests |

## Versions each form needs

Read from the release notes on 2026-12-17; a form needs the `go` line shown or newer.

| Form | `go` line | Source |
|---|---|---|
| Per-iteration loop variables; `ServeMux` method and wildcard patterns | 1.22 | go.dev/doc/go1.22 |
| Range-over-func, the `iter` package; `go mod tidy -diff` | 1.23 | go.dev/doc/go1.23 |
| `tool` directives and `go get -tool`; `testing.T.Context`; `testing.B.Loop`; `omitzero`; `os.Root` | 1.24 | go.dev/doc/go1.24 |
| `testing/synctest`; `sync.WaitGroup.Go`; `http.CrossOriginProtection`; cgroup-aware `GOMAXPROCS`; the `waitgroup` vet analyzer | 1.25 | go.dev/doc/go1.25 |
| `errors.AsType`; `slog.NewMultiHandler`; the Green Tea collector on by default | 1.26 | go.dev/doc/go1.26 |
| The `uuid` package; generic methods; `httptest.NewTestServer`; `synctest.Sleep`; the `goroutineleak` profile (experimental in 1.26) | 1.27 | go.dev/doc/go1.27 |
