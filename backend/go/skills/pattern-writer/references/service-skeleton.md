# Go service skeleton — the whole files

Compiled and tested on `golang:1.27` (go1.27.5) on 2026-12-17 with `go vet ./... && go test -race -shuffle=on ./...`. Module path `example.com/orders`; change it, the package names and the sample operations to the project's. Two operations show both states of a handler: `checkAvailability` is implemented (domain constructors, one outbound call), `getOrder` is a stub that answers `501`. The tests at the end are the proof that the stub, the mapper and the auth chain behave; the test doctrine is `unit-testing`.

Set-up of a new module (versions read 2026-12-17):

```
go mod init example.com/orders
go get -tool github.com/oapi-codegen/oapi-codegen/v2/cmd/oapi-codegen@v2.9.0
go get github.com/go-chi/chi/v5@v5.5.0 github.com/auth0/go-jwt-middleware/v3@v3.4.1 github.com/cenkalti/backoff/v5@v5.0.3 github.com/caarlos0/env/v11@v11.4.2 go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp@v0.73.0 go.opentelemetry.io/otel/sdk@v1.48.0 golang.org/x/oauth2@v0.38.0 github.com/oapi-codegen/runtime@v1.10.0
go generate ./... && go mod tidy
```

Contents:

- The contract
- The generator config
- The generate directive
- The composition root
- Domain types, built by constructors
- A decision that takes the time and the id as parameters
- The one error mapper
- The handlers and the stub
- The router and its middleware
- Token validation and permissions
- One outbound client
- The token issuer the tests sign with
- The proof tests

## The contract

`api/openapi.yaml`

```yaml
openapi: 3.0.3
info:
  title: Orders
  version: 1.0.0
paths:
  /availability:
    post:
      operationId: checkAvailability
      requestBody:
        required: true
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/AvailabilityRequest'
      responses:
        '200':
          description: Whether the stock covers the quantity
          content:
            application/json:
              schema:
                $ref: '#/components/schemas/Availability'
        default:
          $ref: '#/components/responses/Problem'
  /orders/{id}:
    get:
      operationId: getOrder
      parameters:
        - name: id
          in: path
          required: true
          schema:
            type: string
      responses:
        '200':
          description: The order
          content:
            application/json:
              schema:
                $ref: '#/components/schemas/Order'
        default:
          $ref: '#/components/responses/Problem'
components:
  schemas:
    AvailabilityRequest:
      type: object
      required: [sku, quantity]
      properties:
        sku:
          type: string
        quantity:
          type: integer
    Availability:
      type: object
      required: [sku, quantity, available]
      properties:
        sku:
          type: string
        quantity:
          type: integer
        available:
          type: boolean
    Order:
      type: object
      required: [id, sku, quantity, placedAt]
      properties:
        id:
          type: string
        sku:
          type: string
        quantity:
          type: integer
        placedAt:
          type: string
          format: date-time
    Problem:
      type: object
      required: [type, title, status]
      properties:
        type:
          type: string
        title:
          type: string
        status:
          type: integer
        detail:
          type: string
        instance:
          type: string
        traceId:
          type: string
        errors:
          type: object
          additionalProperties:
            type: array
            items:
              type: string
  responses:
    Problem:
      description: An RFC 9457 problem
      content:
        application/problem+json:
          schema:
            $ref: '#/components/schemas/Problem'
```

## The generator config

`api/oapi-codegen.yaml`

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/oapi-codegen/oapi-codegen/v2.9.0/configuration-schema.json
package: api
generate:
  models: true
  chi-server: true
  strict-server: true
output: api.gen.go
```

## The generate directive

`api/generate.go`

```go
package api

//go:generate go tool oapi-codegen -config oapi-codegen.yaml openapi.yaml
```

## The composition root

`cmd/app/main.go`

```go
package main

import (
	"context"
	"fmt"
	"io"
	"log/slog"
	"net"
	"net/http"
	"net/url"
	"os"
	"os/signal"
	"syscall"
	"time"

	"github.com/auth0/go-jwt-middleware/v3/jwks"
	"github.com/caarlos0/env/v11"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel"
	"golang.org/x/oauth2"
	"golang.org/x/oauth2/clientcredentials"

	"example.com/orders/internal/auth"
	"example.com/orders/internal/httpapi"
	"example.com/orders/internal/inventory"
)

