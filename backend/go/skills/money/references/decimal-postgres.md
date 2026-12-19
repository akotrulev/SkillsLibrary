# Money in Go — columns, sqlc, the sum casts and the wire

Compiled and run on `golang:1.27` (go1.27.5) against `postgres:18` (18.7, started by testcontainers-go v0.45.0 from inside the Go container with only `/var/run/docker.sock` mounted) on 2026-12-17, in the module of `money-type.md` (`example.com/ledger`). pgx v5.13.0, sqlc v1.31.1 (`go tool sqlc`, from a `tool` directive; the `sqlc/sqlc:1.31.1` image printed the same files), goose v3.30.2, oapi-codegen v2.9.0 (`go tool oapi-codegen`). The fixture is `persistence`'s, trimmed: one container, one snapshot restored per test, an app role that does not own the table. This file is the columns, the overrides, the sum casts, the wire shapes and the tests that pin each trap.

Contents:

- The column and the migration
- sqlc: the overrides and the queries
- The store
- The fixture
- The integration tests
- The contract and the wire
- The commands that proved it

## The column and the migration

`BIGINT` minor units, a `CHAR(3)` currency with a `CHECK`, and a `NUMERIC` with both numbers stated. `rate` is required and `discount` is nullable so both overrides generate.

### `migrations/00001_create_ledger_entries.sql`

```sql
-- +goose Up
CREATE TABLE ledger_entries (
    id           uuid          PRIMARY KEY,
    amount_minor bigint        NOT NULL,
    currency     char(3)       NOT NULL CHECK (currency ~ '^[A-Z]{3}$'),
    rate         numeric(18,6) NOT NULL,
    discount     numeric(18,6)
);

-- +goose Down
DROP TABLE ledger_entries;
```

### `migrations/embed.go`

```go
package migrations

import "embed"

//go:embed *.sql
var FS embed.FS
```

## sqlc: the overrides and the queries

The two overrides use `pg_catalog.numeric`. A bare `db_type: numeric` is not matched under v1.31.1 and sqlc keeps `pgtype.Numeric` without a warning (generated and compared); the sqlc page says "for Postgres you must use pg_catalog-prefixed names where available". `timestamptz` is the exception `persistence` found. Generated output follows the queries.

### `sqlc.yaml`

```yaml
version: "2"
sql:
  - engine: postgresql
    schema: migrations
    queries: internal/ledger/queries
    gen:
      go:
        package: ledgerdb
        out: internal/ledger/internal/ledgerdb
        sql_package: pgx/v5
        emit_pointers_for_null_types: true
        overrides:
          - db_type: uuid
            go_type:
              import: uuid
              type: UUID
          - db_type: "pg_catalog.numeric"
            go_type:
              import: github.com/shopspring/decimal
              type: Decimal
          - db_type: "pg_catalog.numeric"
            nullable: true
            go_type:
              import: github.com/shopspring/decimal
              type: NullDecimal
```

### `internal/ledger/queries/ledger.sql`

```sql
-- name: InsertEntry :exec
INSERT INTO ledger_entries (id, amount_minor, currency, rate, discount)
VALUES (@id, @amount_minor, @currency, @rate, @discount);

-- name: GetEntry :one
SELECT * FROM ledger_entries WHERE id = @id;

-- name: TotalWithoutCast :one
SELECT SUM(amount_minor) FROM ledger_entries WHERE currency = @currency;

-- name: TotalCastWithoutCoalesce :one
SELECT SUM(amount_minor)::bigint AS total_minor FROM ledger_entries WHERE currency = @currency;

-- name: TotalWithCast :one
SELECT COALESCE(SUM(amount_minor), 0)::bigint AS total_minor FROM ledger_entries WHERE currency = @currency;

-- name: RateSumWithoutCast :one
SELECT SUM(rate) FROM ledger_entries WHERE currency = @currency;

-- name: RateSumWithCast :one
SELECT COALESCE(SUM(rate), 0)::numeric(18,6) AS total_rate FROM ledger_entries WHERE currency = @currency;
```

What sqlc v1.31.1 generated for them (signatures only; the rest is generated and never copied):

```go
type LedgerEntry struct {
	ID          uuid.UUID
	AmountMinor int64
	Currency    string
	Rate        decimal.Decimal
	Discount    decimal.NullDecimal
}

func (q *Queries) RateSumWithCast(ctx context.Context, currency string) (decimal.Decimal, error)
func (q *Queries) RateSumWithoutCast(ctx context.Context, currency string) (int64, error)
func (q *Queries) TotalCastWithoutCoalesce(ctx context.Context, currency string) (int64, error)
func (q *Queries) TotalWithCast(ctx context.Context, currency string) (int64, error)
func (q *Queries) TotalWithoutCast(ctx context.Context, currency string) (int64, error)
```

