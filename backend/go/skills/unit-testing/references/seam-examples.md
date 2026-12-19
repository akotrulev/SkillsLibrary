# Go unit tests — seams, doubles and fixtures

The files behind `unit-testing`, from one scratch module (`example.com/shop`, `go 1.27`, testify v1.12.1, rapid v1.3.0, goleak v1.3.0, chi v5.5.0, `github.com/shopspring/decimal` v1.6.0). Every source file is one whole fenced block under its path in the module. Write the files, run `go mod tidy` once to write `go.sum`, then `gofmt -l .`, `go vet ./...` and `go test -race -shuffle=on -count=1 ./...`: they were run that way on 2026-12-17 on `golang:1.27` (go1.27.5), from files extracted out of this document into an empty directory. The 1.26 subset is the module with `internal/inventory/client_test.go` left out and the `go` line set to `1.26` (that file is the only one that uses `httptest.NewTestServer`); it was run on `golang:1.26` (go1.26.12) with `GOTOOLCHAIN=local`. Nothing in it is a plugin file: a project copies the shape, not the names.

Contents:

- `go.mod`
- The code under test
- Time that decides: a parameter
- Time that waits: a synctest bubble
- What an older go line does
- Ids, randomness and configuration
- The store: a hand fake of the consumer's interface
- Test data: a builder
- Handlers through the real router
- Golden file, property and fuzz
- Equality traps

## `go.mod`

`go.mod`

```text
module example.com/shop

go 1.27

require (
	github.com/go-chi/chi/v5 v5.5.0
	github.com/shopspring/decimal v1.6.0
	github.com/stretchr/testify v1.12.1
	go.uber.org/goleak v1.3.0
	pgregory.net/rapid v1.3.0
)

require go.yaml.in/yaml/v3 v3.0.5 // indirect
```

## The code under test

Small on purpose: a domain with constructors that return errors, a service over a consumer-declared `Store`, an HTTP layer, an outbound client with retry, and a config reader. The tests below are the point; the code is here so they compile.

`internal/orders/quantity.go`

```go
package orders

import "errors"

const MaxQuantity = 1000

var (
	ErrQuantityTooSmall = errors.New("quantity is below 1")
	ErrQuantityTooLarge = errors.New("quantity is above 1000")
)

type Quantity int

func NewQuantity(raw int) (Quantity, error) {
	switch {
	case raw < 1:
		return 0, ErrQuantityTooSmall
	case raw > MaxQuantity:
		return 0, ErrQuantityTooLarge
	}
	return Quantity(raw), nil
}
```

`internal/orders/sku.go`

```go
package orders

import (
	"errors"
	"fmt"
	"strings"
)

var ErrInvalidSKU = errors.New("a sku is three letters, a dash and four digits")

type SKU struct {
	text string
}

func ParseSKU(raw string) (SKU, error) {
	text := strings.ToUpper(strings.TrimSpace(raw))
	if !isSKU(text) {
		return SKU{}, fmt.Errorf("parse sku %q: %w", raw, ErrInvalidSKU)
	}
	return SKU{text: text}, nil
}

func (s SKU) String() string {
	return s.text
}

func isSKU(text string) bool {
	if len(text) != 8 || text[3] != '-' {
		return false
	}
	for i := range 3 {
		if text[i] < 'A' || text[i] > 'Z' {
			return false
		}
	}
	for i := 4; i < 8; i++ {
		if text[i] < '0' || text[i] > '9' {
			return false
		}
	}
	return true
}
```

`internal/orders/order.go`

```go
package orders

import (
	"errors"
	"fmt"
	"os"
	"strings"
	"time"
)

const CancelWindow = 24 * time.Hour

var ErrEmptyCart = errors.New("an order needs at least one line")

type Status string

const StatusPlaced Status = "placed"

type Line struct {
	SKU      SKU
	Quantity Quantity
}

type LineInput struct {
	SKU      string
	Quantity int
}

type PlaceOrder struct {
	Reference string
	Lines     []LineInput
}

type Order struct {
	ID        string
	Reference string
	Lines     []Line
	Status    Status
	PlacedAt  time.Time
}

func NewOrder(id string, cmd PlaceOrder, now time.Time) (Order, error) {
	if len(cmd.Lines) == 0 {
		return Order{}, ErrEmptyCart
	}
	lines := make([]Line, 0, len(cmd.Lines))
	var failures []error
	for _, input := range cmd.Lines {
		sku, skuErr := ParseSKU(input.SKU)
		quantity, quantityErr := NewQuantity(input.Quantity)
		failures = append(failures, skuErr, quantityErr)
		lines = append(lines, Line{SKU: sku, Quantity: quantity})
	}
	if err := errors.Join(failures...); err != nil {
		return Order{}, err
	}
	return Order{ID: id, Reference: cmd.Reference, Lines: lines, Status: StatusPlaced, PlacedAt: now}, nil
}

func (o Order) CanCancel(now time.Time) bool {
	return !now.After(o.PlacedAt.Add(CancelWindow))
}

func (o Order) Receipt() string {
	var receipt strings.Builder
	fmt.Fprintf(&receipt, "Order %s placed %s\n", o.ID, o.PlacedAt.UTC().Format(time.RFC3339))
	for _, line := range o.Lines {
		fmt.Fprintf(&receipt, "%s x %d\n", line.SKU, line.Quantity)
	}
	return receipt.String()
}

func (o Order) SaveReceipt(path string) error {
	if err := os.WriteFile(path, []byte(o.Receipt()), 0o600); err != nil {
		return fmt.Errorf("save receipt of %s: %w", o.ID, err)
	}
	return nil
}
```

`internal/orders/service.go`

