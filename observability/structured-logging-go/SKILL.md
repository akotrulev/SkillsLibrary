---
name: structured-logging
description: Use when setting up structured logging in a Go service with log/slog (JSON on stdout, trace ids, redaction, Loki). Triggers "my Go logs are not JSON". Not for traces or metrics (opentelemetry).
disable-model-invocation: true
---

# Observability — Structured Logging (Go, `log/slog`)

`log/slog` is the only logging API in a Go service. Every line is one JSON object on stdout, carrying the `trace_id` and `span_id` of the request or job it belongs to; the container runtime keeps the stream, Alloy ships it to Loki, and the derived field in Loki jumps from the line to its trace (`logs-traces-setup`). This skill owns what a call says and how the line is written. `opentelemetry` owns the spans the ids point at. The handler, its tests and the `net/http` wiring ran on Go 1.27.5 with `-race -shuffle=on`: the telemetry module reference of the `opentelemetry` skill, files `internal/telemetry/logging.go` and `logging_test.go`.

## Version detection

Read the `go` line in `go.mod`. `log/slog` is standard from **Go 1.21**; `slog.DiscardHandler` needs 1.24 and `slog.NewMultiHandler` 1.26 (both in Go 1.27, the primary, and 1.26). On a `go 1.21`–`1.23` project use `slog.NewTextHandler(io.Discard, nil)` in tests and a hand-written fan-out, and say so. A project on `zap`, `zerolog` or `logrus` keeps it unless the task is the migration; flag it, because none of them takes the trace id from the context the way the handler below does. Never raise the `go` line for a logging change.

## The house handler

`slog.NewJSONHandler(os.Stdout, …)` wrapped by one small handler of the project's own that adds the ids from the record's context:

```go
func NewLogger(w io.Writer, level slog.Leveler) *slog.Logger {
	return slog.New(TraceHandler{Handler: slog.NewJSONHandler(w, &slog.HandlerOptions{Level: level})})
}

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
```

`main` builds it once, calls `slog.SetDefault(logger)` so the standard `log` package and libraries that still use it land in the same stream, and passes the `*slog.Logger` to every constructor. A package never calls the `slog.Info` family on the default logger (`sloglint` `no-global`).

- **The log path is stdout, not the OpenTelemetry Logs SDK.** The `otelslog` bridge (contrib v1.48.0, `bridges/otelslog` v0.21.1) is an `slog.Handler` that exports each record through the Logs SDK and **writes nothing to stdout**, so it is not how a stdout line gets its trace id. A project that also ships logs by OTLP adds the bridge beside the house handler with `slog.NewMultiHandler` (1.26); that is a deliberate second path, and the Collector then must not also tail stdout.
- **The field is `trace_id`**, 32 lowercase hex characters, the W3C form. `logs-traces-setup`'s derived-field regex `"(?:TraceId|trace_id)"\s*:\s*"([0-9a-f]{32})"` matches it (tested against a real line), so the one Loki data source serves .NET and Go.
- **A line without a valid span has no trace fields**, not zeros: startup, shutdown and `net/http`'s own lines carry none.
- **`WithGroup` nests the ids.** The record's attributes belong to the open group, so `logger.WithGroup("order")` writes `{"order":{"trace_id":…}}`. The derived-field regex still matches the raw line (tested), but a LogQL filter on a top-level `trace_id` does not. The house logger uses `With` for context and never `WithGroup`.
- **Log level** comes from configuration through a `slog.LevelVar` or the constructor argument (`info` in production, `debug` only for a named incident). The levels `time`, `level` and `msg` keep slog's names: `sloglint` forbids reusing them as attribute keys.
- **Loki labels are low-cardinality** (`service`, `environment`, `level`, set by Alloy). Everything else, `trace_id` and `order_id` included, is a field in the line.
- **`net/http`'s own errors** (a handler panic, a TLS handshake) go to the standard logger as text unless the server is told otherwise: `server.ErrorLog = slog.NewLogLogger(logger.Handler(), slog.LevelError)` turns a recovered panic into one ERROR line, `http: panic serving …` (tested).

## A call says what happened; attributes carry the data

```go
logger.InfoContext(ctx, "order placed",
	slog.String("order_id", order.ID),
	slog.Int64("total_minor", order.TotalMinor),
	slog.String("currency", order.Currency),
)
logger.WarnContext(ctx, "stock short", slog.String("sku", sku), slog.Int("requested", qty), slog.Int("available", available))
```

- **Every call is a `*Context` method** (`InfoContext`, `ErrorContext`, `LogAttrs`), because the context is where the trace id comes from. `logger.Info("…")` has no context, so the line cannot be pivoted to its trace; `sloglint` `context: all` fails it.
- **The message is a constant** that names the event (`"order placed"`). Values go in attributes, so they are queryable and the message is greppable. `fmt.Sprintf` in a message, or `+` with a value, is a finding. `slog.String`, `slog.Int64` and the other typed constructors over the `"key", value` pairs: a misplaced pair becomes `!BADKEY` at run time, a typed attribute does not compile.
- **Keys are `snake_case`** (`order_id`, `total_minor`; `sloglint` `key-naming-case: snake`), stable once published: renaming one breaks every saved query and alert. Span attributes are dotted (`order.id`); Loki's JSON parser turns a dot into an underscore anyway.
- **Context that applies to every line of a unit of work** is `logger.With(slog.String("order_id", id))` once, or a span attribute, not repeated on each call.
- **A hot path pays for what it logs.** `logger.Enabled(ctx, slog.LevelDebug)` before building an expensive attribute; an attribute whose value implements `slog.LogValuer` is resolved only when the line is written.

