# Go persistence module — the whole files

Compiled and tested on `golang:1.27` (go1.27.5) against `postgres:18` (18.7) on 2026-12-17. Module path `example.com/orders`; change it, the package names and the sample `orders` table to the project's. Generated files (`internal/orders/internal/ordersdb`) are not copied here: run `sqlc generate`. The test doctrine is `unit-testing`; money columns are `money`.

Contents:

- The set-up
- The migrations
- The sqlc config and queries
- The pool and the migration runner
- The store
- Plugging the pool into the composition root
- The integration lane: the fixture
- The integration lane: the tests
- The commands that proved it

## The set-up

Versions read 2026-12-17. `go get` never raised the `go` line (it stayed `go 1.27`); `go mod tidy -diff` is clean.

```
go mod init example.com/orders
go get github.com/jackc/pgx/v5@v5.13.0 github.com/pressly/goose/v3@v3.30.2 github.com/exaring/otelpgx@v0.14.0 github.com/cenkalti/backoff/v5@v5.0.3
go get -tool github.com/sqlc-dev/sqlc/cmd/sqlc@v1.31.1
go get github.com/stretchr/testify@v1.12.1 github.com/testcontainers/testcontainers-go@v0.45.0 github.com/testcontainers/testcontainers-go/modules/postgres@v0.45.0
go tool sqlc generate && go tool sqlc diff
go mod tidy
```

Needs: pgx 1.25, goose 1.26, testcontainers-go 1.26 (toolchain go1.26.10), otelpgx 1.25, backoff 1.23. A project on a `go 1.26` line pins nothing older, but these files need `go 1.27`: ids are the standard library's `uuid`, and on 1.26 they are `github.com/google/uuid`, with the `import` in the `sqlc.yaml` override changed to match. `sqlc/sqlc:1.31.1` (Docker) produced byte-identical output to `go tool sqlc` here.

## The migrations

Zero-padded: sqlc reads the directory in lexicographic order, goose in numeric order, and `1_`, `10_`, `2_` would disagree. `embed.go` sits beside the SQL so the `//go:embed` pattern needs no `..`; sqlc and the goose image ignore a `.go` file.

`migrations/00001_create_orders.sql`

```sql
-- +goose Up
CREATE TYPE order_status AS ENUM ('placed', 'paid', 'cancelled');

CREATE TABLE orders (
    id         uuid         PRIMARY KEY,
    tenant_id  text         NOT NULL,
    reference  text         NOT NULL,
    status     order_status NOT NULL,
    note       text,
    version    integer      NOT NULL DEFAULT 0,
    created_at timestamptz  NOT NULL,
    CONSTRAINT orders_reference_key UNIQUE (tenant_id, reference)
);

CREATE INDEX orders_tenant_created_idx ON orders (tenant_id, created_at DESC, id DESC);

CREATE TABLE outbox (
    id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    topic        text        NOT NULL,
    payload      jsonb       NOT NULL,
    created_at   timestamptz NOT NULL,
    published_at timestamptz
);

-- +goose Down
DROP TABLE outbox;
DROP TABLE orders;
DROP TYPE order_status;
```

`migrations/00002_orders_row_level_security.sql`

```sql
-- +goose Up
ALTER TABLE orders ENABLE ROW LEVEL SECURITY;
ALTER TABLE orders FORCE ROW LEVEL SECURITY;

CREATE POLICY orders_tenant_isolation ON orders
    USING (tenant_id = current_setting('app.tenant_id', true))
    WITH CHECK (tenant_id = current_setting('app.tenant_id', true));

-- +goose Down
DROP POLICY orders_tenant_isolation ON orders;
ALTER TABLE orders NO FORCE ROW LEVEL SECURITY;
ALTER TABLE orders DISABLE ROW LEVEL SECURITY;
```

`migrations/embed.go`

```go
package migrations

import "embed"

//go:embed *.sql
var FS embed.FS
```

## The sqlc config and queries

One `sql:` block per module, each with its own `queries` folder and `out` package under `internal/<module>/internal/`. The generated package is `ordersdb` (`models.go`, `db.go`, `orders.sql.go`, `batch.go`, `copyfrom.go`); it is never edited and `sqlc diff` proves it current.

`sqlc.yaml`

```yaml
version: "2"
sql:
  - engine: postgresql
    schema: migrations
    queries: internal/orders/queries
    gen:
      go:
        package: ordersdb
        out: internal/orders/internal/ordersdb
        sql_package: pgx/v5
        emit_pointers_for_null_types: true
        overrides:
          - db_type: uuid
            go_type:
              import: uuid
              type: UUID
          - db_type: timestamptz
            go_type: time.Time
          - db_type: pg_catalog.timestamptz    # a column written `timestamp with time zone`
            go_type: time.Time
```

`internal/orders/queries/orders.sql`

```sql
-- name: SetTenant :exec
SELECT set_config('app.tenant_id', @tenant_id::text, true);

-- name: InsertOrder :one
INSERT INTO orders (id, tenant_id, reference, status, note, created_at)
VALUES (@id, @tenant_id, @reference, @status, @note, @created_at)
RETURNING *;

-- name: GetOrder :one
SELECT * FROM orders WHERE id = @id;

-- name: GetOrdersByID :many
SELECT * FROM orders
WHERE id = ANY(@ids::uuid[])
ORDER BY created_at DESC, id DESC;

-- name: GetOrderByReference :batchone
SELECT * FROM orders WHERE reference = @reference;

-- name: ChangeOrderStatus :execrows
UPDATE orders SET status = @status, version = version + 1
WHERE id = @id AND version = @version;

-- name: ListOrders :many
SELECT * FROM orders
WHERE status = ANY(@statuses::order_status[])
  AND (created_at, id) < (@after_created_at::timestamptz, @after_id::uuid)
ORDER BY created_at DESC, id DESC
LIMIT @page_size;

-- name: InsertOutbox :exec
INSERT INTO outbox (topic, payload, created_at) VALUES (@topic, @payload, @created_at);

-- name: InsertOutboxCopy :copyfrom
INSERT INTO outbox (topic, payload, created_at) VALUES (@topic, @payload, @created_at);

-- name: InsertOrdersUnnest :execrows
INSERT INTO orders (id, tenant_id, reference, status, created_at)
SELECT unnest(@ids::uuid[]), @tenant_id::text, unnest(@order_references::text[]), 'placed', @created_at::timestamptz
ON CONFLICT ON CONSTRAINT orders_reference_key DO NOTHING;
```

## The pool and the migration runner

`internal/postgres/pool.go`