type config struct {
	ListenAddr        string        `env:"LISTEN_ADDR" envDefault:":8080"`
	AuthIssuer        string        `env:"AUTH_ISSUER,required,notEmpty"`
	AuthAudience      string        `env:"AUTH_AUDIENCE,required,notEmpty"`
	InventoryURL      string        `env:"INVENTORY_URL,required,notEmpty"`
	InventoryTimeout  time.Duration `env:"INVENTORY_TIMEOUT" envDefault:"3s"`
	InventoryTokenURL string        `env:"INVENTORY_TOKEN_URL,required,notEmpty"`
	InventoryClientID string        `env:"INVENTORY_CLIENT_ID,required,notEmpty"`
	InventorySecret   string        `env:"INVENTORY_CLIENT_SECRET,required,notEmpty"`
	InventoryAudience string        `env:"INVENTORY_AUDIENCE,required,notEmpty"`
	MaxBodyBytes      int64         `env:"MAX_BODY_BYTES" envDefault:"1048576"`
	ShutdownTimeout   time.Duration `env:"SHUTDOWN_TIMEOUT" envDefault:"20s"`
}

func main() {
	if err := run(context.Background(), os.Getenv, os.Stdout); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}

func run(ctx context.Context, getenv func(string) string, stdout io.Writer) error {
	ctx, stop := signal.NotifyContext(ctx, os.Interrupt, syscall.SIGTERM)
	defer stop()

	cfg, err := loadConfig(getenv)
	if err != nil {
		return fmt.Errorf("load config: %w", err)
	}
	logger := slog.New(slog.NewJSONHandler(stdout, nil))

	issuerURL, err := url.Parse(cfg.AuthIssuer)
	if err != nil {
		return fmt.Errorf("parse AUTH_ISSUER: %w", err)
	}
	keys, err := jwks.NewCachingProvider(
		jwks.WithIssuerURL(issuerURL),
		jwks.WithCustomClient(&http.Client{Timeout: 5 * time.Second}),
	)
	if err != nil {
		return fmt.Errorf("build jwks provider: %w", err)
	}
	stock := inventory.NewClient(serviceClient(ctx, cfg), cfg.InventoryURL, 100*time.Millisecond)
	handler, err := httpapi.NewHandler(httpapi.Dependencies{
		Stock:        stock,
		Auth:         auth.Config{KeyFunc: keys.KeyFunc, Issuer: cfg.AuthIssuer, Audience: cfg.AuthAudience},
		Ready:        func(context.Context) error { return nil },
		Logger:       logger,
		Tracer:       otel.GetTracerProvider(),
		Meter:        otel.GetMeterProvider(),
		MaxBodyBytes: cfg.MaxBodyBytes,
	})
	if err != nil {
		return fmt.Errorf("build handler: %w", err)
	}

	server := &http.Server{
		Handler:           handler,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       15 * time.Second,
		WriteTimeout:      30 * time.Second,
		IdleTimeout:       60 * time.Second,
	}
	listener, err := (&net.ListenConfig{}).Listen(ctx, "tcp", cfg.ListenAddr)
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
}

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

func loadConfig(getenv func(string) string) (config, error) {
	var cfg config
	params, err := env.GetFieldParams(&cfg)
	if err != nil {
		return config{}, fmt.Errorf("read config fields: %w", err)
	}
	environment := make(map[string]string, len(params))
	for _, param := range params {
		if value := getenv(param.Key); value != "" {
			environment[param.Key] = value
		}
	}
	if err := env.ParseWithOptions(&cfg, env.Options{Environment: environment}); err != nil {
		return config{}, err
	}
	return cfg, nil
}
```

## Domain types, built by constructors

`internal/orders/orders.go`

```go
package orders

import (
	"errors"
	"strings"
)

var ErrNotFound = errors.New("order not found")

type FieldError struct {
	Field  string
	Reason string
}

func (e FieldError) Error() string {
	return e.Field + ": " + e.Reason
}

type Sku string

func NewSku(raw string) (Sku, error) {
	sku := strings.TrimSpace(raw)
	if len(sku) < 3 || len(sku) > 32 {
		return "", FieldError{Field: "sku", Reason: "must be 3 to 32 characters"}
	}
	return Sku(sku), nil
}