```go
package orders

import (
	"context"
	"errors"
	"fmt"
	"time"
)

var ErrNotFound = errors.New("order not found")

type Store interface {
	Save(ctx context.Context, order Order) error
	Get(ctx context.Context, id string) (Order, error)
}

type Service struct {
	store Store
	newID func() string
}

func NewService(store Store, newID func() string) *Service {
	return &Service{store: store, newID: newID}
}

func (s *Service) Place(ctx context.Context, cmd PlaceOrder, now time.Time) (Order, error) {
	order, err := NewOrder(s.newID(), cmd, now)
	if err != nil {
		return Order{}, err
	}
	if err := s.store.Save(ctx, order); err != nil {
		return Order{}, fmt.Errorf("save order %s: %w", order.ID, err)
	}
	return order, nil
}

func (s *Service) Get(ctx context.Context, id string) (Order, error) {
	order, err := s.store.Get(ctx, id)
	if err != nil {
		return Order{}, fmt.Errorf("get order %s: %w", id, err)
	}
	return order, nil
}
```

## Time that decides: a parameter

`CanCancel` decides from `now`, so its test passes a value and no clock exists. The window's edge is two rows: the last instant allowed, and one nanosecond after it. `placedAt` is a package-level value the order tests share. The same file holds the tests of `NewOrder` (the expected `orders.Order` is written out as a literal) and of `SaveReceipt` (into `t.TempDir()`).

The success and failure tables are separate tests, and the failure table is the one `SKILL.md` shows.

`internal/orders/quantity_test.go`

```go
package orders_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/orders"
)

func TestNewQuantity_AcceptsTheWholeRange(t *testing.T) {
	cases := []struct {
		name string
		raw  int
		want orders.Quantity
	}{
		{"the smallest", 1, 1},
		{"the largest", orders.MaxQuantity, 1000},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := orders.NewQuantity(tc.raw)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got)
		})
	}
}

func TestNewQuantity_RejectsWhatIsOutOfRange(t *testing.T) {
	cases := []struct {
		name string
		raw  int
		want error
	}{
		{"zero", 0, orders.ErrQuantityTooSmall},
		{"one above the largest", orders.MaxQuantity + 1, orders.ErrQuantityTooLarge},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := orders.NewQuantity(tc.raw)

			require.ErrorIs(t, err, tc.want)
		})
	}
}
```

`internal/orders/order_test.go`

```go
package orders_test

import (
	"io/fs"
	"os"
	"path/filepath"
	"testing"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/goldentest"
	"example.com/shop/internal/orders"
	"example.com/shop/internal/orders/orderstest"
)

var placedAt = time.Date(2026, 12, 17, 9, 0, 0, 0, time.UTC)

func TestNewOrder_PlacesEveryLine(t *testing.T) {
	cmd := orders.PlaceOrder{
		Reference: "REF-1",
		Lines:     []orders.LineInput{{SKU: "abc-1234", Quantity: 2}, {SKU: "XYZ-0001", Quantity: 10}},
	}

	got, err := orders.NewOrder("ord-1", cmd, placedAt)

	require.NoError(t, err)
	assert.Equal(t, orders.Order{
		ID:        "ord-1",
		Reference: "REF-1",
		Lines: []orders.Line{
			{SKU: orderstest.ASKU(t, "ABC-1234"), Quantity: 2},
			{SKU: orderstest.ASKU(t, "XYZ-0001"), Quantity: 10},
		},
		Status:   orders.StatusPlaced,
		PlacedAt: placedAt,
	}, got)
}

func TestNewOrder_RejectsAnEmptyCart(t *testing.T) {
	_, err := orders.NewOrder("ord-1", orders.PlaceOrder{}, placedAt)

	assert.ErrorIs(t, err, orders.ErrEmptyCart)
}

func TestNewOrder_ReportsEveryFailureOfALine(t *testing.T) {
	cmd := orders.PlaceOrder{Lines: []orders.LineInput{{SKU: "nope", Quantity: 5000}}}

	_, err := orders.NewOrder("ord-1", cmd, placedAt)

	require.ErrorIs(t, err, orders.ErrInvalidSKU)
	assert.ErrorIs(t, err, orders.ErrQuantityTooLarge)
}

func TestOrder_CanCancel_UntilTheWindowCloses(t *testing.T) {
	cases := []struct {
		name string
		now  time.Time
		want bool
	}{
		{"right after placing", placedAt, true},
		{"on the last instant of the window", placedAt.Add(orders.CancelWindow), true},
		{"one nanosecond after the window", placedAt.Add(orders.CancelWindow + time.Nanosecond), false},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			order := orderstest.AnOrder(t).PlacedAt(placedAt).Build()

			assert.Equal(t, tc.want, order.CanCancel(tc.now))
		})
	}
}

func TestOrder_Receipt_MatchesTheGoldenFile(t *testing.T) {
	order := orderstest.AnOrder(t).WithLines(
		orders.Line{SKU: orderstest.ASKU(t, "ABC-1234"), Quantity: 2},
		orders.Line{SKU: orderstest.ASKU(t, "XYZ-0001"), Quantity: 10},
	).Build()

	goldentest.Equal(t, "receipt.golden", order.Receipt())
}

func TestOrder_SaveReceipt_WritesTheReceipt(t *testing.T) {
	order := orderstest.AnOrder(t).Build()
	path := filepath.Join(t.TempDir(), "receipt.txt")

	require.NoError(t, order.SaveReceipt(path))

	written, err := os.ReadFile(path)
	require.NoError(t, err)
	assert.Equal(t, "Order ord-1 placed 2026-12-17T09:00:00Z\nABC-1234 x 2\n", string(written))
}

func TestOrder_SaveReceipt_ReportsAnUnwritablePath(t *testing.T) {
	order := orderstest.AnOrder(t).Build()
	path := filepath.Join(t.TempDir(), "missing", "receipt.txt")

	err := order.SaveReceipt(path)

	assert.ErrorIs(t, err, fs.ErrNotExist)
}
```