```go
package postgres

import (
	"context"
	"fmt"
	"strconv"
	"time"

	"github.com/exaring/otelpgx"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

type Config struct {
	URL              string
	MaxConns         int32
	StatementTimeout time.Duration
	Types            []string
}

func NewPool(ctx context.Context, cfg Config) (*pgxpool.Pool, error) {
	poolConfig, err := pgxpool.ParseConfig(cfg.URL)
	if err != nil {
		return nil, fmt.Errorf("parse database url: %w", err)
	}
	poolConfig.MaxConns = cfg.MaxConns
	poolConfig.ConnConfig.RuntimeParams["statement_timeout"] = strconv.FormatInt(cfg.StatementTimeout.Milliseconds(), 10)
	poolConfig.ConnConfig.Tracer = otelpgx.NewTracer()
	poolConfig.AfterConnect = func(ctx context.Context, conn *pgx.Conn) error {
		return registerTypes(ctx, conn, cfg.Types)
	}
	poolConfig.PrepareConn = func(_ context.Context, conn *pgx.Conn) (bool, error) {
		return onPrimary(conn), nil
	}

	pool, err := pgxpool.NewWithConfig(ctx, poolConfig)
	if err != nil {
		return nil, fmt.Errorf("open pool: %w", err)
	}
	if err := pool.Ping(ctx); err != nil {
		pool.Close()
		return nil, fmt.Errorf("reach database: %w", err)
	}
	return pool, nil
}

func onPrimary(conn *pgx.Conn) bool {
	return conn.PgConn().ParameterStatus("in_hot_standby") != "on"
}

func registerTypes(ctx context.Context, conn *pgx.Conn, names []string) error {
	for _, name := range names {
		for _, typeName := range []string{name, "_" + name} {
			loaded, err := conn.LoadType(ctx, typeName)
			if err != nil {
				return fmt.Errorf("load type %s: %w", typeName, err)
			}
			conn.TypeMap().RegisterType(loaded)
		}
	}
	return nil
}
```

`internal/postgres/migrate.go`

```go
package postgres

import (
	"context"
	"errors"
	"fmt"
	"io/fs"

	"github.com/jackc/pgx/v5/pgxpool"
	"github.com/jackc/pgx/v5/stdlib"
	"github.com/pressly/goose/v3"
)

func Migrate(ctx context.Context, pool *pgxpool.Pool, migrations fs.FS) (err error) {
	db := stdlib.OpenDBFromPool(pool)
	defer func() { err = errors.Join(err, db.Close()) }()

	provider, err := goose.NewProvider(goose.DialectPostgres, db, migrations)
	if err != nil {
		return fmt.Errorf("build migration provider: %w", err)
	}
	if _, err := provider.Up(ctx); err != nil {
		return fmt.Errorf("apply migrations: %w", err)
	}
	return nil
}
```

## The store

In the service skeleton (`patterns-apply`) `ErrNotFound` already exists in `internal/orders/orders.go`, which the error mapper uses: keep that one and delete the store's copy. The store, the domain types and the service are one flat package.

`internal/orders/store.go`

```go
package orders

import (
	"context"
	"errors"
	"fmt"
	"time"
	"uuid"

	"github.com/cenkalti/backoff/v5"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgconn"
	"github.com/jackc/pgx/v5/pgxpool"

	"example.com/orders/internal/orders/internal/ordersdb"
)

var (
	ErrNotFound           = errors.New("order not found")
	ErrDuplicateReference = errors.New("order reference already used")
	ErrVersionConflict    = errors.New("order was changed by someone else")
)

const (
	uniqueViolation      = "23505"
	serializationFailure = "40001"
	deadlockDetected     = "40P01"
	referenceConstraint  = "orders_reference_key"
)

type TenantID string

type Status string

const (
	StatusPlaced    Status = "placed"
	StatusPaid      Status = "paid"
	StatusCancelled Status = "cancelled"
)

type Order struct {
	ID        uuid.UUID
	Reference string
	Status    Status
	Note      *string
	Version   int32
	CreatedAt time.Time
}

type NewOrder struct {
	ID        uuid.UUID
	Reference string
	Note      *string
	CreatedAt time.Time
}

type Tx struct {
	*ordersdb.Queries
	db ordersdb.DBTX
}

type Store struct {
	pool *pgxpool.Pool
}

func NewStore(pool *pgxpool.Pool) *Store {
	return &Store{pool: pool}
}

// InTx runs fn in one transaction with the tenant setting in force: it commits when fn returns nil and rolls back
// on an error. fn sees the driver's errors; the error InTx returns is mapped.
func (s *Store) InTx(ctx context.Context, tenant TenantID, fn func(Tx) error) error {
	return mapError(s.run(ctx, tenant, pgx.TxOptions{}, fn))
}

// InTxRetrying is InTx at the given isolation level, run again on a serialization failure or a deadlock, three
// tries at most. fn must have no effect outside the database and must read what it decides on inside the transaction.
func (s *Store) InTxRetrying(ctx context.Context, tenant TenantID, level pgx.TxIsoLevel, fn func(Tx) error) error {
	policy := backoff.NewExponentialBackOff()
	policy.InitialInterval = 20 * time.Millisecond
	_, err := backoff.Retry(ctx, func() (struct{}, error) {
		err := s.run(ctx, tenant, pgx.TxOptions{IsoLevel: level}, fn)
		if err != nil && !retryable(err) {
			return struct{}{}, backoff.Permanent(err)
		}
		return struct{}{}, err
	}, backoff.WithBackOff(policy), backoff.WithMaxTries(3))
	return mapError(err)
}

func (s *Store) run(ctx context.Context, tenant TenantID, options pgx.TxOptions, fn func(Tx) error) error {
	return pgx.BeginTxFunc(ctx, s.pool, options, func(tx pgx.Tx) error {
		queries := ordersdb.New(tx)
		if err := queries.SetTenant(ctx, string(tenant)); err != nil {
			return fmt.Errorf("set tenant: %w", err)
		}
		return fn(Tx{Queries: queries, db: tx})
	})
}

func retryable(err error) bool {
	pgErr, ok := errors.AsType[*pgconn.PgError](err)
	return ok && (pgErr.Code == serializationFailure || pgErr.Code == deadlockDetected)
}

func mapError(err error) error {
	if errors.Is(err, pgx.ErrNoRows) {
		return ErrNotFound
	}
	if pgErr, ok := errors.AsType[*pgconn.PgError](err); ok && pgErr.Code == uniqueViolation && pgErr.ConstraintName == referenceConstraint {
		return ErrDuplicateReference
	}
	return err
}

func (s *Store) Place(ctx context.Context, tenant TenantID, order NewOrder) (Order, error) {
	var placed Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		row, err := tx.InsertOrder(ctx, ordersdb.InsertOrderParams{
			ID:        order.ID,
			TenantID:  string(tenant),
			Reference: order.Reference,
			Status:    ordersdb.OrderStatusPlaced,
			Note:      order.Note,
			CreatedAt: order.CreatedAt,
		})
		if err != nil {
			return err
		}
		placed = toOrder(row)
		return nil
	})
	if err != nil {
		return Order{}, fmt.Errorf("place order %s: %w", order.Reference, err)
	}
	return placed, nil
}

func (s *Store) Get(ctx context.Context, tenant TenantID, id uuid.UUID) (Order, error) {
	var found Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		row, err := tx.GetOrder(ctx, id)
		if err != nil {
			return err
		}
		found = toOrder(row)
		return nil
	})
	if err != nil {
		return Order{}, fmt.Errorf("get order %s: %w", id, err)
	}
	return found, nil
}

func (s *Store) ChangeStatus(ctx context.Context, tenant TenantID, id uuid.UUID, version int32, status Status) error {
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		changed, err := tx.ChangeOrderStatus(ctx, ordersdb.ChangeOrderStatusParams{
			ID:      id,
			Version: version,
			Status:  ordersdb.OrderStatus(status),
		})
		if err != nil {
			return err
		}
		if changed == 0 {
			return ErrVersionConflict
		}
		return nil
	})
	if err != nil {
		return fmt.Errorf("change status of order %s: %w", id, err)
	}
	return nil
}

func toOrder(row ordersdb.Order) Order {
	return Order{
		ID:        row.ID,
		Reference: row.Reference,
		Status:    Status(row.Status),
		Note:      row.Note,
		Version:   row.Version,
		CreatedAt: row.CreatedAt.UTC(),
	}
}
```

