---
name: opentelemetry
description: Use when instrumenting a Go service with OpenTelemetry (SDK setup, spans, metrics, otelhttp, otelpgx). Triggers "instrument this Go service", "add a span". Not for log shaping (structured-logging).
disable-model-invocation: true
---

# Observability — OpenTelemetry (Go 1.27 primary / 1.26 supported)

Instruments a Go service with the OpenTelemetry SDK: `otelhttp` on the router and the outbound client, `otelpgx` on the pool, the Go runtime metrics, and the spans and metrics a module adds for its own business events. Exports OTLP/gRPC to the Collector, which routes to Tempo and Prometheus or Mimir. Logs reach Loki from stdout (`structured-logging`), so this SDK exports none. The files behind every snippet ran on Go 1.27.5 with `-race -shuffle=on`: `references/telemetry-module.md`.

## Version detection

Read `go.mod`: the `go` line and the `otel`, `chi` and `pgx` versions. **Go 1.27 primary, 1.26 supported; never raise the `go` line.** The versions below (read 2026-12-17 from `proxy.golang.org`) need `go 1.26` (`otelpgx` 1.25, `chi` 1.24). A project on an older line pins the last release that fits and says so: `go get` would raise it.

| Module | Version | From |
|---|---|---|
| `go.opentelemetry.io/otel`, `sdk`, `sdk/metric`, `trace`, `metric`, the OTLP trace and metric gRPC exporters | v1.48.0 (2026-12-03) | the core release |
| `…/contrib/instrumentation/net/http/otelhttp`, `…/instrumentation/runtime` | v0.73.0 | contrib release **v1.48.0** (2026-12-05) |
| `github.com/exaring/otelpgx` | v0.14.0 (2026-12-03) | its own repository |

**The contrib modules are `v0.x` and each has its own version number.** Pin them all from one contrib release (its GitHub release title lists the numbers), never by guessing a matching minor: v1.48.0 lists otelhttp and runtime at v0.73.0, `bridges/otelslog` at v0.21.1. **Traces, metrics and logs are all stable in Go** (`opentelemetry.io/docs/languages/go`; `otel/log` and `otel/sdk/log` are v1.48.0), but the OTLP log exporters are still v0.24.0.

## Setup — once, in `main`

`internal/telemetry` builds both providers from the SDK's own `OTEL_*` variables. `main` reads one thing: whether to export.

```go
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

	providers := &Providers{Traces: sdktrace.NewTracerProvider(traceOptions...), Metrics: sdkmetric.NewMeterProvider(metricOptions...)}
	if err := runtime.Start(runtime.WithMeterProvider(providers.Metrics)); err != nil {
		return nil, errors.Join(fmt.Errorf("telemetry: runtime metrics: %w", err), providers.Shutdown(ctx))
	}
	otel.SetTracerProvider(providers.Traces)
	otel.SetMeterProvider(providers.Metrics)
	otel.SetTextMapPropagator(propagation.NewCompositeTextMapPropagator(propagation.TraceContext{}, propagation.Baggage{}))
	return providers, nil
}
```

`main` calls it with `Config{Export: os.Getenv("OTEL_EXPORTER_OTLP_ENDPOINT") != "", Logger: logger}`. The rest is the SDK's, so config is data, not code:

- **`OTEL_EXPORTER_OTLP_ENDPOINT` unset: nothing is exported**, but spans are still created, so log lines carry trace ids in local runs and tests. The exporters read the endpoint (an `http://` scheme means insecure gRPC; the default is `https://localhost:4317`), `…_HEADERS` and `…_TIMEOUT`. It is the **Collector**, never Tempo or Prometheus.
- **Resource**: `resource.Default()` reads `OTEL_SERVICE_NAME` and `OTEL_RESOURCE_ATTRIBUTES` (`service.version=…,deployment.environment.name=…`) and falls back to `unknown_service:<binary>`. It is computed once per process.
- **Sampler**: the SDK reads `OTEL_TRACES_SAMPLER` (**default `parentbased_always_on`**, so production sets `parentbased_traceidratio`) and `OTEL_TRACES_SAMPLER_ARG` (`0.1`).
- **Exemplars** are on by default (`OTEL_METRICS_EXEMPLAR_FILTER=trace_based`): a metric recorded under a sampled span carries its trace id, the exemplar link in Grafana. The export interval is `OTEL_METRIC_EXPORT_INTERVAL` (60 s).
- **The global propagator is a no-op until set.** Without `SetTextMapPropagator`, no `traceparent` is read or sent and every service starts its own trace.
- **SDK errors** (a failed batch export) go to the global error handler, which prints a text line through `log`; the handler above sends them to the JSON logger.
- **Globals are set here and nowhere else.** A module takes `trace.TracerProvider` and `metric.MeterProvider` by constructor, so a test passes recorder-backed ones.