`TestOrder_Receipt_MatchesTheGoldenFile` is the golden test described under "Golden file, property and fuzz"; the file it reads is `internal/orders/testdata/receipt.golden`, shown there.

## Time that waits: a synctest bubble

`Available` sleeps between attempts: 100 ms, then 200 ms. Run in a `synctest.Test` bubble the sleeps cost no real time, and `time.Since(start)` is exactly `300ms`, so the delay sequence is an assertion and not a guess.

`internal/inventory/client.go`

```go
package inventory

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"time"
)

var ErrUnavailable = errors.New("inventory unavailable")

const maxBodyBytes = 1 << 20

type Client struct {
	http     *http.Client
	baseURL  string
	attempts int
	backoff  time.Duration
}

func NewClient(httpClient *http.Client, baseURL string, attempts int, backoff time.Duration) *Client {
	return &Client{http: httpClient, baseURL: baseURL, attempts: attempts, backoff: backoff}
}

func (c *Client) Available(ctx context.Context, sku string) (int, error) {
	delay := c.backoff
	var lastErr error
	for attempt := 1; attempt <= c.attempts; attempt++ {
		available, retryable, err := c.fetch(ctx, sku)
		if err == nil {
			return available, nil
		}
		lastErr = err
		if !retryable || attempt == c.attempts {
			break
		}
		if err := wait(ctx, delay); err != nil {
			return 0, fmt.Errorf("get stock of %s: %w", sku, err)
		}
		delay *= 2
	}
	return 0, fmt.Errorf("get stock of %s: %w", sku, lastErr)
}

func (c *Client) fetch(ctx context.Context, sku string) (available int, retryable bool, err error) {
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, c.baseURL+"/stock/"+url.PathEscape(sku), nil)
	if err != nil {
		return 0, false, fmt.Errorf("build request: %w", err)
	}
	response, err := c.http.Do(request)
	if err != nil {
		return 0, true, fmt.Errorf("%w: %w", ErrUnavailable, err)
	}
	defer func() { _ = response.Body.Close() }()

	if response.StatusCode >= http.StatusInternalServerError {
		return 0, true, fmt.Errorf("status %d: %w", response.StatusCode, ErrUnavailable)
	}
	if response.StatusCode != http.StatusOK {
		return 0, false, fmt.Errorf("status %d: %w", response.StatusCode, ErrUnavailable)
	}
	var stock struct {
		Available int `json:"available"`
	}
	if err := json.NewDecoder(io.LimitReader(response.Body, maxBodyBytes)).Decode(&stock); err != nil {
		return 0, false, fmt.Errorf("decode stock: %w: %w", ErrUnavailable, err)
	}
	return stock.Available, false, nil
}

func wait(ctx context.Context, delay time.Duration) error {
	timer := time.NewTimer(delay)
	defer timer.Stop()
	select {
	case <-timer.C:
		return nil
	case <-ctx.Done():
		return ctx.Err()
	}
}
```

The tests. Read them for these decisions:

- `httptest.NewTestServer(t, handler)` is the in-memory network (Go 1.27). Its client sends every request to the server whatever the URL says, and `t.Cleanup` shuts it down, inside the bubble.
- The fault is a fixture, not a branch: `stockServer.statuses` is the script (`503, 503, 200`; the last status repeats), and the test body is one call and its assertions.
- The failure table is separate from the success tests. `synctest.Test` forbids `t.Run` inside the bubble, so the table's `t.Run` goes **outside** and the bubble inside it.
- A deadline test needs no goroutine: a context with a 250 ms timeout in the bubble expires at exactly `250ms`, mid-way through the second wait.
- `goleak.VerifyTestMain` runs in `TestMain` for the package.

`internal/inventory/client_test.go`