`internal/orders/reads.go`

```go
package orders

import (
	"context"
	"fmt"
	"time"
	"uuid"

	"github.com/jackc/pgx/v5"

	"example.com/orders/internal/orders/internal/ordersdb"
)

type Cursor struct {
	CreatedAt time.Time
	ID        uuid.UUID
}

// FirstPage is the cursor beyond the newest row: a keyset query needs a bound, never an absent one.
func FirstPage() Cursor {
	return Cursor{CreatedAt: time.Date(9999, time.December, 31, 0, 0, 0, 0, time.UTC), ID: uuid.Max()}
}

func (o Order) Cursor() Cursor {
	return Cursor{CreatedAt: o.CreatedAt, ID: o.ID}
}

type Event struct {
	Topic     string
	Payload   []byte
	CreatedAt time.Time
}

type StatusCount struct {
	Status string
	Count  int64
}

func (s *Store) List(ctx context.Context, tenant TenantID, statuses []Status, after Cursor, pageSize int32) ([]Order, error) {
	var page []Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		rows, err := tx.ListOrders(ctx, ordersdb.ListOrdersParams{
			Statuses:       toDBStatuses(statuses),
			AfterCreatedAt: after.CreatedAt,
			AfterID:        after.ID,
			PageSize:       pageSize,
		})
		if err != nil {
			return err
		}
		page = toOrders(rows)
		return nil
	})
	if err != nil {
		return nil, fmt.Errorf("list orders: %w", err)
	}
	return page, nil
}

func (s *Store) GetMany(ctx context.Context, tenant TenantID, ids []uuid.UUID) ([]Order, error) {
	var found []Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		rows, err := tx.GetOrdersByID(ctx, ids)
		if err != nil {
			return err
		}
		found = toOrders(rows)
		return nil
	})
	if err != nil {
		return nil, fmt.Errorf("get %d orders: %w", len(ids), err)
	}
	return found, nil
}

func (s *Store) GetByReferences(ctx context.Context, tenant TenantID, references []string) ([]Order, error) {
	var found []Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		var lookupErr error
		tx.GetOrderByReference(ctx, references).QueryRow(func(_ int, row ordersdb.Order, err error) {
			if err != nil {
				lookupErr = err
				return
			}
			found = append(found, toOrder(row))
		})
		return lookupErr
	})
	if err != nil {
		return nil, fmt.Errorf("get orders by reference: %w", err)
	}
	return found, nil
}

func (s *Store) CountByStatus(ctx context.Context, tenant TenantID) ([]StatusCount, error) {
	var counts []StatusCount
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		rows, err := tx.db.Query(ctx, `SELECT status::text AS status, count(*) AS count FROM orders GROUP BY status ORDER BY status`)
		if err != nil {
			return err
		}
		counts, err = pgx.CollectRows(rows, pgx.RowToStructByName[StatusCount])
		return err
	})
	if err != nil {
		return nil, fmt.Errorf("count orders by status: %w", err)
	}
	return counts, nil
}

func (s *Store) PlaceWithEvent(ctx context.Context, tenant TenantID, order NewOrder, event Event) (Order, error) {
	var placed Order
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		row, err := tx.InsertOrder(ctx, ordersdb.InsertOrderParams{
			ID:        order.ID,
			TenantID:  string(tenant),
			Reference: order.Reference,
			Status:    ordersdb.OrderStatusPlaced,
			Note:      order.Note,
			CreatedAt: order.CreatedAt,
		})
		if err != nil {
			return err
		}
		placed = toOrder(row)
		return tx.InsertOutbox(ctx, ordersdb.InsertOutboxParams{Topic: event.Topic, Payload: event.Payload, CreatedAt: event.CreatedAt})
	})
	if err != nil {
		return Order{}, fmt.Errorf("place order %s with event: %w", order.Reference, err)
	}
	return placed, nil
}

func (s *Store) EnqueueEvents(ctx context.Context, tenant TenantID, events []Event) (int64, error) {
	var copied int64
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		params := make([]ordersdb.InsertOutboxCopyParams, len(events))
		for i, event := range events {
			params[i] = ordersdb.InsertOutboxCopyParams{Topic: event.Topic, Payload: event.Payload, CreatedAt: event.CreatedAt}
		}
		var err error
		copied, err = tx.InsertOutboxCopy(ctx, params)
		return err
	})
	if err != nil {
		return 0, fmt.Errorf("enqueue %d events: %w", len(events), err)
	}
	return copied, nil
}

func (s *Store) ImportByUnnest(ctx context.Context, tenant TenantID, orders []NewOrder, createdAt time.Time) (int64, error) {
	var inserted int64
	err := s.InTx(ctx, tenant, func(tx Tx) error {
		ids := make([]uuid.UUID, len(orders))
		references := make([]string, len(orders))
		for i, order := range orders {
			ids[i] = order.ID
			references[i] = order.Reference
		}
		var err error
		inserted, err = tx.InsertOrdersUnnest(ctx, ordersdb.InsertOrdersUnnestParams{
			Ids:             ids,
			TenantID:        string(tenant),
			OrderReferences: references,
			CreatedAt:       createdAt,
		})
		return err
	})
	if err != nil {
		return 0, fmt.Errorf("import %d orders by unnest: %w", len(orders), err)
	}
	return inserted, nil
}

func toOrders(rows []ordersdb.Order) []Order {
	orders := make([]Order, len(rows))
	for i, row := range rows {
		orders[i] = toOrder(row)
	}
	return orders
}

func toDBStatuses(statuses []Status) []ordersdb.OrderStatus {
	converted := make([]ordersdb.OrderStatus, len(statuses))
	for i, status := range statuses {
		converted[i] = ordersdb.OrderStatus(status)
	}
	return converted
}
```

