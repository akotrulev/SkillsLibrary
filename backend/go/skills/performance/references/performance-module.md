# Performance module — the files behind `performance`

The same module as `concurrency-module.md` (`example.com/jobs`, Go 1.27.5): the benchmark pair, the function it measures and the internal listener for the profiles. The gate is `go test -bench . -benchmem -run '^$' ./...`. `cmd/jobs/main.go` in `concurrency-module.md` starts the flight recorder and the internal server.

Contents:

- internal/outbox/render.go
- internal/outbox/render_test.go
- internal/pprofserver/pprofserver.go
- internal/pprofserver/pprofserver_test.go

## internal/outbox/render.go

```go
package outbox

import "strconv"

func Render(events []Event) []byte {
	size := 0
	for _, event := range events {
		size += len(event.Topic) + len(event.Payload) + 24
	}
	out := make([]byte, 0, size)
	for _, event := range events {
		out = strconv.AppendInt(out, event.ID, 10)
		out = append(out, '\t')
		out = append(out, event.Topic...)
		out = append(out, '\t')
		out = append(out, event.Payload...)
		out = append(out, '\n')
	}
	return out
}
```

## internal/outbox/render_test.go

```go
package outbox_test

import (
	"fmt"
	"testing"

	"github.com/stretchr/testify/assert"

	"example.com/jobs/internal/outbox"
)

func TestRender_WritesOneTabSeparatedLinePerEvent(t *testing.T) {
	events := []outbox.Event{
		{ID: 1, Topic: "orders.placed", Payload: []byte(`{"a":1}`)},
		{ID: 22, Topic: "orders.paid", Payload: []byte(`{"b":2}`)},
	}

	got := outbox.Render(events)

	assert.Equal(t, "1\torders.placed\t{\"a\":1}\n22\torders.paid\t{\"b\":2}\n", string(got))
}

func TestRender_ReturnsNothingForNoEvents(t *testing.T) {
	assert.Empty(t, outbox.Render(nil))
}

func TestRender_MatchesTheNaiveFormatItReplaced(t *testing.T) {
	events := sampleEvents(50)

	assert.Equal(t, renderNaive(events), outbox.Render(events))
}

func sampleEvents(count int) []outbox.Event {
	events := make([]outbox.Event, count)
	for i := range events {
		events[i] = outbox.Event{ID: int64(i + 1), Topic: "orders.placed", Payload: fmt.Appendf(nil, `{"orderId":%d,"status":"placed","lines":3}`, i)}
	}
	return events
}

func renderNaive(events []outbox.Event) []byte {
	out := ""
	for _, event := range events {
		out += fmt.Sprintf("%d\t%s\t%s\n", event.ID, event.Topic, event.Payload)
	}
	return []byte(out)
}

func BenchmarkRender(b *testing.B) {
	events := sampleEvents(200)

	for b.Loop() {
		outbox.Render(events)
	}
}

func BenchmarkRenderNaive(b *testing.B) {
	events := sampleEvents(200)

	for b.Loop() {
		renderNaive(events)
	}
}
```

## internal/pprofserver/pprofserver.go

```go
package pprofserver

import (
	"net/http"
	"net/http/pprof"
	"runtime/trace"
	"time"
)

// Handler serves the pprof endpoints from a mux of its own. Importing net/http/pprof registers them on
// http.DefaultServeMux as well, so the public server must never serve DefaultServeMux.
func Handler(flight *trace.FlightRecorder) http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /debug/pprof/", pprof.Index)
	mux.HandleFunc("GET /debug/pprof/cmdline", pprof.Cmdline)
	mux.HandleFunc("GET /debug/pprof/profile", pprof.Profile)
	mux.HandleFunc("GET /debug/pprof/symbol", pprof.Symbol)
	mux.HandleFunc("GET /debug/pprof/trace", pprof.Trace)
	mux.HandleFunc("GET /debug/flight", flightSnapshot(flight))
	return mux
}

// flightSnapshot writes the last seconds the flight recorder holds as an execution trace for go tool trace.
func flightSnapshot(flight *trace.FlightRecorder) http.HandlerFunc {
	return func(w http.ResponseWriter, _ *http.Request) {
		if !flight.Enabled() {
			http.Error(w, "the flight recorder is not running", http.StatusServiceUnavailable)
			return
		}
		w.Header().Set("Content-Type", "application/octet-stream")
		if _, err := flight.WriteTo(w); err != nil {
			http.Error(w, "write the flight trace: "+err.Error(), http.StatusInternalServerError)
		}
	}
}

// NewServer is for a listener bound to loopback or a cluster-internal port that no Service or Ingress exposes.
// net/http/pprof extends the write deadline by the ?seconds= it was asked for, so the usual WriteTimeout stays.
func NewServer(flight *trace.FlightRecorder) *http.Server {
	return &http.Server{
		Handler:           Handler(flight),
		ReadHeaderTimeout: 5 * time.Second,
		WriteTimeout:      30 * time.Second,
		IdleTimeout:       time.Minute,
	}
}
```