```go
package inventory_test

import (
	"context"
	"fmt"
	"net/http"
	"net/http/httptest"
	"sync/atomic"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/inventory"
)

type stockServer struct {
	statuses  []int
	available int
	calls     atomic.Int32
}

func (s *stockServer) ServeHTTP(w http.ResponseWriter, _ *http.Request) {
	status := s.statuses[min(int(s.calls.Add(1))-1, len(s.statuses)-1)]
	w.WriteHeader(status)
	if status == http.StatusOK {
		_, _ = fmt.Fprintf(w, `{"available":%d}`, s.available)
	}
}

func TestClient_Available_ReturnsTheStock(t *testing.T) {
	stock := &stockServer{statuses: []int{http.StatusOK}, available: 7}
	server := httptest.NewTestServer(t, stock)
	client := inventory.NewClient(server.Client(), server.URL, 3, time.Millisecond)

	got, err := client.Available(t.Context(), "ABC-1234")

	require.NoError(t, err)
	assert.Equal(t, 7, got)
}

func TestClient_Available_RetriesAServerErrorWithDoublingBackoff(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		stock := &stockServer{statuses: []int{503, 503, 200}, available: 7}
		server := httptest.NewTestServer(t, stock)
		client := inventory.NewClient(server.Client(), server.URL, 3, 100*time.Millisecond)
		start := time.Now()

		got, err := client.Available(t.Context(), "ABC-1234")

		require.NoError(t, err)
		assert.Equal(t, 7, got)
		assert.Equal(t, int32(3), stock.calls.Load())
		assert.Equal(t, 300*time.Millisecond, time.Since(start))
	})
}

func TestClient_Available_GivesUp(t *testing.T) {
	cases := []struct {
		name        string
		statuses    []int
		wantCalls   int32
		wantElapsed time.Duration
	}{
		{"every attempt fails with a 503", []int{503}, 3, 300 * time.Millisecond},
		{"a 404 is not retried", []int{404, 200}, 1, 0},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			synctest.Test(t, func(t *testing.T) {
				stock := &stockServer{statuses: tc.statuses}
				server := httptest.NewTestServer(t, stock)
				client := inventory.NewClient(server.Client(), server.URL, 3, 100*time.Millisecond)
				start := time.Now()

				_, err := client.Available(t.Context(), "ABC-1234")

				require.ErrorIs(t, err, inventory.ErrUnavailable)
				assert.Equal(t, tc.wantCalls, stock.calls.Load())
				assert.Equal(t, tc.wantElapsed, time.Since(start))
			})
		})
	}
}

func TestClient_Available_StopsWaitingWhenTheDeadlinePasses(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		stock := &stockServer{statuses: []int{503}}
		server := httptest.NewTestServer(t, stock)
		client := inventory.NewClient(server.Client(), server.URL, 5, 100*time.Millisecond)
		ctx, cancel := context.WithTimeout(t.Context(), 250*time.Millisecond)
		t.Cleanup(cancel)
		start := time.Now()

		_, err := client.Available(ctx, "ABC-1234")

		require.ErrorIs(t, err, context.DeadlineExceeded)
		assert.Equal(t, 250*time.Millisecond, time.Since(start))
	})
}

func TestClient_Available_OverLoopbackBeforeGo127(t *testing.T) {
	stock := &stockServer{statuses: []int{503, 200}, available: 4}
	server := httptest.NewServer(stock)
	t.Cleanup(server.Close)
	client := inventory.NewClient(server.Client(), server.URL, 3, time.Millisecond)

	got, err := client.Available(t.Context(), "ABC-1234")

	require.NoError(t, err)
	assert.Equal(t, 4, got)
}
```

`internal/inventory/main_test.go`

```go
package inventory_test

import (
	"testing"

	"go.uber.org/goleak"
)

func TestMain(m *testing.M) {
	goleak.VerifyTestMain(m)
}
```

## What an older `go` line does

| Line and toolchain | `synctest.Test`, `Wait` | `synctest.Sleep` | `httptest.NewTestServer` |
|---|---|---|---|
| `go 1.27` on Go 1.27 | yes | yes | yes |
| `go 1.26` on Go 1.27 | yes | `requires go1.27 or later (module is go1.26)`, a build error | the same build error |
| `go 1.26` on Go 1.26 | yes | `undefined` | `undefined: httptest.NewTestServer` |
| below `go 1.25` | `Run`, behind `GOEXPERIMENT=synctest`, in 1.24 only | no | no |

On a 1.26 line, the bubble works over a **fake transport**: no network, so nothing blocks outside the bubble. A `RoundTripper` is a single method, and the test double is a struct with a script:

`internal/inventory/transport_test.go`

```go
package inventory_test

import (
	"io"
	"net/http"
	"strings"
	"sync/atomic"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/inventory"
)

type scriptedTransport struct {
	statuses []int
	calls    atomic.Int32
}

func (s *scriptedTransport) RoundTrip(_ *http.Request) (*http.Response, error) {
	status := s.statuses[min(int(s.calls.Add(1))-1, len(s.statuses)-1)]
	return &http.Response{
		StatusCode: status,
		Body:       io.NopCloser(strings.NewReader(`{"available":5}`)),
		Header:     http.Header{},
	}, nil
}

func TestClient_Available_RetriesOverAFakeTransport(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		transport := &scriptedTransport{statuses: []int{500, 500, 200}}
		client := inventory.NewClient(&http.Client{Transport: transport}, "http://inventory.test", 3, time.Second)
		start := time.Now()

		got, err := client.Available(t.Context(), "ABC-1234")

		require.NoError(t, err)
		assert.Equal(t, 5, got)
		assert.Equal(t, 3*time.Second, time.Since(start))
	})
}
```

A **loopback** server inside a bubble is the trap. `httptest.NewServer` listens on a real socket, a goroutine blocked on a socket is not durably blocked, so the bubble never becomes idle and the fake clock never moves: the test hangs until `-timeout` (run on 1.26 and on 1.27: `panic: test timed out after 20s`). A 1.26 project tests the retry timing over the fake transport, and keeps `httptest.NewServer` for tests that do not sleep (`TestClient_Available_OverLoopbackBeforeGo127` in the file above, with a 1 ms backoff and `t.Cleanup(server.Close)`).

## Ids, randomness and configuration

- **Ids** are a parameter of the constructor: `NewService(store, newID)` with `func() string`. The test passes `fixedID`, a named function returning a literal, shown below.
- **Randomness** is a `*rand.Rand` parameter (`math/rand/v2`), and the test builds `rand.New(rand.NewPCG(1, 2))`: the same seed gives the same sequence on every run.
- **Configuration** is a value the code takes. Where the code under test reads the process environment, `t.Setenv` sets it and restores it after the test. `Setenv` affects the whole process, so it **panics in a test that calls `t.Parallel`** or has a parallel ancestor, and a test that sets the environment is never parallel. An empty value is the way to test "unset" when the code treats both alike.

`internal/config/config.go`

```go
package config

import (
	"fmt"
	"os"
	"strconv"
)

const defaultPort = 8080

type Config struct {
	Port int
}

func Load() (Config, error) {
	raw := os.Getenv("PORT")
	if raw == "" {
		return Config{Port: defaultPort}, nil
	}
	port, err := strconv.Atoi(raw)
	if err != nil {
		return Config{}, fmt.Errorf("read PORT: %w", err)
	}
	return Config{Port: port}, nil
}
```

`internal/config/config_test.go`