`emit_pointers_for_null_types: true` does not turn the nullable override into a pointer: it is `decimal.NullDecimal`. The generated `RateSumWithoutCast` and `TotalWithoutCast` compile and are typed `int64`: sqlc v1.31.1 types a `SUM` as `int64` whether the argument is `bigint` or `numeric`, though Postgres returns `numeric` (`pg_typeof(SUM(amount_minor))` is `numeric`, `pg_typeof(SUM(amount_minor::int))` is `bigint`). The failures are at run time, and the integration tests below pin each one.

## The store

The domain type holds `money.Money`, a `decimal.Decimal` rate and an optional discount as `*decimal.Decimal`. The store is the only place that turns a column into a domain value: it parses the currency, builds the `Money` through `New` and maps `NullDecimal` to a pointer.

### `internal/ledger/store.go`

```go
package ledger

import (
	"context"
	"fmt"
	"uuid"

	"github.com/shopspring/decimal"

	"example.com/ledger/internal/ledger/internal/ledgerdb"
	"example.com/ledger/internal/money"
)

type Entry struct {
	ID       uuid.UUID
	Amount   money.Money
	Rate     decimal.Decimal
	Discount *decimal.Decimal
}

type Store struct {
	queries *ledgerdb.Queries
}

func NewStore(db ledgerdb.DBTX) *Store {
	return &Store{queries: ledgerdb.New(db)}
}

func (s *Store) Add(ctx context.Context, entry Entry) error {
	err := s.queries.InsertEntry(ctx, ledgerdb.InsertEntryParams{
		ID:          entry.ID,
		AmountMinor: entry.Amount.Minor(),
		Currency:    entry.Amount.Currency().String(),
		Rate:        entry.Rate,
		Discount:    toNull(entry.Discount),
	})
	if err != nil {
		return fmt.Errorf("insert ledger entry: %w", err)
	}
	return nil
}

func (s *Store) Get(ctx context.Context, id uuid.UUID) (Entry, error) {
	row, err := s.queries.GetEntry(ctx, id)
	if err != nil {
		return Entry{}, fmt.Errorf("get ledger entry: %w", err)
	}
	return toEntry(row)
}

// Total sums one currency's entries; no entries is zero, never NULL.
func (s *Store) Total(ctx context.Context, cur money.Currency) (money.Money, error) {
	minor, err := s.queries.TotalWithCast(ctx, cur.String())
	if err != nil {
		return money.Money{}, fmt.Errorf("total ledger entries: %w", err)
	}
	return money.New(minor, cur)
}

func toEntry(row ledgerdb.LedgerEntry) (Entry, error) {
	cur, err := money.ParseCurrency(row.Currency)
	if err != nil {
		return Entry{}, err
	}
	amount, err := money.New(row.AmountMinor, cur)
	if err != nil {
		return Entry{}, err
	}
	return Entry{ID: row.ID, Amount: amount, Rate: row.Rate, Discount: fromNull(row.Discount)}, nil
}

func toNull(d *decimal.Decimal) decimal.NullDecimal {
	if d == nil {
		return decimal.NullDecimal{}
	}
	return decimal.NewNullDecimal(*d)
}

func fromNull(n decimal.NullDecimal) *decimal.Decimal {
	if !n.Valid {
		return nil
	}
	return &n.Decimal
}
```

## The fixture

### `internal/postgres/postgres.go`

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

func NewPool(ctx context.Context, url string) (*pgxpool.Pool, error) {
	pool, err := pgxpool.New(ctx, url)
	if err != nil {
		return nil, fmt.Errorf("open pool: %w", err)
	}
	if err := pool.Ping(ctx); err != nil {
		pool.Close()
		return nil, fmt.Errorf("reach database: %w", err)
	}
	return pool, nil
}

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

### `internal/postgres/postgrestest/database.go`