type Quantity int

const MaxQuantity = 1000

func NewQuantity(raw int) (Quantity, error) {
	if raw < 1 || raw > MaxQuantity {
		return 0, FieldError{Field: "quantity", Reason: "must be between 1 and 1000"}
	}
	return Quantity(raw), nil
}

type StockQuery struct {
	Sku      Sku
	Quantity Quantity
}

func NewStockQuery(rawSku string, rawQuantity int) (StockQuery, error) {
	sku, skuErr := NewSku(rawSku)
	quantity, quantityErr := NewQuantity(rawQuantity)
	if err := errors.Join(skuErr, quantityErr); err != nil {
		return StockQuery{}, err
	}
	return StockQuery{Sku: sku, Quantity: quantity}, nil
}
```

## A decision that takes the time and the id as parameters

`internal/orders/hold.go`

```go
package orders

import "time"

const HoldDuration = 15 * time.Minute

type Hold struct {
	ID        string
	Query     StockQuery
	ExpiresAt time.Time
}

func NewHold(query StockQuery, id string, now time.Time) Hold {
	return Hold{ID: id, Query: query, ExpiresAt: now.Add(HoldDuration)}
}
```

## The one error mapper

`internal/httpapi/problem.go`

```go
package httpapi

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"log/slog"
	"net/http"

	"go.opentelemetry.io/otel/trace"

	"example.com/orders/internal/auth"
	"example.com/orders/internal/inventory"
	"example.com/orders/internal/orders"
)

const problemTypeBase = "https://api.example.com/problems/"

var (
	ErrNotImplemented   = errors.New("not implemented")
	ErrBadRequest       = errors.New("bad request")
	ErrRouteNotFound    = errors.New("route not found")
	ErrMethodNotAllowed = errors.New("method not allowed")
	ErrNotReady         = errors.New("not ready")
)

type Problem struct {
	Type     string              `json:"type"`
	Title    string              `json:"title"`
	Status   int                 `json:"status"`
	Detail   string              `json:"detail,omitempty"`
	Instance string              `json:"instance,omitempty"`
	TraceID  string              `json:"traceId,omitempty"`
	Errors   map[string][]string `json:"errors,omitempty"`
}

type ErrorMapper struct {
	log *slog.Logger
}

func NewErrorMapper(log *slog.Logger) *ErrorMapper {
	return &ErrorMapper{log: log}
}

func (m *ErrorMapper) Request(w http.ResponseWriter, r *http.Request, err error) {
	m.Write(w, r, fmt.Errorf("%w: %w", ErrBadRequest, err))
}

func (m *ErrorMapper) Write(w http.ResponseWriter, r *http.Request, err error) {
	problem := m.problemFor(r.Context(), err)
	problem.Instance = r.URL.Path
	if spanContext := trace.SpanContextFromContext(r.Context()); spanContext.HasTraceID() {
		problem.TraceID = spanContext.TraceID().String()
	}
	if problem.Status == http.StatusUnauthorized {
		w.Header().Set("WWW-Authenticate", "Bearer")
	}
	w.Header().Set("Content-Type", "application/problem+json")
	w.WriteHeader(problem.Status)
	if encodeErr := json.NewEncoder(w).Encode(problem); encodeErr != nil {
		m.log.ErrorContext(r.Context(), "write problem", "error", encodeErr)
	}
}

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

func newProblem(status int, slug, title, detail string) Problem {
	return Problem{Type: problemTypeBase + slug, Title: title, Status: status, Detail: detail}
}

func fieldErrors(err error) map[string][]string {
	fields := map[string][]string{}
	for _, field := range collectFieldErrors(err) {
		fields[field.Field] = append(fields[field.Field], field.Reason)
	}
	return fields
}

func collectFieldErrors(err error) []orders.FieldError {
	switch wrapped := err.(type) { //nolint:errorlint // the walk collects every FieldError of a joined error; errors.As stops at the first
	case nil:
		return nil
	case orders.FieldError:
		return []orders.FieldError{wrapped}
	case interface{ Unwrap() []error }:
		var found []orders.FieldError
		for _, child := range wrapped.Unwrap() {
			found = append(found, collectFieldErrors(child)...)
		}
		return found
	case interface{ Unwrap() error }:
		return collectFieldErrors(wrapped.Unwrap())
	default:
		return nil
	}
}
```

## The handlers and the stub

`internal/httpapi/server.go`

```go
package httpapi

