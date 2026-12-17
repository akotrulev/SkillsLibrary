---
name: patterns-apply
description: Use when scaffolding Go backend code (contract-first chi service, handlers, error mapper, outbound client). Triggers "scaffold a Go service". Not for design decisions (patterns).
disable-model-invocation: true
---

# Go Service — Generator

Scaffolds a Go HTTP service: **chi on `net/http`**, handlers generated against the OpenAPI document by **oapi-codegen's strict server**, one error mapper writing RFC 9457 problems, one outbound client per dependency, and a composition root in `cmd/<app>/main.go` that wires plain constructors. The standard library and a plain function come before a package or an interface (`patterns`).

The whole skeleton, compiled and tested on `golang:1.27` (go1.27.5, 2026-12-17), is in `references/service-skeleton.md`; this file shows the parts that carry a decision. Stores: `persistence`; goroutines: `concurrency`; tests: `unit-testing`.

## Version policy

Read `go.mod` first. **Go 1.27 primary, 1.26 supported**; never raise the `go` line (`go get` of a dependency that needs a newer Go rewrites it: diff `go.mod` after every `go get`). Read from `proxy.golang.org` on 2026-12-17: chi v5.5.0 (`Use` panics once a route exists on the same mux); oapi-codegen v2.9.0 with runtime v1.10.0 (generated code needs Go 1.26; run `go tool oapi-codegen` after `go get -tool`); go-jwt-middleware v3.4.1 (what Auth0's Go quickstart uses; v2 is another API, never mixed in); `x/oauth2` v0.38.0; `otelhttp` v0.73.0; `backoff/v5` v5.0.3; `caarlos0/env/v11` v11.4.2.

`encoding/json/v2` imports and runs on go1.27.5 with `GOEXPERIMENT` unset (compiled). The house stays on `encoding/json`, which the generated code and these libraries use: v2 is a project decision. `uuid.NewV7` is the standard library's from 1.27; a `go 1.26` line uses `github.com/google/uuid`.

## Inputs needed

1. The operations (verb, path, success and failure cases): `api/openapi.yaml` before any Go
2. The modules, each outbound dependency, the Auth0 issuer, audience and permission per operation
3. Whether a store is in scope (`Ready` is the function it later fills). Match the project's own layout over these defaults

## Layout

```
cmd/<app>/main.go              the composition root: the only file that reads the environment
internal/<module>/             types, constructors, errors; flat until size earns a subpackage
internal/<module>/internal/…   what other modules may not import: the compiler refuses it
internal/httpapi/              handlers, the error mapper, the router, middleware
internal/auth/  internal/<dependency>/    token validation; one outbound client each
api/                           openapi.yaml, oapi-codegen.yaml, the generated api.gen.go
```

No `pkg/`, and no package named `http`, `util`, `common`, `helpers` or `models`.

## Contract first

oapi-codegen turns `api/openapi.yaml` into the models and a `StrictServerInterface`; handlers implement it, so a handler that drifts from the contract does not compile. Strict generation needs a server target beside it:

```yaml
package: api
generate:
  models: true
  chi-server: true
  strict-server: true
output: api.gen.go
```

`api/generate.go` holds `//go:generate go tool oapi-codegen -config oapi-codegen.yaml openapi.yaml`; the generated file is never edited, and CI runs `go generate ./... && git diff --exit-code`. Shared failures are one `default` response with a `Problem` schema (`application/problem+json`).

**The stub every `Q` task tests against.** A contract task writes each method like this, naming the task that replaces it; an implementing task replaces its own method and no other:

```go
func (s *Server) GetOrder(context.Context, api.GetOrderRequestObject) (api.GetOrderResponseObject, error) {
	return nil, notImplemented("B3")
}

func notImplemented(task string) error {
	return fmt.Errorf("task %s: %w", task, ErrNotImplemented)
}
```

No embedded "unimplemented" struct: an operation added to the contract must stop compiling until someone writes it. The mapper answers `ErrNotImplemented` as `501 application/problem+json`, `type` ending `/not-implemented`, `detail` naming the task (catalog V8.6). Acceptance tests are red on it and never assert it (`test-first`); this skill's test does, to prove the stub.

## One error mapper

Every failure leaves through `ErrorMapper`, from one hand-written `Problem` struct (generated `api.Problem` has pointer fields; Go has no de-facto problem-details library, so none is added). A handler returns an error, never writes one. The generated defaults write `text/plain`, so every hook is set:

| What failed | Hook | Reaches the mapper as |
|---|---|---|
| A handler or strict middleware returned an error; the response failed to write | `StrictHTTPServerOptions.ResponseErrorHandlerFunc` | `Write(err)` |
| The body did not bind (bad JSON, `MaxBytesReader` tripped) | `StrictHTTPServerOptions.RequestErrorHandlerFunc` | `Request(err)`: wraps `ErrBadRequest`, `*http.MaxBytesError` stays in the chain |
| A path or query parameter did not bind | `ChiServerOptions.ErrorHandlerFunc` | `Request(err)` |
| No route, wrong method, a panic, a rejected token | `NotFound`, `MethodNotAllowed`, `Recoverer`, the JWT error handler | `Write(err)` |

```go
func (m *ErrorMapper) problemFor(ctx context.Context, err error) Problem {
	if _, ok := errors.AsType[*http.MaxBytesError](err); ok {
		return newProblem(http.StatusRequestEntityTooLarge, "payload-too-large", "The request body is too large.", "")
	}
	switch {
	case errors.Is(err, ErrNotImplemented):
		return newProblem(http.StatusNotImplemented, "not-implemented", "Not implemented.", err.Error())
	case errors.Is(err, auth.ErrUnauthorized):
		return newProblem(http.StatusUnauthorized, "unauthorized", "A valid access token is required.", "")
	case errors.Is(err, auth.ErrForbidden):
		return newProblem(http.StatusForbidden, "forbidden", "The token does not allow this operation.", "")
	case errors.Is(err, orders.ErrNotFound), errors.Is(err, ErrRouteNotFound):
		return newProblem(http.StatusNotFound, "not-found", "The resource does not exist.", "")
	case errors.Is(err, ErrMethodNotAllowed):
		return newProblem(http.StatusMethodNotAllowed, "method-not-allowed", "The method is not allowed on this resource.", "")
	case errors.Is(err, ErrNotReady):
		return newProblem(http.StatusServiceUnavailable, "not-ready", "The service is not ready.", "")
	case errors.Is(err, context.DeadlineExceeded):
		return newProblem(http.StatusGatewayTimeout, "upstream-timeout", "A dependency did not answer in time.", "")
	case errors.Is(err, inventory.ErrUnavailable):
		return newProblem(http.StatusBadGateway, "upstream-failed", "A dependency failed.", "")
	}
	if fields := fieldErrors(err); len(fields) > 0 {
		problem := newProblem(http.StatusBadRequest, "validation-failed", "One or more fields are invalid.", "See 'errors' for per-field messages.")
		problem.Errors = fields
		return problem
	}
	if errors.Is(err, ErrBadRequest) {
		return newProblem(http.StatusBadRequest, "malformed-request", "The request could not be read.", "")
	}
	m.log.ErrorContext(ctx, "unhandled error", "error", err)
	return newProblem(http.StatusInternalServerError, "internal-error", "Internal error.", "")
}
```

- **`type` is a stable slug**; clients branch on it, never on `title` or `detail`, and `detail` stays empty unless the class chooses otherwise. The project's `docs/specs/validation-catalog.md` wins over these slugs.
- **An unmapped error is a `500` with no detail**; the cause is logged once, here. A new domain error is a new case, never a generic fallback.
- **`traceId`** is the 32-hex trace id, the value `trace_id` carries in the logs, so a problem and its log lines join.
- **Validation reports every field**: constructors return `FieldError`s, `errors.Join` merges them, `fieldErrors` keys them into one `400`.

## Input

- **`http.MaxBytesReader` on every body** (the `MaxBody` decorator on the protected group): an oversized body becomes `413`.
- **The request converts to domain types through their constructors**, in the handler, errors joined into one problem:

```go
func (s *Server) CheckAvailability(ctx context.Context, request api.CheckAvailabilityRequestObject) (api.CheckAvailabilityResponseObject, error) {
	query, err := orders.NewStockQuery(request.Body.Sku, request.Body.Quantity)
	if err != nil {
		return nil, err
	}
	available, err := s.stock.Available(ctx, query.Sku)
	if err != nil {
		return nil, fmt.Errorf("check availability of %s: %w", query.Sku, err)
	}
	return api.CheckAvailability200JSONResponse{
		Sku:       string(query.Sku),
		Quantity:  int(query.Quantity),
		Available: available >= int(query.Quantity),
	}, nil
}
```

- The generated binder ignores unknown body fields (tested); refusing them is stated per contract.
- **Seams.** A decision takes `now time.Time` and the new id as parameters (`orders.NewHold(query, id, now)`); the handler reads the clock and `uuid.NewV7()` once and passes them in.

## Router, server and middleware

Order is **trace, recover, auth, limits**: `otelhttp.NewHandler` with `WithRouteTracking()` wraps the router and filters out `/health/…` (outside the protected group); `otelhttp.RouteMiddleware` is first in `Use`, or every span is `GET`. A request with no token is refused before its body is read. No access-log line.

```go
strict := api.NewStrictHandlerWithOptions(
	NewServer(deps.Stock),
	[]api.StrictMiddlewareFunc{requirePermissions(requiredPermissions())},
	api.StrictHTTPServerOptions{
		RequestErrorHandlerFunc:  mapper.Request,
		ResponseErrorHandlerFunc: mapper.Write,
	},
)

router.Use(otelhttp.RouteMiddleware, Recoverer(mapper))

	protected.Use(authenticate, MaxBody(deps.MaxBodyBytes))
```

- **`http.Server` sets `ReadHeaderTimeout`, `ReadTimeout`, `WriteTimeout` and `IdleTimeout`**; zero is no limit. Leave `BaseContext` unset: the signal context as base cancels every in-flight request when shutdown starts.
- `Recoverer` re-panics `http.ErrAbortHandler` and sends any other panic through the mapper (chi's own writes `text/plain`).
- **Health:** `/health/live` checks the process only (`204`); `/health/ready` runs `Ready`, the pool's `Ping` once `persistence` lands (`503` on failure).

## Auth

`go-jwt-middleware` v3 validates the token: RS256 only, the issuer exact (Auth0's ends in `/`), the audience the API identifier, the claim Auth0's `scope` string (its quickstart). The key function is the `jwks.CachingProvider`'s, built in `main` with a 5 s client (default 30 s). The library's default error handler writes its own JSON, so the mapper's replaces it.

**Deny by default, twice.** The group runs the middleware, so no valid token is a `401` before any handler. Then one strict middleware looks the operation up in a table of constants; one missing from it is a `403`, so a new operation is closed until someone opens it:

```go
func requirePermissions(required map[string]auth.Permission) api.StrictMiddlewareFunc {
	return func(next api.StrictHandlerFunc, operationID string) api.StrictHandlerFunc {
		return func(ctx context.Context, w http.ResponseWriter, r *http.Request, request any) (any, error) {
			permission, listed := required[operationID]
			if !listed || !auth.Has(ctx, permission) {
				return nil, auth.ErrForbidden
			}
			return next(ctx, w, r, request)
		}
	}
}
```

**Service-to-service tokens** come from `clientcredentials.Config`, whose client fetches, caches and refreshes the token. The `oauth2.HTTPClient` context value carries the base client, so its timeout and `otelhttp` transport apply to the token request and every call; the context must outlive requests, hence `WithoutCancel`:

```go
func serviceClient(ctx context.Context, cfg config) *http.Client {
	base := &http.Client{Timeout: cfg.InventoryTimeout, Transport: otelhttp.NewTransport(http.DefaultTransport)}
	credentials := clientcredentials.Config{
		ClientID:       cfg.InventoryClientID,
		ClientSecret:   cfg.InventorySecret,
		TokenURL:       cfg.InventoryTokenURL,
		EndpointParams: url.Values{"audience": {cfg.InventoryAudience}},
	}
	return credentials.Client(context.WithValue(context.WithoutCancel(ctx), oauth2.HTTPClient, base))
}
```

## Outbound HTTP

One `*http.Client` per dependency, built in `main` with a `Timeout` and `otelhttp.NewTransport`. **Never `http.DefaultClient` or `http.Get`: they have no timeout.** Every request carries the caller's context and its body is always closed. A failure wraps one sentinel (`inventory.ErrUnavailable`, `502`); a deadline stays in the chain (`504`).

Retry only idempotent calls (a `GET` here), bounded, with backoff and jitter. **The choice is `cenkalti/backoff/v5`:** `Retry` honours the context, jitters by default, stops at `WithMaxTries`, and `backoff.Permanent` ends the loop (a `404` is never retried). A hand-written loop re-implements timer, jitter and cancellation; `failsafe-go` (v0.9.8, pre-1.0) is a policy engine with a circuit breaker, for the project that needs one.

`Client.Available` calls `backoff.Retry` with `WithMaxTries(3)`; `Permanent` ends the loop on a status that will not change.

## `main`

`main` calls `run(ctx, getenv, stdout) error`, so start-up is testable. Order: config, logger, telemetry, pool, stores, services, router, server. `signal.NotifyContext` cancels; shutdown runs in reverse order **on a fresh timeout context**, because the signal context is already done:

```go
server := &http.Server{
	Handler:           handler,
	ReadHeaderTimeout: 5 * time.Second,
	ReadTimeout:       15 * time.Second,
	WriteTimeout:      30 * time.Second,
	IdleTimeout:       60 * time.Second,
}
listener, err := net.Listen("tcp", cfg.ListenAddr)
if err != nil {
	return fmt.Errorf("listen on %s: %w", cfg.ListenAddr, err)
}
served := make(chan error, 1)
go func() { served <- server.Serve(listener) }()
logger.InfoContext(ctx, "listening", "addr", listener.Addr().String())

select {
case err := <-served:
	return fmt.Errorf("serve: %w", err)
case <-ctx.Done():
}

shutdownCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), cfg.ShutdownTimeout)
defer cancel()
if err := server.Shutdown(shutdownCtx); err != nil {
	return fmt.Errorf("shutdown: %w", err)
}
return nil
```

`config` is one struct read once by `loadConfig` (`caarlos0/env`): a required secret has `required,notEmpty` and no `envDefault`; `getenv` is injected so a test passes a map. Telemetry and the pool slot in before `server`, a `defer` each, so they close after it.

## Module boundaries

A module's public surface is what its package exports. Its internals sit under `internal/<module>/internal/`, and **the compiler refuses an import of them from any other module** (checked: `use of internal package … not allowed`). `depguard` in `.golangci.yml` states the rest: the domain package imports no pgx, chi or OTel SDK. **There is no architecture test to write.** One schema per module is `persistence`.

## Rules

The standards are the be-go rule files: the project's copy in `.claude/rules/be-go/` (`go.md`, and `go-api.md`, `go-config.md`, `go-contracts.md` for these files), or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation outputs

1. `api/openapi.yaml`, the generator config, the generated file
2. Domain types and constructors; handlers (a stub per operation until its task); the permission table; a mapper case per new domain error; `main` wiring per new dependency
3. Unit tests per logic-bearing unit; two prove the skeleton: a stubbed operation answers `501 application/problem+json` with the `not-implemented` type, an unmapped error answers `500` with no detail (`TestStubbedOperation` and `TestUnmappedErrorIsAnInternalErrorWithoutDetail`, in the reference)

## Validation

- `go generate ./...` then `git diff --exit-code`; `go mod tidy -diff`; the `go` line unchanged
- `go build ./...`, `go vet ./...`, `golangci-lint run`; `golangci-lint fmt --diff` prints nothing
- `go test -race -shuffle=on -count=1 ./...`

Read 2026-12-17: the oapi-codegen README, go-jwt-middleware v3 README, Auth0's Go quickstart, pkg.go.dev for `net/http`, `os/signal`, `context`, `x/oauth2/clientcredentials`, `backoff/v5`, go.dev/doc/modules/layout.