```go
//go:build integration

package postgrestest

import (
	"context"
	"errors"
	"fmt"
	"net/url"
	"testing"

	"github.com/jackc/pgx/v5/pgxpool"
	"github.com/testcontainers/testcontainers-go"
	tcpostgres "github.com/testcontainers/testcontainers-go/modules/postgres"

	"example.com/ledger/internal/postgres"
	"example.com/ledger/migrations"
)

const appRole = "ledger_app"

type Database struct {
	container *tcpostgres.PostgresContainer
	appURL    string
}

func Start(ctx context.Context) (*Database, error) {
	container, err := tcpostgres.Run(ctx, "postgres:18",
		tcpostgres.WithDatabase("ledger_test"),
		tcpostgres.WithUsername("owner"),
		tcpostgres.WithPassword("owner"),
		tcpostgres.WithSQLDriver("pgx"),
		tcpostgres.BasicWaitStrategies(),
	)
	if err != nil {
		return nil, fmt.Errorf("start postgres container: %w", err)
	}
	database := &Database{container: container}

	ownerURL, err := container.ConnectionString(ctx, "sslmode=disable")
	if err != nil {
		return nil, errors.Join(fmt.Errorf("read connection string: %w", err), database.Stop(ctx))
	}
	if err := migrateAndGrant(ctx, ownerURL); err != nil {
		return nil, errors.Join(err, database.Stop(ctx))
	}
	if err := container.Snapshot(ctx); err != nil {
		return nil, errors.Join(fmt.Errorf("snapshot migrated database: %w", err), database.Stop(ctx))
	}
	database.appURL, err = withUser(ownerURL, appRole, appRole)
	if err != nil {
		return nil, errors.Join(err, database.Stop(ctx))
	}
	return database, nil
}

func migrateAndGrant(ctx context.Context, ownerURL string) error {
	owner, err := postgres.NewPool(ctx, ownerURL)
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

func (d *Database) NewPool(t *testing.T) *pgxpool.Pool {
	t.Helper()
	if err := d.container.Restore(t.Context()); err != nil {
		t.Fatalf("restore snapshot: %v", err)
	}
	pool, err := postgres.NewPool(t.Context(), d.appURL)
	if err != nil {
		t.Fatalf("open pool: %v", err)
	}
	t.Cleanup(pool.Close)
	return pool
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

### `internal/ledger/main_integration_test.go`

```go
//go:build integration

package ledger_test