## Plugging the pool into the composition root

Against the skeleton's `run`: `defer pool.Close()` sits before the server, so it runs after the server's shutdown, and `Ready` is the pool's `Ping`.

```diff
--- a/cmd/app/main.go
+++ b/cmd/app/main.go
@@ -22,6 +22,7 @@
 	"example.com/orders/internal/auth"
 	"example.com/orders/internal/httpapi"
 	"example.com/orders/internal/inventory"
+	"example.com/orders/internal/postgres"
 )
 
 type config struct {
@@ -34,6 +35,9 @@
 	InventoryClientID string        `env:"INVENTORY_CLIENT_ID,required,notEmpty"`
 	InventorySecret   string        `env:"INVENTORY_CLIENT_SECRET,required,notEmpty"`
 	InventoryAudience string        `env:"INVENTORY_AUDIENCE,required,notEmpty"`
+	DatabaseURL       string        `env:"DATABASE_URL,required,notEmpty"`
+	DatabaseMaxConns  int32         `env:"DATABASE_MAX_CONNS" envDefault:"10"`
+	StatementTimeout  time.Duration `env:"DATABASE_STATEMENT_TIMEOUT" envDefault:"5s"`
 	MaxBodyBytes      int64         `env:"MAX_BODY_BYTES" envDefault:"1048576"`
 	ShutdownTimeout   time.Duration `env:"SHUTDOWN_TIMEOUT" envDefault:"20s"`
 }
@@ -66,11 +70,21 @@
 	if err != nil {
 		return fmt.Errorf("build jwks provider: %w", err)
 	}
+	pool, err := postgres.NewPool(ctx, postgres.Config{
+		URL:              cfg.DatabaseURL,
+		MaxConns:         cfg.DatabaseMaxConns,
+		StatementTimeout: cfg.StatementTimeout,
+		Types:            []string{"order_status"},
+	})
+	if err != nil {
+		return fmt.Errorf("open database: %w", err)
+	}
+	defer pool.Close()
 	stock := inventory.NewClient(serviceClient(ctx, cfg), cfg.InventoryURL, 100*time.Millisecond)
 	handler, err := httpapi.NewHandler(httpapi.Dependencies{
 		Stock:        stock,
 		Auth:         auth.Config{KeyFunc: keys.KeyFunc, Issuer: cfg.AuthIssuer, Audience: cfg.AuthAudience},
-		Ready:        func(context.Context) error { return nil },
+		Ready:        pool.Ping,
 		Logger:       logger,
 		MaxBodyBytes: cfg.MaxBodyBytes,
 	})
```

The service skeleton's tests change with it: a required `DATABASE_URL` is added to the env map of each test that loads a valid config, `TestLoadConfigAppliesDefaults` asserts `DatabaseMaxConns` is `10` and `StatementTimeout` is `5s`, and the test that serves and stops polls `/health/ready` against a migrated `postgres:18` (the copy read the URL from an environment variable; a test that needs a database belongs behind the `integration` tag). All of that passed in a copy of the service skeleton with this module merged into it: `go vet ./... && go test -race -shuffle=on ./...`, then the integration lane.

## The integration lane: the fixture

`postgres:18`, a database that is not `postgres` (`Snapshot` and `Restore` connect to `postgres` to drop and re-create it), one snapshot taken after the migrations and the application role exist, one `Restore` per test. Every connection to the database is closed before `Snapshot` (`CREATE DATABASE … TEMPLATE` refuses a source in use). The tests connect as `orders_app`, which is not the owner, so row-level security applies to them.

`internal/postgres/postgrestest/database.go`

```go
//go:build integration

package postgrestest

import (
	"context"
	"errors"
	"fmt"
	"io"
	"net"
	"net/url"
	"testing"
	"time"

	"github.com/jackc/pgx/v5/pgxpool"
	_ "github.com/jackc/pgx/v5/stdlib"
	"github.com/stretchr/testify/require"
	"github.com/testcontainers/testcontainers-go"
	"github.com/testcontainers/testcontainers-go/exec"
	tcpostgres "github.com/testcontainers/testcontainers-go/modules/postgres"

	"example.com/orders/internal/postgres"
	"example.com/orders/migrations"
)

const (
	databaseName = "orders_test"
	appRole      = "orders_app"
	standbyPort  = "5433"
)

type Database struct {
	container *tcpostgres.PostgresContainer
	appURL    string
}

func Start(ctx context.Context) (*Database, error) {
	container, err := tcpostgres.Run(ctx, "postgres:18",
		tcpostgres.WithDatabase(databaseName),
		tcpostgres.WithUsername("owner"),
		tcpostgres.WithPassword("owner"),
		tcpostgres.WithSQLDriver("pgx"),
		tcpostgres.BasicWaitStrategies(),
		testcontainers.WithExposedPorts(standbyPort+"/tcp"),
	)
	if err != nil {
		return nil, fmt.Errorf("start postgres container: %w", err)
	}
	database := &Database{container: container}

	ownerURL, err := container.ConnectionString(ctx, "sslmode=disable")
	if err != nil {
		return nil, errors.Join(fmt.Errorf("read connection string: %w", err), database.Stop(ctx))
	}
	if err := database.prepare(ctx, ownerURL); err != nil {
		return nil, errors.Join(err, database.Stop(ctx))
	}
	database.appURL, err = withUser(ownerURL, appRole, appRole)
	if err != nil {
		return nil, errors.Join(err, database.Stop(ctx))
	}
	return database, nil
}

func (d *Database) prepare(ctx context.Context, ownerURL string) error {
	if err := migrateAndGrant(ctx, ownerURL); err != nil {
		return err
	}
	if err := d.container.Snapshot(ctx); err != nil {
		return fmt.Errorf("snapshot migrated database: %w", err)
	}
	return nil
}

func migrateAndGrant(ctx context.Context, ownerURL string) error {
	owner, err := postgres.NewPool(ctx, postgres.Config{URL: ownerURL, MaxConns: 2, StatementTimeout: time.Minute})
	if err != nil {
		return err
	}
	defer owner.Close()

	if err := postgres.Migrate(ctx, owner, migrations.FS); err != nil {
		return err
	}
	for _, statement := range []string{
		`CREATE ROLE ` + appRole + ` LOGIN PASSWORD '` + appRole + `'`,
		`GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO ` + appRole,
		`GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO ` + appRole,
	} {
		if _, err := owner.Exec(ctx, statement); err != nil {
			return fmt.Errorf("prepare roles: %w", err)
		}
	}
	return nil
}

func (d *Database) Stop(ctx context.Context) error {
	return testcontainers.TerminateContainer(d.container)
}

func (d *Database) NewPool(t *testing.T, cfg postgres.Config) *pgxpool.Pool {
	t.Helper()
	if err := d.container.Restore(t.Context()); err != nil {
		t.Fatalf("restore snapshot: %v", err)
	}
	cfg.URL = d.appURL
	pool, err := postgres.NewPool(t.Context(), cfg)
	if err != nil {
		t.Fatalf("open pool: %v", err)
	}
	t.Cleanup(pool.Close)
	return pool
}

func (d *Database) StartStandby(t *testing.T) string {
	t.Helper()
	start := "pg_basebackup -h 127.0.0.1 -U owner -D /tmp/standby -R -X stream -c fast && pg_ctl -D /tmp/standby -o '-p " + standbyPort + "' -w start"
	d.execAsPostgres(t.Context(), t, "sh", "-c", start)
	t.Cleanup(func() {
		d.execAsPostgres(context.WithoutCancel(t.Context()), t, "pg_ctl", "-D", "/tmp/standby", "-m", "immediate", "-w", "stop")
	})

	host, err := d.container.Host(t.Context())
	require.NoError(t, err)
	port, err := d.container.MappedPort(t.Context(), standbyPort+"/tcp")
	require.NoError(t, err)
	standbyURL, err := url.Parse(d.appURL)
	require.NoError(t, err)
	standbyURL.Host = net.JoinHostPort(host, port.Port())
	return standbyURL.String()
}

func (d *Database) execAsPostgres(ctx context.Context, t *testing.T, command ...string) {
	t.Helper()
	code, output, err := d.container.Exec(ctx, command, exec.WithUser("postgres"), exec.WithEnv([]string{"PGPASSWORD=owner"}))
	require.NoError(t, err)
	body, err := io.ReadAll(output)
	require.NoError(t, err)
	require.Zero(t, code, string(body))
}

func withUser(rawURL, user, password string) (string, error) {
	parsed, err := url.Parse(rawURL)
	if err != nil {
		return "", fmt.Errorf("parse connection string: %w", err)
	}
	parsed.User = url.UserPassword(user, password)
	return parsed.String(), nil
}
```