## internal/pprofserver/pprofserver_test.go

```go
package pprofserver_test

import (
	"io"
	"net/http"
	"net/http/httptest"
	"runtime/trace"
	"testing"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/pprofserver"
)

func publicRouter() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /health/live", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusNoContent) })
	return mux
}

func get(t *testing.T, handler http.Handler, path string) *httptest.ResponseRecorder {
	t.Helper()
	recorder := httptest.NewRecorder()
	handler.ServeHTTP(recorder, httptest.NewRequestWithContext(t.Context(), http.MethodGet, path, nil))
	return recorder
}

func TestHandler_ServesTheNamedProfiles(t *testing.T) {
	cases := []struct {
		path string
		body string
	}{
		{"/debug/pprof/goroutine?debug=1", "goroutine profile"},
		{"/debug/pprof/goroutineleak?debug=1", "goroutineleak profile"},
		{"/debug/pprof/heap?debug=1", "heap profile"},
		{"/debug/pprof/mutex?debug=1", "mutex"},
	}
	for _, c := range cases {
		t.Run(c.path, func(t *testing.T) {
			response := get(t, pprofserver.Handler(nil), c.path)

			assert.Equal(t, http.StatusOK, response.Code)
			assert.Contains(t, response.Body.String(), c.body)
		})
	}
}

func TestPublicRouter_DoesNotServePprofEvenThoughThePackageIsLinked(t *testing.T) {
	response := get(t, publicRouter(), "/debug/pprof/goroutine?debug=1")

	assert.Equal(t, http.StatusNotFound, response.Code)
}

func TestHandler_RefusesAMethodOtherThanGet(t *testing.T) {
	recorder := httptest.NewRecorder()

	pprofserver.Handler(nil).ServeHTTP(recorder, httptest.NewRequestWithContext(t.Context(), http.MethodPost, "/debug/pprof/goroutine", nil))

	assert.Equal(t, http.StatusMethodNotAllowed, recorder.Code)
}

func TestNewServer_AProfileLongerThanTheWriteTimeoutStillCompletes(t *testing.T) {
	server := httptest.NewUnstartedServer(pprofserver.Handler(nil))
	server.Config.WriteTimeout = 500 * time.Millisecond
	server.Start()
	t.Cleanup(server.Close)
	request, err := http.NewRequestWithContext(t.Context(), http.MethodGet, server.URL+"/debug/pprof/profile?seconds=1", nil)
	require.NoError(t, err)

	response, err := server.Client().Do(request)
	require.NoError(t, err)
	body, readErr := io.ReadAll(response.Body)
	closeErr := response.Body.Close()

	require.NoError(t, readErr)
	require.NoError(t, closeErr)
	assert.Equal(t, http.StatusOK, response.StatusCode)
	assert.NotEmpty(t, body)
}

func startedFlightRecorder(t *testing.T) *trace.FlightRecorder {
	t.Helper()
	recorder := trace.NewFlightRecorder(trace.FlightRecorderConfig{MinAge: time.Second, MaxBytes: 1 << 20})
	require.NoError(t, recorder.Start())
	t.Cleanup(recorder.Stop)
	return recorder
}

func TestHandler_FlightSnapshotWritesTheRecentTrace(t *testing.T) {
	response := get(t, pprofserver.Handler(startedFlightRecorder(t)), "/debug/flight")

	assert.Equal(t, http.StatusOK, response.Code)
	assert.NotZero(t, response.Body.Len())
}

func TestHandler_FlightSnapshotSaysSoWhenTheRecorderIsNotRunning(t *testing.T) {
	stopped := trace.NewFlightRecorder(trace.FlightRecorderConfig{})

	response := get(t, pprofserver.Handler(stopped), "/debug/flight")

	assert.Equal(t, http.StatusServiceUnavailable, response.Code)
}
```