```go
package config_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/config"
)

func TestLoad_ReadsThePortFromTheEnvironment(t *testing.T) {
	t.Setenv("PORT", "9090")

	got, err := config.Load()

	require.NoError(t, err)
	assert.Equal(t, config.Config{Port: 9090}, got)
}

func TestLoad_DefaultsThePortWhenTheVariableIsEmpty(t *testing.T) {
	t.Setenv("PORT", "")

	got, err := config.Load()

	require.NoError(t, err)
	assert.Equal(t, config.Config{Port: 8080}, got)
}

func TestLoad_RejectsAPortThatIsNotANumber(t *testing.T) {
	t.Setenv("PORT", "http")

	_, err := config.Load()

	assert.ErrorContains(t, err, "read PORT")
}
```

## The store: a hand fake of the consumer's interface

`orders.Store` is declared by its consumer, the service, with the two methods the service calls. The fake lives in `orderstest`, a package named for its role, because two packages' tests use it. A fault is a field the test sets (`SaveErr`), and the fake's own `if` is infrastructure: the test bodies hold none. The assertions are on **state** (`Saved()`), never on how the fake was called.

`internal/orders/orderstest/fake_store.go`

```go
package orderstest

import (
	"context"
	"maps"
	"slices"
	"sync"

	"example.com/shop/internal/orders"
)

type FakeStore struct {
	SaveErr error

	mu     sync.Mutex
	orders map[string]orders.Order
}

func NewFakeStore() *FakeStore {
	return &FakeStore{orders: map[string]orders.Order{}}
}

func (f *FakeStore) Save(_ context.Context, order orders.Order) error {
	f.mu.Lock()
	defer f.mu.Unlock()
	if f.SaveErr != nil {
		return f.SaveErr
	}
	f.orders[order.ID] = order
	return nil
}

func (f *FakeStore) Get(_ context.Context, id string) (orders.Order, error) {
	f.mu.Lock()
	defer f.mu.Unlock()
	order, ok := f.orders[id]
	if !ok {
		return orders.Order{}, orders.ErrNotFound
	}
	return order, nil
}

func (f *FakeStore) Saved() []orders.Order {
	f.mu.Lock()
	defer f.mu.Unlock()
	return slices.Collect(maps.Values(f.orders))
}
```

`internal/orders/service_test.go`

```go
package orders_test

import (
	"errors"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/orders"
	"example.com/shop/internal/orders/orderstest"
)

var errStoreDown = errors.New("store down")

func fixedID() string {
	return "ord-1"
}

func TestService_Place_SavesTheOrder(t *testing.T) {
	store := orderstest.NewFakeStore()
	service := orders.NewService(store, fixedID)
	cmd := orders.PlaceOrder{Reference: "REF-1", Lines: []orders.LineInput{{SKU: "ABC-1234", Quantity: 2}}}

	placed, err := service.Place(t.Context(), cmd, placedAt)

	require.NoError(t, err)
	assert.Equal(t, "ord-1", placed.ID)
	assert.Equal(t, []orders.Order{placed}, store.Saved())
}

func TestService_Place_SavesNothingWhenTheCartIsEmpty(t *testing.T) {
	store := orderstest.NewFakeStore()
	service := orders.NewService(store, fixedID)

	_, err := service.Place(t.Context(), orders.PlaceOrder{}, placedAt)

	require.ErrorIs(t, err, orders.ErrEmptyCart)
	assert.Empty(t, store.Saved())
}

func TestService_Place_ReportsAStoreFailure(t *testing.T) {
	store := orderstest.NewFakeStore()
	store.SaveErr = errStoreDown
	service := orders.NewService(store, fixedID)
	cmd := orders.PlaceOrder{Lines: []orders.LineInput{{SKU: "ABC-1234", Quantity: 1}}}

	_, err := service.Place(t.Context(), cmd, placedAt)

	assert.ErrorIs(t, err, errStoreDown)
}

func TestService_Get_ReturnsTheStoredOrder(t *testing.T) {
	store := orderstest.NewFakeStore()
	stored := orderstest.AnOrder(t).WithID("ord-7").Build()
	require.NoError(t, store.Save(t.Context(), stored))

	got, err := orders.NewService(store, fixedID).Get(t.Context(), "ord-7")

	require.NoError(t, err)
	assert.Equal(t, stored, got)
}

func TestService_Get_ReportsAMissingOrder(t *testing.T) {
	_, err := orders.NewService(orderstest.NewFakeStore(), fixedID).Get(t.Context(), "ord-404")

	assert.ErrorIs(t, err, orders.ErrNotFound)
}
```

## Test data: a builder

Four or more fields get a builder. It takes the `testing.TB`, so an invalid fixture fails the test that built it and names the value. Methods have value receivers, so `AnOrder(t).WithID("ord-7")` never changes another test's builder. The builder is for an **input** or a stored fixture: an expected value is a literal (`TestNewOrder_PlacesEveryLine` writes `orders.Order{…}` out).

`internal/orders/orderstest/builder.go`

```go
package orderstest

import (
	"testing"
	"time"

	"github.com/stretchr/testify/require"

	"example.com/shop/internal/orders"
)

type OrderBuilder struct {
	t     testing.TB
	order orders.Order
}

func AnOrder(t testing.TB) OrderBuilder {
	t.Helper()
	return OrderBuilder{t: t, order: orders.Order{
		ID:        "ord-1",
		Reference: "REF-1",
		Lines:     []orders.Line{{SKU: ASKU(t, "ABC-1234"), Quantity: 2}},
		Status:    orders.StatusPlaced,
		PlacedAt:  time.Date(2026, 12, 17, 9, 0, 0, 0, time.UTC),
	}}
}

func ASKU(t testing.TB, text string) orders.SKU {
	t.Helper()
	sku, err := orders.ParseSKU(text)
	require.NoError(t, err, "the test's own sku %q must be valid", text)
	return sku
}

func (b OrderBuilder) WithID(id string) OrderBuilder {
	b.order.ID = id
	return b
}

func (b OrderBuilder) WithLines(lines ...orders.Line) OrderBuilder {
	b.order.Lines = lines
	return b
}

func (b OrderBuilder) PlacedAt(placedAt time.Time) OrderBuilder {
	b.order.PlacedAt = placedAt
	return b
}

func (b OrderBuilder) Build() orders.Order {
	return b.order
}
```