**Shutdown runs on a fresh timeout context.** The signal context is already cancelled when the process stops, so flushing on it loses the last batch:

```go
defer func() {
	flushCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), flushTimeout)
	defer cancel()
	if err := providers.Shutdown(flushCtx); err != nil {
		logger.ErrorContext(flushCtx, "telemetry flush failed", slog.Any("error", err))
	}
}()
```

In a service with a `Service.Run`, hand `providers.Shutdown` to its `Flush` (`concurrency`): it flushes last, on its own 5 s budget, so a slow drain cannot starve it. A Collector that is down shows up as this error, not a hang (tested with a 500 ms budget).

## HTTP — router, route pattern, outbound client

**Server:** `otelhttp.NewHandler(router, "server", …)` around the whole router, with `WithTracerProvider`, `WithMeterProvider`, `WithRouteTracking()` and a `WithFilter` that drops `/health/live` and `/health/ready` (probes otherwise dominate the traces). **Client:** `otelhttp.NewTransport(http.DefaultTransport, …)` as the `Transport` of every outbound `http.Client`, which also puts `traceparent` on the request: the child span's id is in the header, the trace id is the caller's (tested).

**A span name and `http.route` are the route pattern, never the raw path.** Settled 2026-12-17 against chi v5.5.0 and otelhttp v0.73.0:

- otelhttp reads the route from `http.Request.Pattern`, which **chi v5.5.0 sets only on its own copy of the request**, so a handler around the router never sees it. Bare, a chi service gets the span name `GET` (method only), no `http.route` on the span, and **no `http.route` on `http.server.request.duration`**; the raw path is only the `url.path` span attribute. An unknown method is `HTTP`, with `http.request.method=_OTHER`.
- otelhttp v0.73.0 added `RouteMiddleware` and `WithRouteTracking()` for exactly this case, a router that copies the request. Place `otelhttp.RouteMiddleware` first in chi's `Use`, then a middleware that copies chi's pattern back from the route context: a later middleware that calls `r.WithContext` hides it again, and the span is `GET` (tested):

```go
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

- With it, `GET /orders/42` is the span `GET /orders/{id}` with `http.route=/orders/{id}`, the same attribute is on the duration metric, a subrouter gives the full pattern, and an unmatched path stays `GET` with no route (a 404 never mints a series per path). **Without `WithRouteTracking()` the middleware does nothing**, and `chiPattern` sits inside `RouteMiddleware` because it sets the pattern after `next` returns and the middleware reads it in its own `defer`. This rests on how otelhttp reads the route, so the router test pins it on every contrib upgrade.

## Postgres and runtime metrics

```go
config.ConnConfig.Tracer = otelpgx.NewTracer(otelpgx.WithTracerProvider(tp), otelpgx.WithMeterProvider(mp))
pool, err := pgxpool.NewWithConfig(ctx, config)
…
err = otelpgx.RecordStats(pool, otelpgx.WithStatsMeterProvider(mp))
```

- **`otelpgx` only creates spans when the context already carries a recording span.** A query in a background job with no span of its own produces no span (tested against `postgres:18`), so a job starts one span per run. The spans seen were `connect`, `pool.acquire` and the operation (`SELECT`), the last a child of the caller's span.
- **The SQL text is a span attribute, the parameters are not** (`db.query.text`; `WithIncludeQueryParameters` is off: leave it off). `WithSpanErrorFilter` keeps an expected error (a unique violation the store maps to a conflict) from marking the span failed. `pgx.ErrNoRows` is already not an error span.
- **Pool metrics** `pgxpool.acquires`, `acquired_connections`, `idle_connections`, `max_connections`, `canceled_acquires`, `empty_acquire_wait_time` and the rest, from `RecordStats` (1 s refresh by default); `db.client.operation.duration` and `db.client.operation.errors` from the tracer.
- **Runtime metrics** (`runtime.Start`): `go.memory.used`, `go.memory.allocated`, `go.memory.allocations`, `go.memory.gc.goal`, `go.goroutine.count`, `go.processor.limit`, `go.config.gogc`; GC pause and CPU time are opt-in (`OTEL_GO_X_RUNTIME_METRICS_OPTIN`).

## One tracer and one meter per module

A module's constructor takes the two providers and names its scope `<app>.<module>` (`shop.orders`). Instruments are created once, in the constructor, and kept on the struct; `NewService` returns the error each creation can return.

```go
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
	s.log.InfoContext(ctx, "order placed", slog.String("order_id", order.ID), slog.Int64("total_minor", order.TotalMinor))
	return nil
}
```

- **A span name is an operation** (`order.place`), never data. A span attribute is dotted (`order.id`), a log attribute snake_case (`order_id`).
- **An error span records the error and sets the status**: `RecordError` adds the `exception` event, `SetStatus(codes.Error, …)` takes a constant phrase, never `err.Error()` (it can carry data). Without the status the span reads as a success. `defer span.End()` on the line after `Start` (`spancheck`).
- **Bounded attribute values.** A per-record id (`order.id`, `user.id`) is a span attribute and **never a metric attribute**: one series per order breaks Prometheus. A metric attribute is a route pattern, a method, a status, a currency, a bounded tenant. Invariant N10, a blocker.
- **Count every silent skip**: an item a job skips gets a counter and a log line, with the reason as a bounded attribute.
- **Metric names are `lowercase.dot.case` with a UCUM unit** (`{order}`, `s`); Prometheus renders `orders_placed_total`.
- **Money in telemetry (`money`):** `int64` minor units plus the currency code on a span (`order.total_minor`, `order.currency`); a total is an `Int64Counter` of minor units with the currency as its one attribute (`orders.revenue`, unit `{minor_unit}`). Never a float, never a metric attribute.

## Tests

A module's tests read what it recorded and never start a Collector.

```go
spans := tracetest.NewSpanRecorder()
reader := sdkmetric.NewManualReader()
service, err := orders.NewService(store, slog.New(slog.DiscardHandler),
	sdktrace.NewTracerProvider(sdktrace.WithSpanProcessor(spans)),
	sdkmetric.NewMeterProvider(sdkmetric.WithReader(reader)))