import (
	"context"
	"fmt"
	"net/http"

	"example.com/orders/api"
	"example.com/orders/internal/auth"
	"example.com/orders/internal/orders"
)

type StockChecker interface {
	Available(ctx context.Context, sku orders.Sku) (int, error)
}

type Server struct {
	stock StockChecker
}

func NewServer(stock StockChecker) *Server {
	return &Server{stock: stock}
}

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

func (s *Server) GetOrder(context.Context, api.GetOrderRequestObject) (api.GetOrderResponseObject, error) {
	return nil, notImplemented("B3")
}

func notImplemented(task string) error {
	return fmt.Errorf("task %s: %w", task, ErrNotImplemented)
}

func requiredPermissions() map[string]auth.Permission {
	return map[string]auth.Permission{
		"CheckAvailability": auth.ReadStock,
		"GetOrder":          auth.ReadOrders,
	}
}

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

## The router and its middleware

`internal/httpapi/router.go`

```go
package httpapi

import (
	"context"
	"fmt"
	"log/slog"
	"net/http"
	"runtime/debug"

	"github.com/go-chi/chi/v5"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/trace"

	"example.com/orders/api"
	"example.com/orders/internal/auth"
)

type Dependencies struct {
	Stock        StockChecker
	Auth         auth.Config
	Ready        func(context.Context) error
	Logger       *slog.Logger
	Tracer       trace.TracerProvider
	Meter        metric.MeterProvider
	MaxBodyBytes int64
}

func NewHandler(deps Dependencies) (http.Handler, error) {
	mapper := NewErrorMapper(deps.Logger)
	authenticate, err := auth.Middleware(deps.Auth, mapper.Write)
	if err != nil {
		return nil, fmt.Errorf("build authentication: %w", err)
	}
	strict := api.NewStrictHandlerWithOptions(
		NewServer(deps.Stock),
		[]api.StrictMiddlewareFunc{requirePermissions(requiredPermissions())},
		api.StrictHTTPServerOptions{
			RequestErrorHandlerFunc:  mapper.Request,
			ResponseErrorHandlerFunc: mapper.Write,
		},
	)

	router := chi.NewRouter()
	router.Use(otelhttp.RouteMiddleware, Recoverer(mapper))
	router.NotFound(func(w http.ResponseWriter, r *http.Request) { mapper.Write(w, r, ErrRouteNotFound) })
	router.MethodNotAllowed(func(w http.ResponseWriter, r *http.Request) { mapper.Write(w, r, ErrMethodNotAllowed) })
	router.Get("/health/live", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusNoContent) })
	router.Get("/health/ready", func(w http.ResponseWriter, r *http.Request) {
		if err := deps.Ready(r.Context()); err != nil {
			mapper.Write(w, r, fmt.Errorf("%w: %w", ErrNotReady, err))
			return
		}
		w.WriteHeader(http.StatusNoContent)
	})
	router.Group(func(protected chi.Router) {
		protected.Use(authenticate, MaxBody(deps.MaxBodyBytes))
		api.HandlerWithOptions(strict, api.ChiServerOptions{BaseRouter: protected, ErrorHandlerFunc: mapper.Request})
	})
	return otelhttp.NewHandler(router, "server",
		otelhttp.WithTracerProvider(deps.Tracer),
		otelhttp.WithMeterProvider(deps.Meter),
		otelhttp.WithRouteTracking(),
		otelhttp.WithFilter(notAHealthProbe),
	), nil
}

func notAHealthProbe(r *http.Request) bool {
	return r.URL.Path != "/health/live" && r.URL.Path != "/health/ready"
}

func MaxBody(limit int64) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			r.Body = http.MaxBytesReader(w, r.Body, limit)
			next.ServeHTTP(w, r)
		})
	}
}

func Recoverer(mapper *ErrorMapper) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			defer func() {
				recovered := recover()
				if recovered == nil {
					return
				}
				if recovered == http.ErrAbortHandler { //nolint:errorlint // a handler aborts by panicking with this exact value, never a wrapped one
					panic(recovered)
				}
				mapper.Write(w, r, fmt.Errorf("panic: %v\n%s", recovered, debug.Stack()))
			}()
			next.ServeHTTP(w, r)
		})
	}
}
```