## Handlers through the real router

The test builds the router with `httpapi.NewRouter(stub)`, so the route, the path parameter and the error mapper are real, and only the service is a stub. The request carries `t.Context()`. The failure table holds the body and the stub's error as **inputs** and the status and problem code as the expected values; the success tests are separate. The stub records what it was called with, so the test can assert that the body became the command.

`internal/httpapi/router_test.go`

```go
package httpapi_test

import (
	"context"
	"encoding/json"
	"errors"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/shop/internal/httpapi"
	"example.com/shop/internal/orders"
	"example.com/shop/internal/orders/orderstest"
)

type stubOrders struct {
	order orders.Order
	err   error

	placed      orders.PlaceOrder
	requestedID string
}

func (s *stubOrders) Place(_ context.Context, cmd orders.PlaceOrder, _ time.Time) (orders.Order, error) {
	s.placed = cmd
	return s.order, s.err
}

func (s *stubOrders) Get(_ context.Context, id string) (orders.Order, error) {
	s.requestedID = id
	return s.order, s.err
}

const validBody = `{"reference":"REF-1","lines":[{"sku":"ABC-1234","quantity":2}]}`

func TestRouter_PostOrders_CreatesTheOrder(t *testing.T) {
	stub := &stubOrders{order: orderstest.AnOrder(t).WithID("ord-5").Build()}
	request := httptest.NewRequestWithContext(t.Context(), http.MethodPost, "/orders", strings.NewReader(validBody))
	recorder := httptest.NewRecorder()

	httpapi.NewRouter(stub).ServeHTTP(recorder, request)

	assert.Equal(t, http.StatusCreated, recorder.Code)
	assert.Equal(t, "/orders/ord-5", recorder.Header().Get("Location"))
	var created httpapi.OrderResponse
	require.NoError(t, json.Unmarshal(recorder.Body.Bytes(), &created), recorder.Body.String())
	assert.Equal(t, "ord-5", created.ID)
	assert.Equal(t, orders.PlaceOrder{
		Reference: "REF-1",
		Lines:     []orders.LineInput{{SKU: "ABC-1234", Quantity: 2}},
	}, stub.placed)
}

func TestRouter_PostOrders_AnswersWithAProblem(t *testing.T) {
	cases := []struct {
		name       string
		body       string
		serviceErr error
		wantStatus int
		wantCode   string
	}{
		{"a body that is not JSON", `{"reference":`, nil, http.StatusBadRequest, "invalid-body"},
		{"a field the contract does not have", `{"reference":"R","colour":"red"}`, nil, http.StatusBadRequest, "invalid-body"},
		{"an empty cart", validBody, orders.ErrEmptyCart, http.StatusUnprocessableEntity, "empty-cart"},
		{"a malformed sku", validBody, orders.ErrInvalidSKU, http.StatusUnprocessableEntity, "invalid-line"},
		{"a quantity above the maximum", validBody, orders.ErrQuantityTooLarge, http.StatusUnprocessableEntity, "invalid-line"},
		{"a failure nobody mapped", validBody, errors.New("connection to db-7 refused"), http.StatusInternalServerError, "internal-error"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			stub := &stubOrders{err: tc.serviceErr}
			request := httptest.NewRequestWithContext(t.Context(), http.MethodPost, "/orders", strings.NewReader(tc.body))
			recorder := httptest.NewRecorder()

			httpapi.NewRouter(stub).ServeHTTP(recorder, request)

			assert.Equal(t, tc.wantStatus, recorder.Code)
			assert.Equal(t, "application/problem+json", recorder.Header().Get("Content-Type"))
			var problem httpapi.Problem
			require.NoError(t, json.Unmarshal(recorder.Body.Bytes(), &problem), recorder.Body.String())
			assert.Equal(t, tc.wantCode, problem.Code)
		})
	}
}

func TestRouter_PostOrders_HidesTheCauseOfAnUnmappedFailure(t *testing.T) {
	stub := &stubOrders{err: errors.New("connection to db-7 refused")}
	request := httptest.NewRequestWithContext(t.Context(), http.MethodPost, "/orders", strings.NewReader(validBody))
	recorder := httptest.NewRecorder()

	httpapi.NewRouter(stub).ServeHTTP(recorder, request)

	assert.NotContains(t, recorder.Body.String(), "db-7")
}

func TestRouter_GetOrder_ReturnsTheOrder(t *testing.T) {
	stub := &stubOrders{order: orderstest.AnOrder(t).WithID("ord-9").Build()}
	request := httptest.NewRequestWithContext(t.Context(), http.MethodGet, "/orders/ord-9", nil)
	recorder := httptest.NewRecorder()

	httpapi.NewRouter(stub).ServeHTTP(recorder, request)

	assert.Equal(t, http.StatusOK, recorder.Code)
	assert.Equal(t, "ord-9", stub.requestedID)
	assert.JSONEq(t, `{"id":"ord-9","reference":"REF-1","status":"placed","placedAt":"2026-12-17T09:00:00Z"}`, recorder.Body.String())
}

func TestRouter_GetOrder_AnswersWithAProblem(t *testing.T) {
	cases := []struct {
		name       string
		serviceErr error
		wantStatus int
		wantCode   string
	}{
		{"an order that does not exist", orders.ErrNotFound, http.StatusNotFound, "order-not-found"},
		{"a failure nobody mapped", errors.New("disk full"), http.StatusInternalServerError, "internal-error"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			stub := &stubOrders{err: tc.serviceErr}
			request := httptest.NewRequestWithContext(t.Context(), http.MethodGet, "/orders/ord-1", nil)
			recorder := httptest.NewRecorder()

			httpapi.NewRouter(stub).ServeHTTP(recorder, request)

			assert.Equal(t, tc.wantStatus, recorder.Code)
			var problem httpapi.Problem
			require.NoError(t, json.Unmarshal(recorder.Body.Bytes(), &problem), recorder.Body.String())
			assert.Equal(t, tc.wantCode, problem.Code)
		})
	}
}
```

The code under test, so the test compiles:

`internal/httpapi/router.go`

```go
package httpapi

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"time"

	"github.com/go-chi/chi/v5"

	"example.com/shop/internal/orders"
)

const maxBodyBytes = 1 << 20

var errBadBody = errors.New("request body is not valid")

type OrderService interface {
	Place(ctx context.Context, cmd orders.PlaceOrder, now time.Time) (orders.Order, error)
	Get(ctx context.Context, id string) (orders.Order, error)
}

type placeRequest struct {
	Reference string `json:"reference"`
	Lines     []struct {
		SKU      string `json:"sku"`
		Quantity int    `json:"quantity"`
	} `json:"lines"`
}

type OrderResponse struct {
	ID        string    `json:"id"`
	Reference string    `json:"reference"`
	Status    string    `json:"status"`
	PlacedAt  time.Time `json:"placedAt"`
}

func NewRouter(service OrderService) http.Handler {
	router := chi.NewRouter()
	handlers := handlers{orders: service}
	router.Post("/orders", handlers.place)
	router.Get("/orders/{id}", handlers.get)
	return router
}

type handlers struct {
	orders OrderService
}

func (h handlers) place(w http.ResponseWriter, r *http.Request) {
	var body placeRequest
	decoder := json.NewDecoder(http.MaxBytesReader(w, r.Body, maxBodyBytes))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&body); err != nil {
		writeProblem(w, fmt.Errorf("%w: %w", errBadBody, err))
		return
	}
	cmd := orders.PlaceOrder{Reference: body.Reference}
	for _, line := range body.Lines {
		cmd.Lines = append(cmd.Lines, orders.LineInput{SKU: line.SKU, Quantity: line.Quantity})
	}
	order, err := h.orders.Place(r.Context(), cmd, time.Now())
	if err != nil {
		writeProblem(w, err)
		return
	}
	w.Header().Set("Location", "/orders/"+order.ID)
	writeJSON(w, http.StatusCreated, toResponse(order))
}

func (h handlers) get(w http.ResponseWriter, r *http.Request) {
	order, err := h.orders.Get(r.Context(), chi.URLParam(r, "id"))
	if err != nil {
		writeProblem(w, err)
		return
	}
	writeJSON(w, http.StatusOK, toResponse(order))
}

func toResponse(order orders.Order) OrderResponse {
	return OrderResponse{ID: order.ID, Reference: order.Reference, Status: string(order.Status), PlacedAt: order.PlacedAt}
}

func writeJSON(w http.ResponseWriter, status int, body any) {
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(body)
}
```

`internal/httpapi/problem.go`

```go
package httpapi

import (
	"encoding/json"
	"errors"
	"net/http"

	"example.com/shop/internal/orders"
)

type Problem struct {
	Code   string `json:"code"`
	Status int    `json:"status"`
}

func problemFor(err error) Problem {
	switch {
	case errors.Is(err, errBadBody):
		return Problem{Code: "invalid-body", Status: http.StatusBadRequest}
	case errors.Is(err, orders.ErrNotFound):
		return Problem{Code: "order-not-found", Status: http.StatusNotFound}
	case errors.Is(err, orders.ErrEmptyCart):
		return Problem{Code: "empty-cart", Status: http.StatusUnprocessableEntity}
	case errors.Is(err, orders.ErrInvalidSKU),
		errors.Is(err, orders.ErrQuantityTooSmall),
		errors.Is(err, orders.ErrQuantityTooLarge):
		return Problem{Code: "invalid-line", Status: http.StatusUnprocessableEntity}
	}
	return Problem{Code: "internal-error", Status: http.StatusInternalServerError}
}

func writeProblem(w http.ResponseWriter, err error) {
	problem := problemFor(err)
	w.Header().Set("Content-Type", "application/problem+json")
	w.WriteHeader(problem.Status)
	_ = json.NewEncoder(w).Encode(problem)
}
```

## Golden file, property and fuzz

A golden file is the expected output of something large (a receipt, a rendered report). The assertion is an object: `goldentest.Equal` reads `testdata/<name>`, and with `-update` writes it first, so the test body stays linear. The flag goes after the package: `go test ./internal/orders/ -run TestOrder_Receipt -update`. The diff of the golden file is what the review reads.

`internal/goldentest/golden.go`

```go
package goldentest

import (
	"flag"
	"os"
	"path/filepath"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"
)

var update = flag.Bool("update", false, "rewrite the golden files under testdata") //nolint:gochecknoglobals // a test binary registers its flag when the package loads

func Equal(t testing.TB, name string, got string) {
	t.Helper()
	path := filepath.Join("testdata", name)
	if *update {
		require.NoError(t, os.MkdirAll(filepath.Dir(path), 0o750))
		require.NoError(t, os.WriteFile(path, []byte(got), 0o600))
	}
	want, err := os.ReadFile(path) //nolint:gosec // G304: the path is a golden file under the test's own testdata
	require.NoError(t, err, "read golden file %s (run the test with -update to create it)", path)
	assert.Equal(t, string(want), got)
}
```

The golden test is `TestOrder_Receipt_MatchesTheGoldenFile` in `internal/orders/order_test.go`, above. The file it reads:

`internal/orders/testdata/receipt.golden`

```text
Order ord-1 placed 2026-12-17T09:00:00Z
ABC-1234 x 2
XYZ-0001 x 10
```

`rapid` states a property over generated input, and shrinks a failure to the smallest one. A failing run writes `testdata/rapid/<Test>/<Test>-<timestamp>-<pid>.fail` and replays it first next time: commit that file with the fix. `go test -fuzz` runs a target for as long as `-fuzztime` says, one target and one package per run. The corpus the fuzzer finds lives in the build cache; only a **failing** input is written to `testdata/fuzz/<Target>/`, and that file is committed. The seeds are `f.Add` calls, and `go test` (no `-fuzz`) runs the seeds and the committed files as ordinary tests. The fuzz body has no `if`: its property, *the canonical form is a fixed point of parsing*, holds for a valid and an invalid input alike.

`internal/orders/sku_test.go`

```go
package orders_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"
	"pgregory.net/rapid"

	"example.com/shop/internal/orders"
)

func TestParseSKU_AcceptsAWellFormedSKU(t *testing.T) {
	cases := []struct {
		name string
		raw  string
		want string
	}{
		{"already canonical", "ABC-1234", "ABC-1234"},
		{"lower case with spaces around it", "  abc-1234 ", "ABC-1234"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := orders.ParseSKU(tc.raw)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.String())
		})
	}
}

func TestParseSKU_RejectsWhatIsNotASKU(t *testing.T) {
	cases := []struct {
		name string
		raw  string
	}{
		{"too short", "ABC-123"},
		{"no dash", "ABCD1234"},
		{"a digit among the letters", "AB1-1234"},
		{"a letter among the digits", "ABC-12A4"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := orders.ParseSKU(tc.raw)

			require.ErrorIs(t, err, orders.ErrInvalidSKU)
		})
	}
}

func TestParseSKU_RoundTripsAnyCanonicalText(t *testing.T) {
	rapid.Check(t, func(rt *rapid.T) {
		text := rapid.StringMatching(`[A-Z]{3}-[0-9]{4}`).Draw(rt, "text")

		sku, err := orders.ParseSKU(text)

		require.NoError(rt, err)
		assert.Equal(rt, text, sku.String())
	})
}

func FuzzParseSKU(f *testing.F) {
	f.Add("ABC-1234")
	f.Add("  abc-1234 ")
	f.Add("")
	f.Fuzz(func(t *testing.T, raw string) {
		sku, _ := orders.ParseSKU(raw)

		again, _ := orders.ParseSKU(sku.String())

		assert.Equal(t, sku, again)
	})
}
```

`internal/orders/testdata/fuzz/FuzzParseSKU/long_s_uppercases_to_s`, a regression input written by hand in the corpus format: `ſ` (U+017F) uppercases to `S`, so the parsed text differs from the input and the fixed-point property is what holds.

```text
go test fuzz v1
string("ſſſ-1234")
```

The fuzz run: `go test -run xxx -fuzz FuzzParseSKU -fuzztime 10s ./internal/orders/` made 163,936 executions in 11 s and found nothing (run on 2026-12-17 on the extracted module). The property round-trip test and the table tests of `ParseSKU` are in the same file.

## Equality traps

`assert.Equal` compares with `ObjectsAreEqual`, which is `reflect.DeepEqual` for a struct: **representation, not meaning**. Two `time.Time` for one instant in two zones, and two `decimal.Decimal` for one number at two scales, are different values to it. The tests prove it with `assert.ObjectsAreEqual` returning `false`, then state the equality the code means:

`internal/orders/traps_test.go`

```go
package orders_test

import (
	"testing"
	"time"

	"github.com/shopspring/decimal"
	"github.com/stretchr/testify/assert"
)

func TestEquality_TimeInstantsInDifferentZonesAreTheSameInstantButNotEqualValues(t *testing.T) {
	inUTC := time.Date(2026, 12, 17, 9, 0, 0, 0, time.UTC)
	inCairo := inUTC.In(time.FixedZone("EET", 2*60*60))

	assert.False(t, assert.ObjectsAreEqual(inUTC, inCairo))
	assert.True(t, inUTC.Equal(inCairo))
	assert.Equal(t, inUTC, inCairo.UTC())
	assert.WithinDuration(t, inUTC, inCairo, 0)
}

func TestEquality_DecimalsOfTheSameNumberAreNotEqualValues(t *testing.T) {
	oneAndAHalf := decimal.New(15, -1)
	oneAndAHalfWithZero := decimal.New(150, -2)

	assert.False(t, assert.ObjectsAreEqual(oneAndAHalf, oneAndAHalfWithZero))
	assert.True(t, oneAndAHalf.Equal(oneAndAHalfWithZero))
	assert.Equal(t, oneAndAHalf.String(), oneAndAHalfWithZero.Round(1).String())
}
```

- `time.Time`: normalise the **actual** into the zone the test pins (`got.UTC()`), or compare with `.Equal`, or `assert.WithinDuration(t, want, got, delta)` where a delta is the contract. `pgx` returns `timestamptz` in the local zone (`persistence`), so a store test calls `.UTC()` first. `==` on `time.Time` is the same trap.
- `decimal.Decimal`: `want.Equal(got)`, or `String()` of both after `Round`. `money` writes the money case.