`internal/orders/main_integration_test.go`

```go
//go:build integration

package orders_test

import (
	"context"
	"fmt"
	"os"
	"testing"

	"example.com/orders/internal/postgres/postgrestest"
)

var database *postgrestest.Database

func TestMain(m *testing.M) {
	os.Exit(run(m))
}

func run(m *testing.M) int {
	ctx := context.Background()
	started, err := postgrestest.Start(ctx)
	if err != nil {
		fmt.Fprintln(os.Stderr, "start database:", err)
		return 1
	}
	defer func() {
		if err := started.Stop(ctx); err != nil {
			fmt.Fprintln(os.Stderr, "stop database:", err)
		}
	}()
	database = started
	return m.Run()
}
```

`internal/orders/fixtures_integration_test.go`

```go
//go:build integration

package orders_test

import (
	"context"
	"errors"
	"testing"
	"time"
	"uuid"

	"github.com/jackc/pgx/v5/pgxpool"
	"github.com/stretchr/testify/assert"

	"example.com/orders/internal/orders"
	"example.com/orders/internal/orders/internal/ordersdb"
	"example.com/orders/internal/postgres"
)

const (
	acme   orders.TenantID = "acme"
	globex orders.TenantID = "globex"
)

var noon = time.Date(2026, time.December, 1, 12, 0, 0, 0, time.UTC)

func storeOnCleanDatabase(t *testing.T, maxConns int32) (*orders.Store, *pgxpool.Pool) {
	t.Helper()
	pool := database.NewPool(t, postgres.Config{
		MaxConns:         maxConns,
		StatementTimeout: 5 * time.Second,
		Types:            []string{"order_status"},
	})
	return orders.NewStore(pool), pool
}

func newOrder(reference string, createdAt time.Time) orders.NewOrder {
	return orders.NewOrder{ID: uuid.NewV7(), Reference: reference, CreatedAt: createdAt}
}

func placed(t *testing.T, store *orders.Store, tenant orders.TenantID, reference string, createdAt time.Time) orders.Order {
	t.Helper()
	order, err := store.Place(t.Context(), tenant, newOrder(reference, createdAt))
	if err != nil {
		t.Fatalf("place %s: %v", reference, err)
	}
	return order
}

func orderRow(tenant orders.TenantID, order orders.NewOrder) ordersdb.InsertOrderParams {
	return ordersdb.InsertOrderParams{
		ID:        order.ID,
		TenantID:  string(tenant),
		Reference: order.Reference,
		Status:    ordersdb.OrderStatusPlaced,
		CreatedAt: order.CreatedAt,
	}
}

type insertThenReturn struct {
	tenant orders.TenantID
	order  orders.NewOrder
	result error
}

func (i insertThenReturn) Run(tx orders.Tx) error {
	if _, err := tx.InsertOrder(context.Background(), orderRow(i.tenant, i.order)); err != nil {
		return err
	}
	return i.result
}

type failingTx struct {
	err      error
	attempts int
}

func (f *failingTx) Run(orders.Tx) error {
	f.attempts++
	return f.err
}

type racingStatusChange struct {
	store    *orders.Store
	tenant   orders.TenantID
	id       uuid.UUID
	attempts int
}

func (r *racingStatusChange) Run(tx orders.Tx) error {
	ctx := context.Background()
	row, err := tx.GetOrder(ctx, r.id)
	if err != nil {
		return err
	}
	r.attempts++
	if r.attempts == 1 {
		if err := r.store.ChangeStatus(ctx, r.tenant, row.ID, row.Version, orders.StatusPaid); err != nil {
			return err
		}
	}
	_, err = tx.ChangeOrderStatus(ctx, ordersdb.ChangeOrderStatusParams{ID: row.ID, Version: row.Version, Status: ordersdb.OrderStatusCancelled})
	return err
}

type deadlockingStatusChange struct {
	t           *testing.T
	store       *orders.Store
	pool        *pgxpool.Pool
	tenant      orders.TenantID
	first       uuid.UUID
	second      uuid.UUID
	attempts    int
	holdsSecond chan struct{}
	finished    chan error
}

func newDeadlockingStatusChange(t *testing.T, store *orders.Store, pool *pgxpool.Pool, first, second uuid.UUID) *deadlockingStatusChange {
	t.Helper()
	return &deadlockingStatusChange{
		t: t, store: store, pool: pool, tenant: acme, first: first, second: second,
		holdsSecond: make(chan struct{}), finished: make(chan error, 1),
	}
}

func (d *deadlockingStatusChange) Run(tx orders.Tx) error {
	d.attempts++
	if err := d.cancelOrder(tx, d.first); err != nil {
		return err
	}
	if d.attempts > 1 {
		return nil
	}
	go d.runOther()
	select {
	case <-d.holdsSecond:
		return d.cancelOrder(tx, d.second)
	case <-time.After(10 * time.Second):
		return errors.New("the other transaction never took its lock")
	}
}

func (d *deadlockingStatusChange) OtherOutcome() error {
	select {
	case err := <-d.finished:
		return err
	case <-time.After(10 * time.Second):
		return errors.New("the other transaction never finished")
	}
}

func (d *deadlockingStatusChange) runOther() {
	d.finished <- d.store.InTx(context.Background(), d.tenant, func(tx orders.Tx) error {
		if err := d.cancelOrder(tx, d.second); err != nil {
			return err
		}
		close(d.holdsSecond)
		if err := d.waitForABlockedStatement(); err != nil {
			return err
		}
		return d.cancelOrder(tx, d.first)
	})
}

func (d *deadlockingStatusChange) waitForABlockedStatement() error {
	blocked := assert.Eventually(d.t, func() bool {
		var count int
		err := d.pool.QueryRow(context.Background(), "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock'").Scan(&count)
		return err == nil && count > 0
	}, 5*time.Second, 20*time.Millisecond)
	if !blocked {
		return errors.New("the first transaction never blocked on a lock")
	}
	return nil
}

func (d *deadlockingStatusChange) cancelOrder(tx orders.Tx, id uuid.UUID) error {
	_, err := tx.ChangeOrderStatus(context.Background(), ordersdb.ChangeOrderStatusParams{ID: id, Version: 0, Status: ordersdb.OrderStatusCancelled})
	return err
}

func ids(rows []orders.Order) []uuid.UUID {
	found := make([]uuid.UUID, len(rows))
	for i, row := range rows {
		found[i] = row.ID
	}
	return found
}

func orderPlacedEvent() orders.Event {
	return orders.Event{Topic: "order.placed", Payload: []byte(`{"reference":"A-1"}`), CreatedAt: noon}
}

func countOutbox(t *testing.T, pool *pgxpool.Pool) int {
	t.Helper()
	var count int
	if err := pool.QueryRow(t.Context(), "SELECT count(*) FROM outbox").Scan(&count); err != nil {
		t.Fatalf("count outbox: %v", err)
	}
	return count
}
```