## Levels

| Level | Use for | Production volume |
|---|---|---|
| `Error` | A failure the service could not handle and a human must look at: an unhandled 5xx, a job that gave up | Rare; each one is alertable |
| `Warn` | A degraded but handled path: a retry that ran out on an optional dependency, a fallback taken, input rejected for a reason worth watching | Low |
| `Info` | Business events and lifecycle: order placed, job finished, listening, shutdown started | Moderate |
| `Debug` | Diagnostic detail for a developer | Off in production |

A client's 4xx is not an `Error`: it is the client's mistake. Log it at `Info` or `Warn`, or not at all. There is **no access-log line per request**: the span and `http.server.request.duration` already record it, and a line that restates them is cost without a decision.

## Errors — log once, where they are handled

```go
if err := s.store.Save(ctx, order); err != nil {
	s.log.ErrorContext(ctx, "order not saved", slog.String("order_id", order.ID), slog.Any("error", err))
	return fmt.Errorf("place order %s: %w", order.ID, err)
}
```

- **The error is `slog.Any("error", err)`**: the JSON handler writes `err.Error()`, so the `%w` chain is in the line. Never `fmt.Sprintf("…: %v", err)` into the message.
- **Log at the boundary that handles the error, once.** A function that returns the error does not also log it: the same failure three times in Loki is three alerts. The snippet above logs and returns because `Place` is the handler for the span and the metric; a layer below it only wraps and returns.
- **A stopping signal is not a failure.** A job loop that ends because its context was cancelled logs `Info`, not `Error` (`concurrency`).

## Secrets and personal data

```go
type Secret string

func (Secret) LogValue() slog.Value {
	return slog.StringValue("[REDACTED]")
}
```

- **A type that holds a secret implements `slog.LogValuer` once**, and every log site is covered: `slog.Any("token", telemetry.Secret(raw))` writes `[REDACTED]` (tested; the secret string is nowhere in the output). A config struct logs a `LogValue` that returns `slog.GroupValue` of its safe fields.
- **The valuer only works while the value keeps its type.** `slog.String("token", string(secret))` bypasses it and writes the secret (tested): a secret never converts to a string to be logged, and a secret type is not `fmt`-printed either (`%v` ignores `LogValue`).
- No request body, `Authorization` header, cookie, token, password, card number or full SQL with its bound values. An email, name, address or IP is personal data: log an id instead; where policy allows the value, a hash. A secret is a blocker (invariant N12).
- `otelpgx` keeps bound parameters off the spans; the log is held to the same line.

## Tests

- **The handler is tested at its public entry point**, a `bytes.Buffer` as the writer: with a span context in `ctx` the line has `trace_id` and `span_id` equal to the literal ids; without one it has neither; `With` keeps them; a group nests them and the Loki regex still matches; a level below the threshold writes nothing; a `Secret` is redacted and a string is not.
- **Other tests do not assert on logs** (`unit-testing`). A module's test passes `slog.New(slog.DiscardHandler)`; a test that needs to read what was logged reads it through the handler above, in that package's tests only.
- A writer that another goroutine writes to (a server's `ErrorLog`) is a mutex-guarded buffer, or `-race` reports it.

## Rules

The standards are the be-go rule files `go.md` (Logs, events and telemetry) and `go-lint.md` (`sloglint`, `forbidigo` on `log` and `fmt.Print*`): the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none. Where they and this skill disagree, the rule files win.

- `log/slog` only, JSON on stdout through the house handler; the logger is passed by constructor
- Every call is a `*Context` method with a constant message and typed `snake_case` attributes
- The trace id is `trace_id`, added by the handler from the context, nowhere else
- Errors are logged once, where they are handled, as `slog.Any("error", err)`
- A secret type implements `slog.LogValuer`; no secret or personal data in a line
- `error` is for what a human must act on; a client 4xx is not one

## What NOT to do

- No `log.Printf`, `fmt.Println` or `println` in service code (`forbidigo`); `fmt.Fprintln(os.Stderr, …)` in `main` for a startup failure is the one exception
- No `fmt.Sprintf` or `+` building the message
- No `slog.Info` on the global logger, no logger in a package variable
- No `otelslog` bridge as the stdout path; no second logging library beside `slog`
- No log files written by the service, no in-process rotation
- No `WithGroup` on the house logger; no logging an error and returning it
- No per-item line in a hot loop: one summary per run, and a counter for the skips
- No secret converted to a plain string to be logged

## Generation steps

1. Read `go.mod` and where the logger is built today; match the project's layout
2. Write `NewLogger` and `TraceHandler` in `internal/telemetry`; build the logger once in `main`, `slog.SetDefault`, set `ErrorLog` on each `http.Server`
3. Replace `log` and `fmt.Print*` calls with `*Context` calls, moving values into typed attributes and passing `ctx`
4. Give each secret-holding type a `LogValue`
5. Add the handler's tests; run `go vet ./...` and `go test -race -shuffle=on -count=1 ./...`
6. Check one request's lines in Loki carry `trace_id` and that no secret appears in a sample

Read 2026-12-17: `log/slog` (Go 1.27.5 `go doc`: `Handler`, `Record.AddAttrs`, `LogValuer`, `NewLogLogger`, `DiscardHandler`, `NewMultiHandler`); `go.opentelemetry.io/otel/trace` v1.48.0 (`SpanContextFromContext`); the contrib v1.48.0 release (`bridges/otelslog` v0.21.1); `net/http` `Server.ErrorLog`.