## Token validation and permissions

`internal/auth/auth.go`

```go
package auth

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"slices"
	"strings"

	jwtmiddleware "github.com/auth0/go-jwt-middleware/v3"
	"github.com/auth0/go-jwt-middleware/v3/validator"
)

var (
	ErrUnauthorized = errors.New("unauthorized")
	ErrForbidden    = errors.New("forbidden")
)

type Permission string

const (
	ReadStock  Permission = "read:stock"
	ReadOrders Permission = "read:orders"
)

type Config struct {
	KeyFunc  func(context.Context) (any, error)
	Issuer   string
	Audience string
}

type claims struct {
	Scope string `json:"scope"`
}

func (*claims) Validate(context.Context) error {
	return nil
}

func Middleware(cfg Config, onError func(http.ResponseWriter, *http.Request, error)) (func(http.Handler) http.Handler, error) {
	tokenValidator, err := validator.New(
		validator.WithKeyFunc(cfg.KeyFunc),
		validator.WithAlgorithm(validator.RS256),
		validator.WithIssuer(cfg.Issuer),
		validator.WithAudience(cfg.Audience),
		validator.WithCustomClaims(func() *claims { return &claims{} }),
	)
	if err != nil {
		return nil, fmt.Errorf("build token validator: %w", err)
	}
	middleware, err := jwtmiddleware.New(
		jwtmiddleware.WithValidator(tokenValidator),
		jwtmiddleware.WithErrorHandler(func(w http.ResponseWriter, r *http.Request, err error) {
			onError(w, r, fmt.Errorf("%w: %w", ErrUnauthorized, err))
		}),
	)
	if err != nil {
		return nil, fmt.Errorf("build jwt middleware: %w", err)
	}
	return middleware.CheckJWT, nil
}

func Has(ctx context.Context, permission Permission) bool {
	validated, err := jwtmiddleware.GetClaims[*validator.ValidatedClaims](ctx)
	if err != nil {
		return false
	}
	custom, ok := validated.CustomClaims.(*claims)
	return ok && slices.Contains(strings.Fields(custom.Scope), string(permission))
}
```

## One outbound client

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

	"github.com/cenkalti/backoff/v5"

	"example.com/orders/internal/orders"
)

var ErrUnavailable = errors.New("inventory unavailable")

const (
	maxAttempts   = 3
	maxBodyBytes  = 1 << 20
	stockPathRoot = "/stock/"
)

type Client struct {
	http          *http.Client
	baseURL       string
	retryInterval time.Duration
}

func NewClient(httpClient *http.Client, baseURL string, retryInterval time.Duration) *Client {
	return &Client{http: httpClient, baseURL: baseURL, retryInterval: retryInterval}
}

func (c *Client) Available(ctx context.Context, sku orders.Sku) (int, error) {
	policy := backoff.NewExponentialBackOff()
	policy.InitialInterval = c.retryInterval
	return backoff.Retry(ctx, func() (int, error) {
		return c.fetch(ctx, sku)
	}, backoff.WithBackOff(policy), backoff.WithMaxTries(maxAttempts))
}

func (c *Client) fetch(ctx context.Context, sku orders.Sku) (int, error) {
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, c.baseURL+stockPathRoot+url.PathEscape(string(sku)), nil)
	if err != nil {
		return 0, backoff.Permanent(fmt.Errorf("build stock request: %w", err))
	}
	response, err := c.http.Do(request)
	if err != nil {
		return 0, fmt.Errorf("get stock of %s: %w: %w", sku, ErrUnavailable, err)
	}
	defer func() { _ = response.Body.Close() }()

	if response.StatusCode >= http.StatusInternalServerError {
		return 0, fmt.Errorf("get stock of %s: status %d: %w", sku, response.StatusCode, ErrUnavailable)
	}
	if response.StatusCode != http.StatusOK {
		return 0, backoff.Permanent(fmt.Errorf("get stock of %s: status %d: %w", sku, response.StatusCode, ErrUnavailable))
	}
	var stock struct {
		Available int `json:"available"`
	}
	if err := json.NewDecoder(io.LimitReader(response.Body, maxBodyBytes)).Decode(&stock); err != nil {
		return 0, backoff.Permanent(fmt.Errorf("decode stock of %s: %w: %w", sku, ErrUnavailable, err))
	}
	return stock.Available, nil
}
```

## The token issuer the tests sign with

`internal/httpapi/token_test.go`

```go
package httpapi_test