## The integration lane: the tests

`internal/orders/store_integration_test.go`

```go
//go:build integration

package orders_test

import (
	"errors"
	"testing"
	"time"
	"uuid"

	"github.com/jackc/pgx/v5"
	"github.com/stretchr/testify/require"

	"example.com/orders/internal/orders"
)

func TestStore_Place_ReturnsTheOrderItStored(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	note := "gift wrap"
	order := orders.NewOrder{ID: uuid.NewV7(), Reference: "A-1", Note: &note, CreatedAt: noon}

	got, err := store.Place(t.Context(), acme, order)

	require.NoError(t, err)
	require.Equal(t, orders.Order{
		ID: order.ID, Reference: "A-1", Status: orders.StatusPlaced, Note: &note, Version: 0, CreatedAt: noon,
	}, got)
}

func TestStore_InTx_CommitsWhenTheFunctionReturnsNil(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	order := newOrder("A-1", noon)

	err := store.InTx(t.Context(), acme, insertThenReturn{tenant: acme, order: order}.Run)

	require.NoError(t, err)
	got, err := store.Get(t.Context(), acme, order.ID)
	require.NoError(t, err)
	require.Equal(t, "A-1", got.Reference)
}

func TestStore_InTx_RollsBackWhenTheFunctionReturnsAnError(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	order := newOrder("A-1", noon)
	errBoom := errors.New("boom")

	err := store.InTx(t.Context(), acme, insertThenReturn{tenant: acme, order: order, result: errBoom}.Run)

	require.ErrorIs(t, err, errBoom)
	_, err = store.Get(t.Context(), acme, order.ID)
	require.ErrorIs(t, err, orders.ErrNotFound)
}

func TestStore_Get_HidesAnotherTenantsOrder(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	acmeOrder := placed(t, store, acme, "A-1", noon)

	_, err := store.Get(t.Context(), globex, acmeOrder.ID)

	require.ErrorIs(t, err, orders.ErrNotFound)
}

func TestStore_InTx_LeavesNoTenantSettingOnTheConnectionAfterCommit(t *testing.T) {
	store, pool := storeOnCleanDatabase(t, 1)
	placed(t, store, acme, "A-1", noon)

	var setting string
	err := pool.QueryRow(t.Context(), "SELECT coalesce(current_setting('app.tenant_id', true), 'unset')").Scan(&setting)

	require.NoError(t, err)
	require.Empty(t, setting)
}

func TestStore_InTx_LetsNoRowThroughOnAConnectionThatKeptNoTenant(t *testing.T) {
	store, pool := storeOnCleanDatabase(t, 1)
	placed(t, store, acme, "A-1", noon)

	var visible int
	err := pool.QueryRow(t.Context(), "SELECT count(*) FROM orders").Scan(&visible)

	require.NoError(t, err)
	require.Equal(t, 0, visible)
}

func TestStore_Get_MapsNoRowsToNotFound(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)

	_, err := store.Get(t.Context(), acme, uuid.NewV7())

	require.ErrorIs(t, err, orders.ErrNotFound)
}

func TestStore_Get_DoesNotLetPgxThroughForNotFound(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)

	_, err := store.Get(t.Context(), acme, uuid.NewV7())

	require.NotErrorIs(t, err, pgx.ErrNoRows)
}

func TestStore_Place_MapsADuplicateReferenceInOneTenant(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	placed(t, store, acme, "A-1", noon)

	_, err := store.Place(t.Context(), acme, newOrder("A-1", noon))

	require.ErrorIs(t, err, orders.ErrDuplicateReference)
}

func TestStore_Place_AllowsTheSameReferenceInAnotherTenant(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	placed(t, store, acme, "A-1", noon)

	_, err := store.Place(t.Context(), globex, newOrder("A-1", noon))

	require.NoError(t, err)
}

func TestStore_ChangeStatus_BumpsTheVersion(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	order := placed(t, store, acme, "A-1", noon)

	err := store.ChangeStatus(t.Context(), acme, order.ID, 0, orders.StatusPaid)

	require.NoError(t, err)
	got, err := store.Get(t.Context(), acme, order.ID)
	require.NoError(t, err)
	require.Equal(t, orders.Order{
		ID: order.ID, Reference: "A-1", Status: orders.StatusPaid, Version: 1, CreatedAt: noon,
	}, got)
}

func TestStore_ChangeStatus_RefusesAStaleVersion(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	order := placed(t, store, acme, "A-1", noon)
	require.NoError(t, store.ChangeStatus(t.Context(), acme, order.ID, 0, orders.StatusPaid))

	err := store.ChangeStatus(t.Context(), acme, order.ID, 0, orders.StatusCancelled)

	require.ErrorIs(t, err, orders.ErrVersionConflict)
}

func TestStore_List_PagesByKeysetNewestFirst(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	oldest := placed(t, store, acme, "A-1", noon)
	middle := placed(t, store, acme, "A-2", noon.Add(time.Hour))
	newest := placed(t, store, acme, "A-3", noon.Add(2*time.Hour))
	statuses := []orders.Status{orders.StatusPlaced}

	first, err := store.List(t.Context(), acme, statuses, orders.FirstPage(), 2)
	require.NoError(t, err)
	require.Len(t, first, 2)
	second, err := store.List(t.Context(), acme, statuses, first[1].Cursor(), 2)

	require.NoError(t, err)
	require.Equal(t, [][]uuid.UUID{{newest.ID, middle.ID}, {oldest.ID}}, [][]uuid.UUID{ids(first), ids(second)})
}

func TestStore_List_FiltersByAnArrayOfStatuses(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	paid := placed(t, store, acme, "A-1", noon)
	placed(t, store, acme, "A-2", noon.Add(time.Hour))
	require.NoError(t, store.ChangeStatus(t.Context(), acme, paid.ID, 0, orders.StatusPaid))

	got, err := store.List(t.Context(), acme, []orders.Status{orders.StatusPaid}, orders.FirstPage(), 10)

	require.NoError(t, err)
	require.Equal(t, []uuid.UUID{paid.ID}, ids(got))
}

func TestStore_GetMany_ReturnsEveryRequestedOrderInOneQuery(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	first := placed(t, store, acme, "A-1", noon)
	second := placed(t, store, acme, "A-2", noon.Add(time.Hour))
	placed(t, store, acme, "A-3", noon.Add(2*time.Hour))

	got, err := store.GetMany(t.Context(), acme, []uuid.UUID{first.ID, second.ID})

	require.NoError(t, err)
	require.Equal(t, []uuid.UUID{second.ID, first.ID}, ids(got))
}

func TestStore_GetByReferences_ReturnsEveryRequestedOrderInOneRoundTrip(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	first := placed(t, store, acme, "A-1", noon)
	second := placed(t, store, acme, "A-2", noon.Add(time.Hour))

	got, err := store.GetByReferences(t.Context(), acme, []string{"A-1", "A-2"})

	require.NoError(t, err)
	require.Equal(t, []uuid.UUID{first.ID, second.ID}, ids(got))
}

func TestStore_GetByReferences_FailsWhenOneReferenceDoesNotExist(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	placed(t, store, acme, "A-1", noon)

	_, err := store.GetByReferences(t.Context(), acme, []string{"A-1", "A-9"})

	require.ErrorIs(t, err, orders.ErrNotFound)
}

func TestStore_PlaceWithEvent_StoresTheOrderAndItsEventTogether(t *testing.T) {
	store, pool := storeOnCleanDatabase(t, 4)

	_, err := store.PlaceWithEvent(t.Context(), acme, newOrder("A-1", noon), orderPlacedEvent())

	require.NoError(t, err)
	counts, err := store.CountByStatus(t.Context(), acme)
	require.NoError(t, err)
	require.Equal(t, []orders.StatusCount{{Status: "placed", Count: 1}}, counts)
	require.Equal(t, 1, countOutbox(t, pool))
}

func TestStore_PlaceWithEvent_StoresNoEventWhenTheOrderIsRefused(t *testing.T) {
	store, pool := storeOnCleanDatabase(t, 4)
	_, err := store.PlaceWithEvent(t.Context(), acme, newOrder("A-1", noon), orderPlacedEvent())
	require.NoError(t, err)

	_, err = store.PlaceWithEvent(t.Context(), acme, newOrder("A-1", noon), orderPlacedEvent())

	require.ErrorIs(t, err, orders.ErrDuplicateReference)
	require.Equal(t, 1, countOutbox(t, pool))
}

func TestStore_EnqueueEvents_CopiesEveryRowIntoATableWithoutRowLevelSecurity(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	events := []orders.Event{orderPlacedEvent(), orderPlacedEvent(), orderPlacedEvent()}

	copied, err := store.EnqueueEvents(t.Context(), acme, events)

	require.NoError(t, err)
	require.EqualValues(t, 3, copied)
}

func TestStore_ImportByUnnestIsTheBulkPathOnATableWithRowLevelSecurity(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	batch := []orders.NewOrder{newOrder("A-1", noon), newOrder("A-2", noon)}

	inserted, err := store.ImportByUnnest(t.Context(), acme, batch, noon)

	require.NoError(t, err)
	require.EqualValues(t, 2, inserted)
}

func TestStore_ImportByUnnest_SkipsReferencesThatAlreadyExist(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	placed(t, store, acme, "A-1", noon)
	batch := []orders.NewOrder{newOrder("A-1", noon), newOrder("A-2", noon), newOrder("A-3", noon)}

	inserted, err := store.ImportByUnnest(t.Context(), acme, batch, noon)

	require.NoError(t, err)
	require.EqualValues(t, 2, inserted)
}

func TestStore_CountByStatus_GroupsWithACollectedStruct(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	paid := placed(t, store, acme, "A-1", noon)
	placed(t, store, acme, "A-2", noon)
	placed(t, store, acme, "A-3", noon)
	require.NoError(t, store.ChangeStatus(t.Context(), acme, paid.ID, 0, orders.StatusPaid))

	got, err := store.CountByStatus(t.Context(), acme)

	require.NoError(t, err)
	require.Equal(t, []orders.StatusCount{{Status: "paid", Count: 1}, {Status: "placed", Count: 2}}, got)
}

func TestStore_InTxRetrying_RunsAgainAfterASerializationFailure(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	order := placed(t, store, acme, "A-1", noon)
	race := &racingStatusChange{store: store, tenant: acme, id: order.ID}

	err := store.InTxRetrying(t.Context(), acme, pgx.RepeatableRead, race.Run)

	require.NoError(t, err)
	require.Equal(t, 2, race.attempts)
}

func TestStore_InTxRetrying_RunsAgainAfterADeadlock(t *testing.T) {
	store, pool := storeOnCleanDatabase(t, 4)
	first := placed(t, store, acme, "A-1", noon)
	second := placed(t, store, acme, "A-2", noon)
	deadlock := newDeadlockingStatusChange(t, store, pool, first.ID, second.ID)

	err := store.InTxRetrying(t.Context(), acme, pgx.ReadCommitted, deadlock.Run)

	require.NoError(t, err)
	require.Equal(t, 2, deadlock.attempts)
	require.NoError(t, deadlock.OtherOutcome())
}

func TestStore_InTxRetrying_DoesNotRetryAnOrdinaryError(t *testing.T) {
	store, _ := storeOnCleanDatabase(t, 4)
	failing := &failingTx{err: errors.New("boom")}

	err := store.InTxRetrying(t.Context(), acme, pgx.RepeatableRead, failing.Run)

	require.ErrorIs(t, err, failing.err)
	require.Equal(t, 1, failing.attempts)
}
```