import (
	"context"
	"fmt"
	"os"
	"testing"

	"example.com/ledger/internal/postgres/postgrestest"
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

## The integration tests

Each test names the trap it pins. Run: `go test -race -tags integration -count=1 ./...` beside `postgres:18`.

### `internal/ledger/store_integration_test.go`

```go
//go:build integration

package ledger_test

import (
	"testing"
	"uuid"

	"github.com/shopspring/decimal"
	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/ledger"
	"example.com/ledger/internal/ledger/internal/ledgerdb"
	"example.com/ledger/internal/money"
	"example.com/ledger/internal/money/moneytest"
)

func TestStore_RoundTripsAnAmountAndARateWithoutAFloat(t *testing.T) {
	store := ledger.NewStore(database.NewPool(t))
	discount := decimal.RequireFromString("0.001250")
	id := uuid.NewV7()
	require.NoError(t, store.Add(t.Context(), ledger.Entry{
		ID:       id,
		Amount:   moneytest.Of(t, 1999, "EUR"),
		Rate:     decimal.RequireFromString("0.0125"),
		Discount: &discount,
	}))

	got, err := store.Get(t.Context(), id)

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, 1999, "EUR"), got.Amount)
	assert.Equal(t, "0.0125", got.Rate.String())
	assert.Equal(t, "0.00125", got.Discount.String())
}

func TestStore_ReadsANullDiscountAsNilNotZero(t *testing.T) {
	store := ledger.NewStore(database.NewPool(t))
	id := uuid.NewV7()
	require.NoError(t, store.Add(t.Context(), ledger.Entry{
		ID:     id,
		Amount: moneytest.Of(t, 500, "EUR"),
		Rate:   decimal.RequireFromString("0.01"),
	}))

	got, err := store.Get(t.Context(), id)

	require.NoError(t, err)
	assert.Nil(t, got.Discount)
}

func TestStore_RoundsARateToTheColumnScaleHalfAwayFromZero(t *testing.T) {
	store := ledger.NewStore(database.NewPool(t))
	id := uuid.NewV7()
	require.NoError(t, store.Add(t.Context(), ledger.Entry{
		ID:     id,
		Amount: moneytest.Of(t, 500, "EUR"),
		Rate:   decimal.RequireFromString("0.0000005"),
	}))

	got, err := store.Get(t.Context(), id)

	require.NoError(t, err)
	assert.Equal(t, "0.000001", got.Rate.String())
}

func TestStore_TotalsABigintSumPastTheRangeOfAFloat(t *testing.T) {
	store := ledger.NewStore(database.NewPool(t))
	require.NoError(t, store.Add(t.Context(), ledger.Entry{ID: uuid.NewV7(), Amount: moneytest.Of(t, 9007199254740993, "EUR"), Rate: decimal.NewFromInt(0)}))
	require.NoError(t, store.Add(t.Context(), ledger.Entry{ID: uuid.NewV7(), Amount: moneytest.Of(t, 2, "EUR"), Rate: decimal.NewFromInt(0)}))

	got, err := store.Total(t.Context(), money.RequireCurrency("EUR"))

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, 9007199254740995, "EUR"), got)
}

func TestStore_TotalsNoEntriesAsZero(t *testing.T) {
	store := ledger.NewStore(database.NewPool(t))

	got, err := store.Total(t.Context(), money.RequireCurrency("JPY"))

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, 0, "JPY"), got)
}

func TestDatabase_RefusesACurrencyThatIsNotThreeUpperCaseLetters(t *testing.T) {
	pool := database.NewPool(t)

	_, err := pool.Exec(t.Context(),
		`INSERT INTO ledger_entries (id, amount_minor, currency, rate) VALUES ($1, 1, 'eur', 0)`, uuid.NewV7())

	require.ErrorContains(t, err, "ledger_entries_currency_check")
}

func TestSqlc_ASumWithoutTheCastIsTypedInt64AndFailsOnNoRows(t *testing.T) {
	queries := ledgerdb.New(database.NewPool(t))

	_, err := queries.TotalWithoutCast(t.Context(), "CHF")

	require.ErrorContains(t, err, "cannot scan NULL into *int64")
}

func TestSqlc_ACastWithoutCoalesceStillFailsOnNoRows(t *testing.T) {
	queries := ledgerdb.New(database.NewPool(t))

	_, err := queries.TotalCastWithoutCoalesce(t.Context(), "CHF")

	require.ErrorContains(t, err, "cannot scan NULL into *int64")
}

func TestSqlc_ACoalescedCastTotalsNoRowsAsZero(t *testing.T) {
	queries := ledgerdb.New(database.NewPool(t))

	got, err := queries.TotalWithCast(t.Context(), "CHF")

	require.NoError(t, err)
	assert.Equal(t, int64(0), got)
}

func TestSqlc_ASumOfANumericColumnWithoutTheCastIsTypedInt64AndFailsOnAFraction(t *testing.T) {
	pool := database.NewPool(t)
	require.NoError(t, ledger.NewStore(pool).Add(t.Context(), ledger.Entry{ID: uuid.NewV7(), Amount: moneytest.Of(t, 1, "EUR"), Rate: decimal.RequireFromString("0.0125")}))

	_, err := ledgerdb.New(pool).RateSumWithoutCast(t.Context(), "EUR")

	require.ErrorContains(t, err, "cannot convert")
}

func TestSqlc_ASumOfANumericColumnWithTheCastIsADecimal(t *testing.T) {
	pool := database.NewPool(t)
	store := ledger.NewStore(pool)
	require.NoError(t, store.Add(t.Context(), ledger.Entry{ID: uuid.NewV7(), Amount: moneytest.Of(t, 1, "EUR"), Rate: decimal.RequireFromString("0.0125")}))
	require.NoError(t, store.Add(t.Context(), ledger.Entry{ID: uuid.NewV7(), Amount: moneytest.Of(t, 1, "EUR"), Rate: decimal.RequireFromString("0.01")}))

	got, err := ledgerdb.New(pool).RateSumWithCast(t.Context(), "EUR")

	require.NoError(t, err)
	assert.Equal(t, "0.0225", got.String())
}

func TestPgx_ReadsANumericIntoAFloatIfTheTargetAsks(t *testing.T) {
	pool := database.NewPool(t)
	var asked float64

	err := pool.QueryRow(t.Context(), `SELECT 0.0125::numeric(18,6)`).Scan(&asked)

	require.NoError(t, err)
	assert.Equal(t, 0.0125, asked) //nolint:testifylint // the exact float pins that pgx handed over a float64
}

func TestPgx_RefusesANullNumericIntoADecimalThatIsNotNullable(t *testing.T) {
	pool := database.NewPool(t)
	var rate decimal.Decimal

	err := pool.QueryRow(t.Context(), `SELECT NULL::numeric`).Scan(&rate)

	require.ErrorContains(t, err, "use NullDecimal or *Decimal")
}

func TestPgx_SendsAWideDecimalAsAParameterAndReadsItBackIntact(t *testing.T) {
	pool := database.NewPool(t)
	var got decimal.Decimal

	err := pool.QueryRow(t.Context(), `SELECT $1::numeric`, decimal.RequireFromString("12345678901234567890.123456789")).Scan(&got)

	require.NoError(t, err)
	assert.Equal(t, "12345678901234567890.123456789", got.String())
}

func TestPostgres_RoundIsHalfAwayFromZeroAsInShopspringRound(t *testing.T) {
	pool := database.NewPool(t)
	var positive, negative, ledgerScale string

	err := pool.QueryRow(t.Context(), `SELECT round(2.5::numeric)::text, round(-2.5::numeric)::text, round(0.125::numeric, 2)::text`).Scan(&positive, &negative, &ledgerScale)

	require.NoError(t, err)
	assert.Equal(t, []string{"3", "-3", "0.13"}, []string{positive, negative, ledgerScale})
}
```

## The contract and the wire

`api/openapi.yaml` is the contract. `Money` is an object mapped onto the owned type, so the generated structs hold `money.Money` and its `UnmarshalJSON` runs. A decimal is a `string` with a `pattern`. A required decimal is mapped to `*decimal.Decimal`, because a required property otherwise generates a plain `decimal.Decimal` and a missing or `null` field decodes to `0` without an error (`TestFee_ADecimalFieldMissingFromTheBodyIsSilentlyZero`); the constructor that follows the handler rejects a `nil`. A missing `Money` is the zero `Money`, which every operation refuses. `BadFee` is the trap: a `number` in a contract.

### `api/openapi.yaml`

```yaml
openapi: 3.0.3
info:
  title: Ledger
  version: 1.0.0
paths:
  /fees:
    post:
      operationId: createFee
      requestBody:
        required: true
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/Fee'
      responses:
        "201":
          description: created
          content:
            application/json:
              schema:
                $ref: '#/components/schemas/BadFee'
  /strict-fees:
    post:
      operationId: createStrictFee
      requestBody:
        required: true
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/StrictFee'
      responses:
        "204":
          description: created

components:
  schemas:
    Money:
      type: object
      required: [amountMinor, currency]
      x-go-type: money.Money
      x-go-type-import:
        path: example.com/ledger/internal/money
      properties:
        amountMinor:
          type: integer
          format: int64
        currency:
          type: string
          pattern: '^[A-Z]{3}$'
    Rate:
      type: string
      pattern: '^-?[0-9]+(\.[0-9]+)?$'
      example: "0.0125"
      x-go-type: decimal.Decimal
      x-go-type-import:
        path: github.com/shopspring/decimal
    Fee:
      type: object
      required: [amount, rate]
      properties:
        amount:
          $ref: '#/components/schemas/Money'
        rate:
          $ref: '#/components/schemas/Rate'
        discount:
          $ref: '#/components/schemas/Rate'
    StrictFee:
      type: object
      required: [amount, rate]
      properties:
        amount:
          $ref: '#/components/schemas/Money'
        rate:
          type: string
          pattern: '^-?[0-9]+(\.[0-9]+)?$'
          x-go-type: '*decimal.Decimal'
          x-go-type-import:
            path: github.com/shopspring/decimal
    BadFee:
      type: object
      required: [total, rate]
      properties:
        total:
          type: number
        rate:
          type: number
          format: double
        count:
          type: integer
```

### `api/oapi-codegen.yaml`

```yaml
package: api
output: internal/api/api.gen.go
generate:
  models: true
```

Generated by `go tool oapi-codegen -config api/oapi-codegen.yaml api/openapi.yaml` (v2.9.0), comments dropped. oapi-codegen v2.9.0 emits only the schemas a path uses, so a spec with `paths: {}` generates an empty file:

```go
type BadFee struct {
	Count *int    `json:"count,omitempty"`
	Rate  float64 `json:"rate"`
	Total float32 `json:"total"`
}

type Fee struct {
	Amount   Money `json:"amount"`
	Discount *Rate `json:"discount,omitempty"`
	Rate     Rate  `json:"rate"`
}

type Money = money.Money
type Rate = decimal.Decimal

type StrictFee struct {
	Amount Money            `json:"amount"`
	Rate   *decimal.Decimal `json:"rate"`
}
```

`type: number` is `float32`, `type: number, format: double` is `float64`, and `type: integer` with no `format` is `int` (32 bits on a 32-bit build): an amount is `integer` with `format: int64`, or the `Money` object.

### `internal/api/wire_test.go`

```go
package api_test

import (
	"encoding/json"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/api"
	"example.com/ledger/internal/money"
)

func TestFee_DecodesAMoneyObjectAndADecimalString(t *testing.T) {
	var fee api.Fee

	err := json.Unmarshal([]byte(`{"amount":{"amountMinor":1999,"currency":"EUR"},"rate":"0.0125"}`), &fee)

	require.NoError(t, err)
	assert.Equal(t, int64(1999), fee.Amount.Minor())
	assert.Equal(t, "0.0125", fee.Rate.String())
}

func TestFee_DecodesABareJSONNumberExactlyFromItsText(t *testing.T) {
	var fee api.Fee

	err := json.Unmarshal([]byte(`{"amount":{"amountMinor":1,"currency":"EUR"},"rate":0.1234567890123456789}`), &fee)

	require.NoError(t, err)
	assert.Equal(t, "0.1234567890123456789", fee.Rate.String())
}

func TestFee_EncodesTheRateAsAString(t *testing.T) {
	var fee api.Fee
	require.NoError(t, json.Unmarshal([]byte(`{"amount":{"amountMinor":1999,"currency":"EUR"},"rate":"0.0125"}`), &fee))

	encoded, err := json.Marshal(fee)

	require.NoError(t, err)
	assert.JSONEq(t, `{"amount":{"amountMinor":1999,"currency":"EUR"},"rate":"0.0125"}`, string(encoded))
}

func TestFee_ADecimalFieldMissingFromTheBodyIsSilentlyZero(t *testing.T) {
	var fee api.Fee

	err := json.Unmarshal([]byte(`{"amount":{"amountMinor":1999,"currency":"EUR"}}`), &fee)

	require.NoError(t, err)
	assert.True(t, fee.Rate.IsZero())
}

func TestFee_AMoneyFieldMissingFromTheBodyIsAZeroMoneyThatEveryOperationRefuses(t *testing.T) {
	var fee api.Fee
	require.NoError(t, json.Unmarshal([]byte(`{"rate":"0.0125"}`), &fee))

	_, err := fee.Amount.Add(fee.Amount)

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}

func TestStrictFee_ARequiredDecimalMissingFromTheBodyIsNilNotZero(t *testing.T) {
	var fee api.StrictFee

	err := json.Unmarshal([]byte(`{"amount":{"amountMinor":1999,"currency":"EUR"}}`), &fee)

	require.NoError(t, err)
	assert.Nil(t, fee.Rate)
}

func TestStrictFee_ANullDecimalIsNilNotZero(t *testing.T) {
	var fee api.StrictFee

	err := json.Unmarshal([]byte(`{"amount":{"amountMinor":1999,"currency":"EUR"},"rate":null}`), &fee)

	require.NoError(t, err)
	assert.Nil(t, fee.Rate)
}

func TestBadFee_ANumberInAContractBecomesAFloat(t *testing.T) {
	var fee api.BadFee

	err := json.Unmarshal([]byte(`{"total":16777217,"rate":0.1}`), &fee)

	require.NoError(t, err)
	assert.Equal(t, float32(16777216), fee.Total) //nolint:testifylint // the exact float32 is the precision loss under test
}
```

## The commands that proved it

```bash
docker run --rm -v "$S":/w -w /w golang:1.27 sh -c 'go tool sqlc generate && go tool sqlc diff'
docker run --rm -v "$S":/w -w /w golang:1.27 go tool oapi-codegen -config api/oapi-codegen.yaml api/openapi.yaml
docker run --rm -v "$S":/w -v /var/run/docker.sock:/var/run/docker.sock -w /w golang:1.27 \
  sh -c 'go vet -tags integration ./... && go test -race -tags integration -shuffle=on -count=1 ./...'
docker run --rm -v "$S":/w -w /w golangci/golangci-lint:v2.16.0 sh -c 'golangci-lint run ./... && golangci-lint run --build-tags integration ./...'
```

```text
ok  	example.com/ledger/internal/api	1.01s
ok  	example.com/ledger/internal/ledger	4.87s
ok  	example.com/ledger/internal/money	1.05s
0 issues.   (with and without --build-tags integration, under go-lint.md's .golangci.yml)
```

Not run: `numeric[]` into `[]decimal.Decimal`, `CopyFrom` or a `pgx.Batch` with a decimal, a Postgres below 18.7, and `UNNEST` over decimals.