import (
	"context"
	"crypto"
	"crypto/rand"
	"crypto/rsa"
	"crypto/sha256"
	"encoding/base64"
	"encoding/json"
	"strings"
	"testing"
	"time"

	"github.com/stretchr/testify/require"
)

const (
	testIssuer   = "https://tenant.example.com/"
	testAudience = "orders-api"
)

type tokenIssuer struct {
	key *rsa.PrivateKey
}

func newTokenIssuer(t *testing.T) tokenIssuer {
	t.Helper()
	key, err := rsa.GenerateKey(rand.Reader, 2048)
	require.NoError(t, err)
	return tokenIssuer{key: key}
}

func (i tokenIssuer) KeyFunc(context.Context) (any, error) {
	return &i.key.PublicKey, nil
}

func (i tokenIssuer) Token(t *testing.T, permissions ...string) string {
	t.Helper()
	header := encodeSegment(t, map[string]any{"alg": "RS256", "typ": "JWT"})
	payload := encodeSegment(t, map[string]any{
		"iss":   testIssuer,
		"aud":   testAudience,
		"sub":   "user-1",
		"iat":   time.Now().Add(-time.Minute).Unix(),
		"exp":   time.Now().Add(time.Hour).Unix(),
		"scope": strings.Join(permissions, " "),
	})
	signingInput := header + "." + payload
	digest := sha256.Sum256([]byte(signingInput))
	signature, err := rsa.SignPKCS1v15(rand.Reader, i.key, crypto.SHA256, digest[:])
	require.NoError(t, err)
	return signingInput + "." + base64.RawURLEncoding.EncodeToString(signature)
}

func encodeSegment(t *testing.T, value map[string]any) string {
	t.Helper()
	raw, err := json.Marshal(value)
	require.NoError(t, err)
	return base64.RawURLEncoding.EncodeToString(raw)
}
```

## The proof tests

`internal/httpapi/router_test.go`

```go
package httpapi_test

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"
	"go.opentelemetry.io/otel/metric/noop"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
	"go.opentelemetry.io/otel/sdk/trace/tracetest"
	"go.opentelemetry.io/otel/trace"

	"example.com/orders/internal/auth"
	"example.com/orders/internal/httpapi"
	"example.com/orders/internal/inventory"
	"example.com/orders/internal/orders"
)

type stockFunc func(ctx context.Context, sku orders.Sku) (int, error)

func (f stockFunc) Available(ctx context.Context, sku orders.Sku) (int, error) {
	return f(ctx, sku)
}

type harness struct {
	handler http.Handler
	issuer  tokenIssuer
	logs    *strings.Builder
	spans   *tracetest.SpanRecorder
}

func newHarness(t *testing.T, stock stockFunc, maxBody int64) harness {
	t.Helper()
	issuer := newTokenIssuer(t)
	logs := &strings.Builder{}
	spans := tracetest.NewSpanRecorder()
	handler, err := httpapi.NewHandler(httpapi.Dependencies{
		Stock:        stock,
		Auth:         auth.Config{KeyFunc: issuer.KeyFunc, Issuer: testIssuer, Audience: testAudience},
		Ready:        func(context.Context) error { return nil },
		Logger:       slog.New(slog.NewJSONHandler(logs, nil)),
		Tracer:       sdktrace.NewTracerProvider(sdktrace.WithSpanProcessor(spans)),
		Meter:        noop.NewMeterProvider(),
		MaxBodyBytes: maxBody,
	})
	require.NoError(t, err)
	return harness{handler: handler, issuer: issuer, logs: logs, spans: spans}
}

func (h harness) do(t *testing.T, method, path, body, token string) *httptest.ResponseRecorder {
	t.Helper()
	request := httptest.NewRequestWithContext(t.Context(), method, path, strings.NewReader(body))
	request.Header.Set("Content-Type", "application/json")
	if token != "" {
		request.Header.Set("Authorization", "Bearer "+token)
	}
	recorder := httptest.NewRecorder()
	h.handler.ServeHTTP(recorder, request)
	return recorder
}

