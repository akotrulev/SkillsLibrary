# Telemetry module — the files behind `opentelemetry` and `structured-logging`

Module `example.com/shop` (Go 1.27.5, `golang:1.27`). Every file ran on 2026-12-17. The gate is `go vet ./... && go test -race -shuffle=on -count=1 ./...`; the module also passed `golangci-lint` v2.16.0 with the be-go `.golangci.yml` (`0 issues` on these files), and each package with tests is measured on its own, with no `-coverpkg`: `httpapi` 100.0%, `outbound` 100.0%, `telemetry` 91.4% and `orders` 87.5% of statements (the misses are the SDK constructors' error returns). The three `otelpgx` behaviours the skill states (a child span only inside a recording span, the pool and operation metrics, a `SELECT` span under its parent) ran against `postgres:18` in a scratch test not shipped here: `persistence` owns the integration lane.

Direct requirements (`go mod tidy` adds the rest). The contrib modules come from one contrib release, v1.48.0 (2026-12-05):

```
github.com/exaring/otelpgx v0.14.0
github.com/go-chi/chi/v5 v5.5.0
github.com/jackc/pgx/v5 v5.13.0
github.com/stretchr/testify v1.12.1
go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp v0.73.0
go.opentelemetry.io/contrib/instrumentation/runtime v0.73.0
go.opentelemetry.io/otel v1.48.0
go.opentelemetry.io/otel/exporters/otlp/otlpmetric/otlpmetricgrpc v1.48.0
go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracegrpc v1.48.0
go.opentelemetry.io/otel/sdk v1.48.0
go.opentelemetry.io/otel/sdk/metric v1.48.0
go.opentelemetry.io/otel/trace v1.48.0
```

Contents:

- internal/telemetry/telemetry.go
- internal/telemetry/logging.go
- internal/telemetry/route.go
- internal/orders/orders.go
- internal/httpapi/router.go
- internal/outbound/client.go
- internal/store/pool.go
- cmd/shop/main.go
- internal/telemetry/telemetry_test.go
- internal/telemetry/logging_test.go
- internal/telemetry/route_test.go
- internal/orders/orders_test.go
- internal/httpapi/router_test.go
- internal/outbound/client_test.go

## internal/telemetry/telemetry.go

```go
package telemetry

import (
	"context"
	"errors"
	"fmt"
	"log/slog"

	"go.opentelemetry.io/contrib/instrumentation/runtime"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/exporters/otlp/otlpmetric/otlpmetricgrpc"
	"go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracegrpc"
	"go.opentelemetry.io/otel/propagation"
	sdkmetric "go.opentelemetry.io/otel/sdk/metric"
	"go.opentelemetry.io/otel/sdk/resource"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
)

// Config holds the one decision main takes from the environment: whether to
// export. Everything else (endpoint, protocol, headers, sampler, resource
// attributes) is read by the SDK from its own OTEL_* variables.
type Config struct {
	Export bool
	Logger *slog.Logger
}

type Providers struct {
	Traces  *sdktrace.TracerProvider
	Metrics *sdkmetric.MeterProvider
}

// Setup registers the providers, the W3C propagator and an error handler that
// logs through cfg.Logger as the OpenTelemetry globals, the one place that
// state is set. Without Export, spans are still
// created, so log lines carry trace ids, and nothing leaves the process.
func Setup(ctx context.Context, cfg Config) (*Providers, error) {
	errorContext := context.WithoutCancel(ctx)
	otel.SetErrorHandler(otel.ErrorHandlerFunc(func(err error) {
		cfg.Logger.ErrorContext(errorContext, "telemetry error", slog.Any("error", err))
	}))

	traceOptions := []sdktrace.TracerProviderOption{sdktrace.WithResource(resource.Default())}
	metricOptions := []sdkmetric.Option{sdkmetric.WithResource(resource.Default())}

	if cfg.Export {
		traceExporter, err := otlptracegrpc.New(ctx)
		if err != nil {
			return nil, fmt.Errorf("telemetry: trace exporter: %w", err)
		}
		metricExporter, err := otlpmetricgrpc.New(ctx)
		if err != nil {
			return nil, errors.Join(fmt.Errorf("telemetry: metric exporter: %w", err), traceExporter.Shutdown(ctx))
		}
		traceOptions = append(traceOptions, sdktrace.WithBatcher(traceExporter))
		metricOptions = append(metricOptions, sdkmetric.WithReader(sdkmetric.NewPeriodicReader(metricExporter)))
	}

	providers := &Providers{
		Traces:  sdktrace.NewTracerProvider(traceOptions...),
		Metrics: sdkmetric.NewMeterProvider(metricOptions...),
	}
	if err := runtime.Start(runtime.WithMeterProvider(providers.Metrics)); err != nil {
		return nil, errors.Join(fmt.Errorf("telemetry: runtime metrics: %w", err), providers.Shutdown(ctx))
	}

	otel.SetTracerProvider(providers.Traces)
	otel.SetMeterProvider(providers.Metrics)
	otel.SetTextMapPropagator(propagation.NewCompositeTextMapPropagator(propagation.TraceContext{}, propagation.Baggage{}))
	return providers, nil
}

// Shutdown needs a context that is not the cancelled signal context.
func (p *Providers) Shutdown(ctx context.Context) error {
	return errors.Join(p.Traces.Shutdown(ctx), p.Metrics.Shutdown(ctx))
}
```

## internal/telemetry/logging.go

```go
package telemetry

import (
	"context"
	"io"
	"log/slog"

	"go.opentelemetry.io/otel/trace"
)

func NewLogger(w io.Writer, level slog.Leveler) *slog.Logger {
	return slog.New(TraceHandler{Handler: slog.NewJSONHandler(w, &slog.HandlerOptions{Level: level})})
}

// TraceHandler decorates a handler with the trace and span ids of the record's
// context. It exists because the otelslog bridge exports through the Logs SDK
// and writes nothing to stdout.
type TraceHandler struct {
	slog.Handler
}

func (h TraceHandler) Handle(ctx context.Context, record slog.Record) error {
	if spanContext := trace.SpanContextFromContext(ctx); spanContext.IsValid() {
		record.AddAttrs(
			slog.String("trace_id", spanContext.TraceID().String()),
			slog.String("span_id", spanContext.SpanID().String()),
		)
	}
	return h.Handler.Handle(ctx, record)
}

func (h TraceHandler) WithAttrs(attrs []slog.Attr) slog.Handler {
	return TraceHandler{Handler: h.Handler.WithAttrs(attrs)}
}

func (h TraceHandler) WithGroup(name string) slog.Handler {
	return TraceHandler{Handler: h.Handler.WithGroup(name)}
}

type Secret string

func (Secret) LogValue() slog.Value {
	return slog.StringValue("[REDACTED]")
}
```

## internal/telemetry/route.go

```go
package telemetry

import (
	"net/http"

	"github.com/go-chi/chi/v5"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
)

// RouteMiddlewares go first in the chi router's Use. otelhttp reads the route
// from http.Request.Pattern, which chi sets on the request it routes; a later
// middleware that copies the request hides it, so chiPattern copies the
// pattern back from the route context after the router has matched.
func RouteMiddlewares() []func(http.Handler) http.Handler {
	return []func(http.Handler) http.Handler{otelhttp.RouteMiddleware, chiPattern}
}

func chiPattern(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		routeContext := chi.RouteContext(r.Context())
		defer func() { r.Pattern = routeContext.RoutePattern() }()
		next.ServeHTTP(w, r)
	})
}
```

## internal/orders/orders.go

```go
package orders

import (
	"context"
	"fmt"
	"log/slog"

	"go.opentelemetry.io/otel/attribute"
	"go.opentelemetry.io/otel/codes"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/trace"
)

const scope = "shop.orders"

type Order struct {
	ID         string
	TotalMinor int64
	Currency   string
}

type Store interface {
	Save(ctx context.Context, order Order) error
}

type Service struct {
	store   Store
	log     *slog.Logger
	tracer  trace.Tracer
	placed  metric.Int64Counter
	revenue metric.Int64Counter
	latency metric.Float64Histogram
}

func NewService(store Store, log *slog.Logger, tp trace.TracerProvider, mp metric.MeterProvider) (*Service, error) {
	meter := mp.Meter(scope)
	placed, err := meter.Int64Counter("orders.placed", metric.WithUnit("{order}"), metric.WithDescription("Orders placed"))
	if err != nil {
		return nil, fmt.Errorf("orders: counter orders.placed: %w", err)
	}
	revenue, err := meter.Int64Counter("orders.revenue", metric.WithUnit("{minor_unit}"), metric.WithDescription("Order totals in minor units"))
	if err != nil {
		return nil, fmt.Errorf("orders: counter orders.revenue: %w", err)
	}
	latency, err := meter.Float64Histogram("orders.place.duration", metric.WithUnit("s"), metric.WithDescription("Time to place an order"))
	if err != nil {
		return nil, fmt.Errorf("orders: histogram orders.place.duration: %w", err)
	}
	return &Service{store: store, log: log, tracer: tp.Tracer(scope), placed: placed, revenue: revenue, latency: latency}, nil
}

func (s *Service) Place(ctx context.Context, order Order) error {
	ctx, span := s.tracer.Start(ctx, "order.place")
	defer span.End()
	span.SetAttributes(
		attribute.String("order.id", order.ID),
		attribute.Int64("order.total_minor", order.TotalMinor),
		attribute.String("order.currency", order.Currency),
	)

	if err := s.store.Save(ctx, order); err != nil {
		span.RecordError(err)
		span.SetStatus(codes.Error, "order not saved")
		s.log.ErrorContext(ctx, "order not saved", slog.String("order_id", order.ID), slog.Any("error", err))
		return fmt.Errorf("place order %s: %w", order.ID, err)
	}

	byCurrency := metric.WithAttributes(attribute.String("currency", order.Currency))
	s.placed.Add(ctx, 1, byCurrency)
	s.revenue.Add(ctx, order.TotalMinor, byCurrency)
	s.log.InfoContext(ctx, "order placed",
		slog.String("order_id", order.ID),
		slog.Int64("total_minor", order.TotalMinor),
		slog.String("currency", order.Currency),
	)
	return nil
}
```

## internal/httpapi/router.go

```go
package httpapi

import (
	"net/http"

	"github.com/go-chi/chi/v5"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/trace"

	"example.com/shop/internal/telemetry"
)

func NewHandler(routes func(chi.Router), tp trace.TracerProvider, mp metric.MeterProvider) http.Handler {
	router := chi.NewRouter()
	router.Use(telemetry.RouteMiddlewares()...)
	routes(router)
	return otelhttp.NewHandler(router, "server",
		otelhttp.WithTracerProvider(tp),
		otelhttp.WithMeterProvider(mp),
		otelhttp.WithRouteTracking(),
		otelhttp.WithFilter(func(r *http.Request) bool { return r.URL.Path != "/health/live" && r.URL.Path != "/health/ready" }),
	)
}
```

## internal/outbound/client.go

```go
package outbound

import (
	"net/http"
	"time"

	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/trace"
)

func NewClient(tp trace.TracerProvider, mp metric.MeterProvider) *http.Client {
	return &http.Client{
		Timeout: 10 * time.Second,
		Transport: otelhttp.NewTransport(http.DefaultTransport,
			otelhttp.WithTracerProvider(tp),
			otelhttp.WithMeterProvider(mp),
		),
	}
}
```

## internal/store/pool.go

```go
package store

import (
	"context"
	"fmt"

	"github.com/exaring/otelpgx"
	"github.com/jackc/pgx/v5/pgxpool"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/trace"
)

func NewPool(ctx context.Context, dsn string, tp trace.TracerProvider, mp metric.MeterProvider) (*pgxpool.Pool, error) {
	config, err := pgxpool.ParseConfig(dsn)
	if err != nil {
		return nil, fmt.Errorf("store: parse dsn: %w", err)
	}
	config.ConnConfig.Tracer = otelpgx.NewTracer(otelpgx.WithTracerProvider(tp), otelpgx.WithMeterProvider(mp))

	pool, err := pgxpool.NewWithConfig(ctx, config)
	if err != nil {
		return nil, fmt.Errorf("store: open pool: %w", err)
	}
	if err := otelpgx.RecordStats(pool, otelpgx.WithStatsMeterProvider(mp)); err != nil {
		pool.Close()
		return nil, fmt.Errorf("store: pool metrics: %w", err)
	}
	return pool, nil
}
```

## cmd/shop/main.go

```go
package main

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"github.com/go-chi/chi/v5"

	"example.com/shop/internal/httpapi"
	"example.com/shop/internal/telemetry"
)

const (
	flushTimeout    = 5 * time.Second
	shutdownTimeout = 10 * time.Second
)

func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}

func run() error {
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	logger := telemetry.NewLogger(os.Stdout, slog.LevelInfo)
	slog.SetDefault(logger)

	providers, err := telemetry.Setup(ctx, telemetry.Config{
		Export: os.Getenv("OTEL_EXPORTER_OTLP_ENDPOINT") != "",
		Logger: logger,
	})
	if err != nil {
		return err
	}
	defer func() {
		flushCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), flushTimeout)
		defer cancel()
		if err := providers.Shutdown(flushCtx); err != nil {
			logger.ErrorContext(flushCtx, "telemetry flush failed", slog.Any("error", err))
		}
	}()

	routes := func(router chi.Router) {
		router.Get("/health/live", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusNoContent) })
	}
	server := &http.Server{
		Addr:              ":8080",
		Handler:           httpapi.NewHandler(routes, providers.Traces, providers.Metrics),
		ReadHeaderTimeout: 5 * time.Second,
	}
	return serve(ctx, server)
}

func serve(ctx context.Context, server *http.Server) error {
	failed := make(chan error, 1)
	go func() { failed <- server.ListenAndServe() }()

	select {
	case err := <-failed:
		return err
	case <-ctx.Done():
	}
	shutdownCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), shutdownTimeout)
	defer cancel()
	if err := server.Shutdown(shutdownCtx); err != nil {
		return err
	}
	if err := <-failed; !errors.Is(err, http.ErrServerClosed) {
		return err
	}
	return nil
}
```

## internal/telemetry/telemetry_test.go

```go
package telemetry_test

import (
	"bytes"
	"context"
	"errors"
	"log/slog"
	"testing"
	"time"

	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/propagation"

	"example.com/shop/internal/telemetry"
)

func resetPropagator(t *testing.T) {
	t.Helper()
	t.Cleanup(func() { otel.SetTextMapPropagator(propagation.NewCompositeTextMapPropagator()) })
}

func TestSetup_WhenExportIsOff_RegistersTraceContextAndBaggage(t *testing.T) {
	resetPropagator(t)

	providers, err := telemetry.Setup(t.Context(), telemetry.Config{Export: false, Logger: slog.New(slog.DiscardHandler)})

	require.NoError(t, err)
	require.ElementsMatch(t, []string{"traceparent", "tracestate", "baggage"}, otel.GetTextMapPropagator().Fields())
	require.NoError(t, providers.Shutdown(t.Context()))
}

func TestSetup_WhenExportIsOff_SpansStillGetValidIDsSoLogsCorrelate(t *testing.T) {
	resetPropagator(t)
	providers, err := telemetry.Setup(t.Context(), telemetry.Config{Export: false, Logger: slog.New(slog.DiscardHandler)})
	require.NoError(t, err)
	t.Cleanup(func() { require.NoError(t, providers.Shutdown(t.Context())) })

	_, span := providers.Traces.Tracer("test").Start(t.Context(), "op")
	defer span.End()

	require.True(t, span.SpanContext().IsValid())
	require.True(t, span.SpanContext().IsSampled())
}

func TestSetup_WhenExportIsOnAndTheCollectorIsDown_ShutdownReportsTheFailure(t *testing.T) {
	resetPropagator(t)
	t.Setenv("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1")
	providers, err := telemetry.Setup(t.Context(), telemetry.Config{Export: true, Logger: slog.New(slog.DiscardHandler)})
	require.NoError(t, err)
	_, span := providers.Traces.Tracer("test").Start(t.Context(), "op")
	span.End()

	flushCtx, cancel := context.WithTimeout(context.WithoutCancel(t.Context()), 500*time.Millisecond)
	defer cancel()

	require.Error(t, providers.Shutdown(flushCtx))
}

func TestSetup_WhenTheSDKReportsAnError_ItIsLoggedAsJSONWithTheError(t *testing.T) {
	resetPropagator(t)
	var buf bytes.Buffer
	providers, err := telemetry.Setup(t.Context(), telemetry.Config{Export: false, Logger: telemetry.NewLogger(&buf, slog.LevelInfo)})
	require.NoError(t, err)
	t.Cleanup(func() { require.NoError(t, providers.Shutdown(t.Context())) })

	otel.Handle(errors.New("exporter unavailable"))

	line := logLine(t, &buf)
	require.Equal(t, "telemetry error", line["msg"])
	require.Equal(t, "exporter unavailable", line["error"])
}
```

## internal/telemetry/logging_test.go

```go
package telemetry_test

import (
	"bytes"
	"encoding/json"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"regexp"
	"sync"
	"testing"

	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel/trace"

	"example.com/shop/internal/telemetry"
)

var lokiDerivedField = regexp.MustCompile(`"(?:TraceId|trace_id)"\s*:\s*"([0-9a-f]{32})"`)

func spanContext(t *testing.T) trace.SpanContext {
	t.Helper()
	traceID, err := trace.TraceIDFromHex("4bf92f3577b34da6a3ce929d0e0e4736")
	require.NoError(t, err)
	spanID, err := trace.SpanIDFromHex("00f067aa0ba902b7")
	require.NoError(t, err)
	return trace.NewSpanContext(trace.SpanContextConfig{TraceID: traceID, SpanID: spanID, TraceFlags: trace.FlagsSampled})
}

func logLine(t *testing.T, buf *bytes.Buffer) map[string]any {
	t.Helper()
	var line map[string]any
	require.NoError(t, json.Unmarshal(buf.Bytes(), &line), "log output: %s", buf.String())
	return line
}

func TestNewLogger_WhenContextHasSpan_AddsTraceAndSpanIDAtTheTop(t *testing.T) {
	var buf bytes.Buffer
	ctx := trace.ContextWithSpanContext(t.Context(), spanContext(t))

	telemetry.NewLogger(&buf, slog.LevelInfo).InfoContext(ctx, "order placed", slog.String("order_id", "o-1"))

	line := logLine(t, &buf)
	require.Equal(t, "4bf92f3577b34da6a3ce929d0e0e4736", line["trace_id"])
	require.Equal(t, "00f067aa0ba902b7", line["span_id"])
	require.Equal(t, "order placed", line["msg"])
	require.Equal(t, "o-1", line["order_id"])
}

func TestNewLogger_WhenContextHasSpan_LineMatchesTheLokiDerivedFieldRegex(t *testing.T) {
	var buf bytes.Buffer
	ctx := trace.ContextWithSpanContext(t.Context(), spanContext(t))

	telemetry.NewLogger(&buf, slog.LevelInfo).InfoContext(ctx, "order placed")

	require.Equal(t, []string{`"trace_id":"4bf92f3577b34da6a3ce929d0e0e4736"`, "4bf92f3577b34da6a3ce929d0e0e4736"},
		lokiDerivedField.FindStringSubmatch(buf.String()))
}

func TestNewLogger_WhenContextHasNoSpan_AddsNoTraceFields(t *testing.T) {
	var buf bytes.Buffer

	telemetry.NewLogger(&buf, slog.LevelInfo).InfoContext(t.Context(), "starting")

	line := logLine(t, &buf)
	require.NotContains(t, line, "trace_id")
	require.NotContains(t, line, "span_id")
}

func TestNewLogger_WhenLoggerHasAGroup_TraceIDStillMatchesTheDerivedFieldButIsNested(t *testing.T) {
	var buf bytes.Buffer
	ctx := trace.ContextWithSpanContext(t.Context(), spanContext(t))

	telemetry.NewLogger(&buf, slog.LevelInfo).WithGroup("order").InfoContext(ctx, "order placed")

	line := logLine(t, &buf)
	require.NotContains(t, line, "trace_id")
	require.Equal(t, "4bf92f3577b34da6a3ce929d0e0e4736", line["order"].(map[string]any)["trace_id"])
	require.True(t, lokiDerivedField.MatchString(buf.String()))
}

func TestNewLogger_WhenLevelIsBelowTheThreshold_WritesNothing(t *testing.T) {
	var buf bytes.Buffer

	telemetry.NewLogger(&buf, slog.LevelWarn).InfoContext(t.Context(), "chatty")

	require.Empty(t, buf.String())
}

func TestNewLogger_WhenAttributeIsASecret_WritesRedacted(t *testing.T) {
	var buf bytes.Buffer

	telemetry.NewLogger(&buf, slog.LevelInfo).InfoContext(t.Context(), "login", slog.Any("token", telemetry.Secret("s3cr3t-value")))

	line := logLine(t, &buf)
	require.Equal(t, "[REDACTED]", line["token"])
	require.NotContains(t, buf.String(), "s3cr3t-value")
}

func TestNewLogger_WhenSecretIsPassedAsAString_IsNotRedacted(t *testing.T) {
	var buf bytes.Buffer

	telemetry.NewLogger(&buf, slog.LevelInfo).InfoContext(t.Context(), "login", slog.String("token", string(telemetry.Secret("s3cr3t-value"))))

	require.Contains(t, buf.String(), "s3cr3t-value")
}

func TestNewLogger_WhenLoggerHasAttributes_StillAddsTraceAndSpanID(t *testing.T) {
	var buf bytes.Buffer
	ctx := trace.ContextWithSpanContext(t.Context(), spanContext(t))

	telemetry.NewLogger(&buf, slog.LevelInfo).With(slog.String("order_id", "o-1")).InfoContext(ctx, "order placed")

	line := logLine(t, &buf)
	require.Equal(t, "o-1", line["order_id"])
	require.Equal(t, "4bf92f3577b34da6a3ce929d0e0e4736", line["trace_id"])
}

type lockedBuffer struct {
	mu  sync.Mutex
	buf bytes.Buffer
}

func (b *lockedBuffer) Write(p []byte) (int, error) {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buf.Write(p)
}

func (b *lockedBuffer) String() string {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buf.String()
}

func TestNewLogLogger_WhenAHandlerPanics_NetHTTPLogsAnErrorLineAsJSON(t *testing.T) {
	var out lockedBuffer
	server := httptest.NewUnstartedServer(http.HandlerFunc(func(http.ResponseWriter, *http.Request) { panic("boom") }))
	server.Config.ErrorLog = slog.NewLogLogger(telemetry.NewLogger(&out, slog.LevelInfo).Handler(), slog.LevelError)
	server.Start()
	t.Cleanup(server.Close)

	request, err := http.NewRequestWithContext(t.Context(), http.MethodGet, server.URL, http.NoBody)
	require.NoError(t, err)
	_, err = server.Client().Do(request) //nolint:bodyclose // the connection is cut by the panic, so there is no response body
	require.Error(t, err)

	var line map[string]any
	require.NoError(t, json.Unmarshal([]byte(out.String()), &line), "log output: %s", out.String())
	require.Equal(t, "ERROR", line["level"])
	require.Contains(t, line["msg"], "http: panic serving")
	require.Contains(t, line["msg"], "boom")
}
```

## internal/telemetry/route_test.go

```go
package telemetry_test

import (
	"context"
	"net/http"
	"net/http/httptest"
	"testing"

	"github.com/go-chi/chi/v5"
	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
	"go.opentelemetry.io/otel/sdk/trace/tracetest"

	"example.com/shop/internal/telemetry"
)

type tenantKey struct{}

func withTenant(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		next.ServeHTTP(w, r.WithContext(context.WithValue(r.Context(), tenantKey{}, "acme")))
	})
}

func TestRouteMiddlewares_WhenALaterMiddlewareCopiesTheRequest_ServerSpanIsStillNamedForThePattern(t *testing.T) {
	spans := tracetest.NewSpanRecorder()
	router := chi.NewRouter()
	router.Use(telemetry.RouteMiddlewares()...)
	router.Use(withTenant)
	router.Get("/orders/{id}", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusOK) })
	handler := otelhttp.NewHandler(router, "server",
		otelhttp.WithTracerProvider(sdktrace.NewTracerProvider(sdktrace.WithSpanProcessor(spans))),
		otelhttp.WithRouteTracking(),
	)

	handler.ServeHTTP(httptest.NewRecorder(), httptest.NewRequestWithContext(t.Context(), http.MethodGet, "/orders/42", http.NoBody))

	ended := spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, "GET /orders/{id}", ended[0].Name())
}
```

## internal/orders/orders_test.go

```go
package orders_test

import (
	"context"
	"errors"
	"log/slog"
	"testing"

	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel/attribute"
	"go.opentelemetry.io/otel/codes"
	sdkmetric "go.opentelemetry.io/otel/sdk/metric"
	"go.opentelemetry.io/otel/sdk/metric/metricdata"
	"go.opentelemetry.io/otel/sdk/metric/metricdata/metricdatatest"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
	"go.opentelemetry.io/otel/sdk/trace/tracetest"
	"go.opentelemetry.io/otel/trace"

	"example.com/shop/internal/orders"
)

type fakeStore struct{ err error }

func (f fakeStore) Save(context.Context, orders.Order) error { return f.err }

type harness struct {
	service *orders.Service
	spans   *tracetest.SpanRecorder
	reader  *sdkmetric.ManualReader
}

func newHarness(t *testing.T, store orders.Store) harness {
	t.Helper()
	spans := tracetest.NewSpanRecorder()
	reader := sdkmetric.NewManualReader()
	service, err := orders.NewService(store,
		slog.New(slog.DiscardHandler),
		sdktrace.NewTracerProvider(sdktrace.WithSpanProcessor(spans)),
		sdkmetric.NewMeterProvider(sdkmetric.WithReader(reader)),
	)
	require.NoError(t, err)
	return harness{service: service, spans: spans, reader: reader}
}

func (h harness) collect(t *testing.T, name string) metricdata.Metrics {
	t.Helper()
	var collected metricdata.ResourceMetrics
	require.NoError(t, h.reader.Collect(t.Context(), &collected))
	require.Len(t, collected.ScopeMetrics, 1, "one scope per module")
	require.Equal(t, "shop.orders", collected.ScopeMetrics[0].Scope.Name)
	for _, metric := range collected.ScopeMetrics[0].Metrics {
		if metric.Name == name {
			return metric
		}
	}
	require.FailNow(t, "metric not collected", "name %q", name)
	return metricdata.Metrics{}
}

func TestPlace_WhenSaved_RecordsOneSpanWithMoneyAsMinorUnits(t *testing.T) {
	h := newHarness(t, fakeStore{})

	require.NoError(t, h.service.Place(t.Context(), orders.Order{ID: "o-1", TotalMinor: 1999, Currency: "EUR"}))

	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, "order.place", ended[0].Name())
	require.Equal(t, codes.Unset, ended[0].Status().Code)
	require.ElementsMatch(t, []attribute.KeyValue{
		attribute.String("order.id", "o-1"),
		attribute.Int64("order.total_minor", 1999),
		attribute.String("order.currency", "EUR"),
	}, ended[0].Attributes())
}

func TestPlace_WhenSaved_CountsRevenueInMinorUnitsPerCurrencyOnly(t *testing.T) {
	h := newHarness(t, fakeStore{})

	require.NoError(t, h.service.Place(t.Context(), orders.Order{ID: "o-1", TotalMinor: 1999, Currency: "EUR"}))

	metricdatatest.AssertEqual(t, metricdata.Metrics{
		Name:        "orders.revenue",
		Description: "Order totals in minor units",
		Unit:        "{minor_unit}",
		Data: metricdata.Sum[int64]{
			Temporality: metricdata.CumulativeTemporality,
			IsMonotonic: true,
			DataPoints: []metricdata.DataPoint[int64]{
				{Attributes: attribute.NewSet(attribute.String("currency", "EUR")), Value: 1999},
			},
		},
	}, h.collect(t, "orders.revenue"), metricdatatest.IgnoreTimestamp(), metricdatatest.IgnoreExemplars())
}

func TestPlace_WhenSaved_RevenueExemplarPointsAtThePlaceSpan(t *testing.T) {
	h := newHarness(t, fakeStore{})

	require.NoError(t, h.service.Place(t.Context(), orders.Order{ID: "o-1", TotalMinor: 1999, Currency: "EUR"}))

	dataPoints := h.collect(t, "orders.revenue").Data.(metricdata.Sum[int64]).DataPoints
	require.Len(t, dataPoints, 1)
	require.Len(t, dataPoints[0].Exemplars, 1)
	require.Equal(t, h.spans.Ended()[0].SpanContext().TraceID(), trace.TraceID(dataPoints[0].Exemplars[0].TraceID))
}

func TestPlace_WhenStoreFails_RecordsTheErrorAndSetsTheStatus(t *testing.T) {
	storeErr := errors.New("connection reset")
	h := newHarness(t, fakeStore{err: storeErr})

	err := h.service.Place(t.Context(), orders.Order{ID: "o-2", TotalMinor: 500, Currency: "EUR"})

	require.ErrorIs(t, err, storeErr)
	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, codes.Error, ended[0].Status().Code)
	require.Equal(t, "order not saved", ended[0].Status().Description)
	require.Len(t, ended[0].Events(), 1)
	require.Equal(t, "exception", ended[0].Events()[0].Name)
}
```

## internal/httpapi/router_test.go

```go
package httpapi_test

import (
	"net/http"
	"net/http/httptest"
	"testing"

	"github.com/go-chi/chi/v5"
	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel/attribute"
	sdkmetric "go.opentelemetry.io/otel/sdk/metric"
	"go.opentelemetry.io/otel/sdk/metric/metricdata"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
	"go.opentelemetry.io/otel/sdk/trace/tracetest"

	"example.com/shop/internal/httpapi"
)

type harness struct {
	handler http.Handler
	spans   *tracetest.SpanRecorder
	reader  *sdkmetric.ManualReader
}

func newHarness(t *testing.T) harness {
	t.Helper()
	spans := tracetest.NewSpanRecorder()
	reader := sdkmetric.NewManualReader()
	ok := func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusOK) }
	handler := httpapi.NewHandler(func(r chi.Router) {
		r.Get("/orders/{id}", ok)
		r.Route("/v1", func(r chi.Router) { r.Get("/customers/{customerID}/orders", ok) })
		r.Get("/health/live", ok)
	}, sdktrace.NewTracerProvider(sdktrace.WithSpanProcessor(spans)), sdkmetric.NewMeterProvider(sdkmetric.WithReader(reader)))
	return harness{handler: handler, spans: spans, reader: reader}
}

func (h harness) get(t *testing.T, method, target string) int {
	t.Helper()
	recorder := httptest.NewRecorder()
	h.handler.ServeHTTP(recorder, httptest.NewRequestWithContext(t.Context(), method, target, http.NoBody))
	return recorder.Code
}

func (h harness) durationRoute(t *testing.T) (string, bool) {
	t.Helper()
	var collected metricdata.ResourceMetrics
	require.NoError(t, h.reader.Collect(t.Context(), &collected))
	for _, scope := range collected.ScopeMetrics {
		for _, metric := range scope.Metrics {
			if metric.Name != "http.server.request.duration" {
				continue
			}
			histogram, isHistogram := metric.Data.(metricdata.Histogram[float64])
			require.True(t, isHistogram)
			require.Len(t, histogram.DataPoints, 1)
			route, found := histogram.DataPoints[0].Attributes.Value("http.route")
			return route.AsString(), found
		}
	}
	require.FailNow(t, "http.server.request.duration not collected")
	return "", false
}

func spanAttribute(t *testing.T, span sdktrace.ReadOnlySpan, key string) attribute.Value {
	t.Helper()
	for _, kv := range span.Attributes() {
		if string(kv.Key) == key {
			return kv.Value
		}
	}
	require.FailNow(t, "span attribute missing", "key %q", key)
	return attribute.Value{}
}

func TestHandler_WhenARouteMatches_SpanNameAndRouteAreThePattern(t *testing.T) {
	h := newHarness(t)

	require.Equal(t, http.StatusOK, h.get(t, http.MethodGet, "/orders/42"))

	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, "GET /orders/{id}", ended[0].Name())
	require.Equal(t, "/orders/{id}", spanAttribute(t, ended[0], "http.route").AsString())
}

func TestHandler_WhenARouteMatches_MetricRouteIsThePatternNotThePath(t *testing.T) {
	h := newHarness(t)

	h.get(t, http.MethodGet, "/orders/42")

	route, found := h.durationRoute(t)
	require.True(t, found)
	require.Equal(t, "/orders/{id}", route)
}

func TestHandler_WhenTheRouteIsInASubrouter_RouteIsTheFullPattern(t *testing.T) {
	h := newHarness(t)

	h.get(t, http.MethodGet, "/v1/customers/c-9/orders")

	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, "GET /v1/customers/{customerID}/orders", ended[0].Name())
}

func TestHandler_WhenNoRouteMatches_NameIsTheMethodAndThereIsNoRoute(t *testing.T) {
	h := newHarness(t)

	require.Equal(t, http.StatusNotFound, h.get(t, http.MethodGet, "/nope/7"))

	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	require.Equal(t, "GET", ended[0].Name())
	_, found := h.durationRoute(t)
	require.False(t, found)
}

func TestHandler_WhenTheMethodIsNotStandard_NameIsHTTP(t *testing.T) {
	h := newHarness(t)

	h.get(t, "FOO", "/orders/42")

	require.Equal(t, "HTTP", h.spans.Ended()[0].Name())
}

func TestHandler_WhenThePathIsAHealthProbe_NoSpanIsRecorded(t *testing.T) {
	h := newHarness(t)

	require.Equal(t, http.StatusOK, h.get(t, http.MethodGet, "/health/live"))

	require.Empty(t, h.spans.Ended())
}
```

## internal/outbound/client_test.go

```go
package outbound_test

import (
	"log/slog"
	"net/http"
	"net/http/httptest"
	"testing"

	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/propagation"
	"go.opentelemetry.io/otel/trace"

	"example.com/shop/internal/outbound"
	"example.com/shop/internal/telemetry"
)

func TestClient_WhenCalledInsideASpan_SendsTheTraceparentOfAChildSpan(t *testing.T) {
	t.Cleanup(func() { otel.SetTextMapPropagator(propagation.NewCompositeTextMapPropagator()) })
	providers, err := telemetry.Setup(t.Context(), telemetry.Config{Export: false, Logger: slog.New(slog.DiscardHandler)})
	require.NoError(t, err)
	t.Cleanup(func() { require.NoError(t, providers.Shutdown(t.Context())) })

	var received string
	server := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		received = r.Header.Get("traceparent")
		w.WriteHeader(http.StatusNoContent)
	}))
	t.Cleanup(server.Close)

	ctx, parent := providers.Traces.Tracer("test").Start(t.Context(), "parent")
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, server.URL, http.NoBody)
	require.NoError(t, err)
	response, err := outbound.NewClient(providers.Traces, providers.Metrics).Do(request)
	require.NoError(t, err)
	require.NoError(t, response.Body.Close())
	parent.End()

	require.Len(t, received, 55)
	require.Equal(t, parent.SpanContext().TraceID().String(), received[3:35])
	require.NotEqual(t, parent.SpanContext().SpanID().String(), received[36:52], "the outbound span is a child")
	require.Equal(t, trace.FlagsSampled.String(), received[53:])
}
```