…
var collected metricdata.ResourceMetrics
require.NoError(t, reader.Collect(t.Context(), &collected))
metricdatatest.AssertEqual(t, want, got, metricdatatest.IgnoreTimestamp(), metricdatatest.IgnoreExemplars())
```

- **The expected figure is a literal** (`1999`) and the data point's attribute set is `{currency=EUR}` and nothing else, which is also the cardinality test. A metric recorded under a sampled span carries an exemplar, so `AssertEqual` fails without `IgnoreExemplars()`; one test asserts the exemplar's trace id is the span's.
- Tested: the error path (status `Error`, one `exception` event); route name and `http.route` on span and metric, a subrouter, a 404, a non-standard method, a filtered probe; `traceparent` outbound; `Setup` with export off, with the Collector down (`Shutdown` returns the error) and with an SDK error (one JSON line). A test that sets the global propagator resets it in `t.Cleanup`.

## Rules

The standards are the be-go rule files `go.md` (Logs, events and telemetry) and `go-lint.md` (`sloglint`, `spancheck`, `forbidigo`): the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none. Where they and this skill disagree, the rule files win.

- Providers built once in `main`, flushed on a fresh timeout context; one Collector endpoint (invariant N11)
- `otelhttp` on the router and every outbound client; the route pattern is the span name and `http.route`
- One tracer and meter per module, `<app>.<module>`, by constructor; every span ended, every error span recorded with its status
- A per-record id is never a metric attribute (N10); money is minor units plus a currency
- A new entry point, outbound call, job or business event ships with its log, span and metric, named in the report

## What NOT to do

- No `otelslog` bridge as the stdout log path (`structured-logging`)
- No `otelhttp` over chi without the route middleware
- No exporter pointing at Tempo or Prometheus; no `parentbased_always_on` in production
- No `otel.Tracer(...)` or `otel.Meter(...)` package variable; no instrument created per call
- No shutdown on the cancelled signal context
- No span name built from data or the raw path; no `WithIncludeQueryParameters`, request body, token or personal data as an attribute
- No contrib module version picked by eye

## Generation steps

1. Read `go.mod`; match the `go` line, router and pool; confirm the Collector endpoint and the resource attributes the deployment sets
2. Add the modules at the versions above, contrib ones from one release; `go mod tidy`
3. Write `internal/telemetry` (`Setup`, the route middlewares) and call it first in `main`, with the flush on a fresh context
4. Put `otelhttp` on the router and each client, `otelpgx` on the pool; add `RouteMiddlewares` to the chi router
5. One tracer and meter per module by constructor; add the span, log and metric per new entry point, job and business event
6. Test them with `tracetest` and `ManualReader`; run `go vet ./...` and `go test -race -shuffle=on -count=1 ./...`; report both and the signals added

Read 2026-12-17: `go.opentelemetry.io/otel` v1.48.0 (`sdk/trace`, `sdk/metric`, `sdk/resource`, `tracetest`, `metricdatatest`, the OTLP gRPC exporters' `doc.go`); `opentelemetry.io/docs/languages/go` (status table); the contrib v1.48.0 release notes and `otelhttp`, `instrumentation/runtime` v0.73.0 (`go doc`, source); `github.com/exaring/otelpgx` v0.14.0 (`go doc`, source); `github.com/go-chi/chi/v5` v5.5.0 (source: no `Request.Pattern`); `log/slog`.