func (harness) problem(t *testing.T, recorder *httptest.ResponseRecorder) httpapi.Problem {
	t.Helper()
	var problem httpapi.Problem
	require.NoError(t, json.Unmarshal(recorder.Body.Bytes(), &problem), "body: %s", recorder.Body.String())
	return problem
}

func stockOf(available int) stockFunc {
	return func(context.Context, orders.Sku) (int, error) { return available, nil }
}

func failingStock(err error) stockFunc {
	return func(context.Context, orders.Sku) (int, error) { return 0, err }
}

func TestStubbedOperation(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	response := h.do(t, http.MethodGet, "/orders/abc", "", h.issuer.Token(t, "read:orders"))

	problem := h.problem(t, response)
	assert.Equal(t, http.StatusNotImplemented, response.Code)
	assert.Equal(t, "application/problem+json", response.Header().Get("Content-Type"))
	assert.Equal(t, "https://api.example.com/problems/not-implemented", problem.Type)
	assert.Equal(t, "task B3: not implemented", problem.Detail)
}

func TestUnmappedErrorIsAnInternalErrorWithoutDetail(t *testing.T) {
	h := newHarness(t, failingStock(errors.New("pq: password authentication failed for user app")), 1024)

	response := h.do(t, http.MethodPost, "/availability", `{"sku":"ABC-1","quantity":2}`, h.issuer.Token(t, "read:stock"))

	problem := h.problem(t, response)
	assert.Equal(t, http.StatusInternalServerError, response.Code)
	assert.Equal(t, "https://api.example.com/problems/internal-error", problem.Type)
	assert.Empty(t, problem.Detail)
	assert.NotContains(t, response.Body.String(), "password")
	assert.Contains(t, h.logs.String(), "password authentication failed")
}

func TestPanicIsAnInternalError(t *testing.T) {
	h := newHarness(t, func(context.Context, orders.Sku) (int, error) { panic("boom") }, 1024)

	response := h.do(t, http.MethodPost, "/availability", `{"sku":"ABC-1","quantity":2}`, h.issuer.Token(t, "read:stock"))

	assert.Equal(t, http.StatusInternalServerError, response.Code)
	assert.Equal(t, "application/problem+json", response.Header().Get("Content-Type"))
}

func TestUnknownBodyFieldsAreIgnored(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	response := h.do(t, http.MethodPost, "/availability", `{"sku":"ABC-1","quantity":2,"extra":true}`, h.issuer.Token(t, "read:stock"))

	assert.Equal(t, http.StatusOK, response.Code)
}

func TestAvailability(t *testing.T) {
	cases := []struct {
		name      string
		available int
		want      string
	}{
		{"stock covers the quantity", 5, `"available":true`},
		{"stock is short", 1, `"available":false`},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			h := newHarness(t, stockOf(tc.available), 1024)

			response := h.do(t, http.MethodPost, "/availability", `{"sku":"ABC-1","quantity":2}`, h.issuer.Token(t, "read:stock"))

			assert.Equal(t, http.StatusOK, response.Code)
			assert.Contains(t, response.Body.String(), tc.want)
		})
	}
}

func TestEveryInvalidFieldIsReportedInOneProblem(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	response := h.do(t, http.MethodPost, "/availability", `{"sku":"x","quantity":0}`, h.issuer.Token(t, "read:stock"))

	problem := h.problem(t, response)
	assert.Equal(t, http.StatusBadRequest, response.Code)
	assert.Equal(t, "https://api.example.com/problems/validation-failed", problem.Type)
	assert.Equal(t, map[string][]string{
		"sku":      {"must be 3 to 32 characters"},
		"quantity": {"must be between 1 and 1000"},
	}, problem.Errors)
}