`internal/postgres/main_integration_test.go`

```go
//go:build integration

package postgres_test

import (
	"context"
	"fmt"
	"os"
	"testing"

	"example.com/orders/internal/postgres/postgrestest"
)

var database *postgrestest.Database

func TestMain(m *testing.M) {
	os.Exit(run(m))
}

func run(m *testing.M) int {
	ctx := context.Background()
	started, err := postgrestest.Start(ctx)
	if err != nil {
		fmt.Fprintln(os.Stderr, "start database:", err)
		return 1
	}
	defer func() {
		if err := started.Stop(ctx); err != nil {
			fmt.Fprintln(os.Stderr, "stop database:", err)
		}
	}()
	database = started
	return m.Run()
}
```

`internal/postgres/pool_integration_test.go`

```go
//go:build integration

package postgres_test

import (
	"testing"
	"time"

	"github.com/jackc/pgx/v5/pgconn"
	"github.com/stretchr/testify/require"

	"example.com/orders/internal/postgres"
	"example.com/orders/migrations"
)

func newConfig() postgres.Config {
	return postgres.Config{MaxConns: 2, StatementTimeout: 250 * time.Millisecond, Types: []string{"order_status"}}
}

func TestNewPool_SetsStatementTimeoutOnEveryConnection(t *testing.T) {
	pool := database.NewPool(t, newConfig())
	first, err := pool.Acquire(t.Context())
	require.NoError(t, err)
	defer first.Release()
	second, err := pool.Acquire(t.Context())
	require.NoError(t, err)
	defer second.Release()

	var onFirst, onSecond string
	require.NoError(t, first.QueryRow(t.Context(), "SHOW statement_timeout").Scan(&onFirst))
	require.NoError(t, second.QueryRow(t.Context(), "SHOW statement_timeout").Scan(&onSecond))

	require.Equal(t, []string{"250ms", "250ms"}, []string{onFirst, onSecond})
}

func TestNewPool_CancelsAStatementThatRunsLongerThanTheTimeout(t *testing.T) {
	pool := database.NewPool(t, newConfig())

	_, err := pool.Exec(t.Context(), "SELECT pg_sleep(5)")

	var pgErr *pgconn.PgError
	require.ErrorAs(t, err, &pgErr)
	require.Equal(t, "57014", pgErr.Code)
}

type status string

func TestNewPool_RoundTripsAnArrayOfADefinedTypeForARegisteredEnum(t *testing.T) {
	pool := database.NewPool(t, newConfig())

	var statuses []status
	err := pool.QueryRow(t.Context(), "SELECT $1::order_status[]", []status{"placed", "paid"}).Scan(&statuses)

	require.NoError(t, err)
	require.Equal(t, []status{"placed", "paid"}, statuses)
}

func TestNewPool_CannotEncodeAnArrayOfADefinedTypeForAnEnumNobodyRegistered(t *testing.T) {
	pool := database.NewPool(t, postgres.Config{MaxConns: 2, StatementTimeout: time.Second})

	var statuses []status
	err := pool.QueryRow(t.Context(), "SELECT $1::order_status[]", []status{"placed"}).Scan(&statuses)

	require.ErrorContains(t, err, "unable to encode")
}

func TestNewPool_AcceptsAConnectionToAPrimary(t *testing.T) {
	pool := database.NewPool(t, newConfig())
	conn, err := pool.Acquire(t.Context())
	require.NoError(t, err)
	defer conn.Release()

	require.Equal(t, "off", conn.Conn().PgConn().ParameterStatus("in_hot_standby"))
}

func TestNewPool_DropsEveryConnectionToAStandby(t *testing.T) {
	cfg := newConfig()
	cfg.URL = database.StartStandby(t)

	_, err := postgres.NewPool(t.Context(), cfg)

	require.ErrorContains(t, err, "too many failed attempts acquiring connection")
}

func TestMigrate_IsANoOpWhenTheDatabaseIsCurrent(t *testing.T) {
	pool := database.NewPool(t, newConfig())

	err := postgres.Migrate(t.Context(), pool, migrations.FS)

	require.NoError(t, err)
	var latest int64
	require.NoError(t, pool.QueryRow(t.Context(), "SELECT max(version_id) FROM goose_db_version").Scan(&latest))
	require.EqualValues(t, 2, latest)
}
```