func TestRejectedRequests(t *testing.T) {
	cases := []struct {
		name   string
		method string
		path   string
		body   string
		token  string
		status int
		slug   string
	}{
		{"no token", http.MethodPost, "/availability", `{}`, "", http.StatusUnauthorized, "unauthorized"},
		{"garbage token", http.MethodPost, "/availability", `{}`, "not.a.jwt", http.StatusUnauthorized, "unauthorized"},
		{"unknown route", http.MethodGet, "/nowhere", "", "", http.StatusNotFound, "not-found"},
		{"wrong method", http.MethodDelete, "/health/live", "", "", http.StatusMethodNotAllowed, "method-not-allowed"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			h := newHarness(t, stockOf(5), 1024)

			response := h.do(t, tc.method, tc.path, tc.body, tc.token)

			problem := h.problem(t, response)
			assert.Equal(t, tc.status, response.Code)
			assert.Equal(t, "https://api.example.com/problems/"+tc.slug, problem.Type)
			assert.Equal(t, "application/problem+json", response.Header().Get("Content-Type"))
		})
	}
}

func TestRejectedRequestsWithAValidToken(t *testing.T) {
	cases := []struct {
		name       string
		body       string
		permission string
		status     int
		slug       string
	}{
		{"token without the permission", `{"sku":"ABC-1","quantity":1}`, "read:orders", http.StatusForbidden, "forbidden"},
		{"malformed json", `{"sku":`, "read:stock", http.StatusBadRequest, "malformed-request"},
		{"body over the limit", `{"sku":"` + strings.Repeat("a", 2048) + `","quantity":1}`, "read:stock", http.StatusRequestEntityTooLarge, "payload-too-large"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			h := newHarness(t, stockOf(5), 1024)

			response := h.do(t, http.MethodPost, "/availability", tc.body, h.issuer.Token(t, tc.permission))

			problem := h.problem(t, response)
			assert.Equal(t, tc.status, response.Code)
			assert.Equal(t, "https://api.example.com/problems/"+tc.slug, problem.Type)
			assert.Equal(t, "application/problem+json", response.Header().Get("Content-Type"))
		})
	}
}

func TestDependencyFailures(t *testing.T) {
	cases := []struct {
		name   string
		err    error
		status int
		slug   string
	}{
		{"dependency failed", fmt.Errorf("get stock: %w", inventory.ErrUnavailable), http.StatusBadGateway, "upstream-failed"},
		{"dependency timed out", fmt.Errorf("get stock: %w: %w", inventory.ErrUnavailable, context.DeadlineExceeded), http.StatusGatewayTimeout, "upstream-timeout"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			h := newHarness(t, failingStock(tc.err), 1024)

			response := h.do(t, http.MethodPost, "/availability", `{"sku":"ABC-1","quantity":2}`, h.issuer.Token(t, "read:stock"))

			problem := h.problem(t, response)
			assert.Equal(t, tc.status, response.Code)
			assert.Equal(t, "https://api.example.com/problems/"+tc.slug, problem.Type)
			assert.Empty(t, problem.Detail)
		})
	}
}

func TestProblemCarriesTheTraceId(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)
	traceID := trace.TraceID{1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16}
	spanContext := trace.NewSpanContext(trace.SpanContextConfig{TraceID: traceID, SpanID: trace.SpanID{1, 2, 3, 4, 5, 6, 7, 8}, TraceFlags: trace.FlagsSampled})
	request := httptest.NewRequestWithContext(trace.ContextWithSpanContext(t.Context(), spanContext), http.MethodGet, "/nowhere", http.NoBody)
	recorder := httptest.NewRecorder()

	h.handler.ServeHTTP(recorder, request)

	assert.Equal(t, traceID.String(), h.problem(t, recorder).TraceID)
}

func TestServerSpanIsNamedForTheRoutePattern(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	h.do(t, http.MethodGet, "/orders/abc", "", h.issuer.Token(t, "read:orders"))

	ended := h.spans.Ended()
	require.Len(t, ended, 1)
	assert.Equal(t, "GET /orders/{id}", ended[0].Name())
}

func TestHealthProbesAreNotTraced(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	h.do(t, http.MethodGet, "/health/live", "", "")
	h.do(t, http.MethodGet, "/health/ready", "", "")

	assert.Empty(t, h.spans.Ended())
}

func TestHealth(t *testing.T) {
	h := newHarness(t, stockOf(5), 1024)

	live := h.do(t, http.MethodGet, "/health/live", "", "")
	ready := h.do(t, http.MethodGet, "/health/ready", "", "")

	assert.Equal(t, http.StatusNoContent, live.Code)
	assert.Equal(t, http.StatusNoContent, ready.Code)
	_, err := io.ReadAll(live.Body)
	require.NoError(t, err)
}
```