## The commands that proved it

```
docker run --rm -v "$S":/w -v gomod:/go/pkg/mod -w /w golang:1.27 sh -c 'go vet ./... && go vet -tags integration ./... && go test -race -shuffle=on -count=1 ./...'
docker run --rm -v "$S":/w -v gomod:/go/pkg/mod -v /var/run/docker.sock:/var/run/docker.sock -w /w golang:1.27 go test -race -shuffle=on -count=1 -tags integration ./...
docker run --rm -v "$S":/src -w /src sqlc/sqlc:1.31.1 diff
docker run --rm --network net -v "$S/migrations":/migrations ghcr.io/pressly/goose:v3.30.2 -dir /migrations postgres "$DATABASE_URL" up
```

Mounting the Docker socket was enough for testcontainers-go to start `postgres:18` from inside the `golang:1.27` container, with no host override. The second command ran 33 tests green: 26 in `internal/orders`, 7 in `internal/postgres`. The deadlock test takes about a second, the time Postgres waits (`deadlock_timeout`) before it looks for one. The standby test starts a second server inside the same `postgres:18` container with `pg_basebackup -R`, so it needs nothing but the image. The goose image applied both migrations to a `postgres:18` on a Docker network and `status` listed them.

A negative control: with the setting call changed to `set_config('app.tenant_id', $1, false)` (session level), `TestStore_InTx_LeavesNoTenantSettingOnTheConnectionAfterCommit` fails with `expected: "" actual: "acme"` and `TestStore_InTx_LetsNoRowThroughOnAConnectionThatKeptNoTenant` with `expected: 0 actual: 1`.
