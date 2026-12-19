---
paths:
  - "**/sqlc.yaml"
  - "**/queries/**/*.sql"
  - "**/migrations/**/*.sql"
  - "**/*store*.go"
  - "**/*.sql.go"
---

<!-- be-go rules v1 (2026-12-17): persistence. Installed by /be-go:rules; edit the paths above to where this project keeps its sqlc config, queries, migrations and stores. -->

# Go persistence standards (pgx, sqlc, goose, Postgres)

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. A project already on `sqlx`, `database/sql` or an ORM keeps it and applies the transaction, error-mapping and migration rules to it.

## Pool and queries

- One `pgxpool.Pool`, built in one package (`internal/postgres`) from `pgxpool.ParseConfig`, in `main`, closed after the server. No other package builds a pool. *major*
- Every query takes the request's context and every call carries a deadline: a caller waiting for a connection waits until its context ends. *major*
- `statement_timeout` is set as a startup parameter in `ConnConfig.RuntimeParams`. `PrepareConn` checks a connection out; `BeforeAcquire` is deprecated and ignored when both are set. `AfterConnect` registers every enum type and its array type (`_name`). *major*
- The pool size is a budget: `replicas × MaxConns` stays under the server's `max_connections` minus headroom. `NewPool` pings, so a bad URL ends `main`, and readiness is `pool.Ping`. *major*
- SQL lives in `.sql` files with named parameters that sqlc compiles. SQL is never built by `fmt.Sprintf` or concatenation; a hand-written dynamic query binds every value as a parameter. *blocker*
- An identifier the caller chooses (a sort column, a direction) comes from an allow-list in code, never from the request as text. *blocker*
- An optional filter stays in sqlc as `sqlc.narg` with `IS NULL OR`; a query sqlc cannot express is a hand-written store method (fixed fragments or a builder such as `squirrel`, every value a parameter) with its own integration test, never an ORM. *major*
- No ORM, no generic repository, and no stand-in for Postgres in a test (SQLite, a fake driver): it passes where Postgres fails. *major*

## sqlc

- `sqlc.yaml` is version 2 with `sql_package: pgx/v5`, one `sql:` block and one output package per module, the goose directory as the schema, and `emit_pointers_for_null_types: true` so `pgtype` stays out of the domain. *major*
- No `emit_interface`: it generates one provider-side interface with every query. The consumer declares the two or three methods it calls. `Queries` is concrete and `New(db)` takes pgx's `DBTX`. *major*
- The output is generated and never edited; CI runs `sqlc diff`, which fails when a query or migration changed and the generated code did not. *blocker*
- Overrides name the domain's types: `uuid`, `timestamptz` and `pg_catalog.numeric` for money. The `db_type` follows the migration's spelling: `timestamptz` matches a column written `timestamptz`, `pg_catalog.timestamptz` one written `timestamp with time zone`, and a schema with both carries both. A `db_type` that matches nothing is silent: generate and read the output. *major*
- A parameter is never named after a SQL keyword (`references` does not parse). *minor*

## Migrations

- One stack owns the migrations. Where another app's tool owns them, sqlc's `schema:` points at its directory and Go writes none; goose takes over in one step, from a baseline of the live schema. *major*
- goose SQL files, versions zero-padded (`00001_…`), because sqlc reads files in lexicographic order and `10_` sorts before `9_`. *major*
- Forward-only in production: a mistake is a new migration, never an edit to an applied one. A change to a live table is expand, migrate data, contract, across releases, and each migration works with the previous release's code. *major*
- Constraints are named in the migration (`CONSTRAINT orders_reference_key UNIQUE …`): the store maps them by that name. *major*
- Migrations run from an operator verb (`<app> migrate`) or the goose image as a one-shot container before the rollout, never at app start: replicas race and a slow migration blocks every pod. *major*
- The migrator owns the tables; the app role has `SELECT`, `INSERT`, `UPDATE` and `DELETE` only. *major*

## Stores, errors and transactions

- Errors are mapped at the store: `pgx.ErrNoRows` becomes the module's `ErrNotFound`, and a `*pgconn.PgError` is read with `errors.As` by `Code` and `ConstraintName` (`23505` on a named constraint is a conflict, another constraint is not). Nothing above the store imports pgx or sees `pgx.ErrNoRows`. *major*
- Every store transaction goes through one `InTx(ctx, tenant, func(Tx) error)` over `pgx.BeginTxFunc`, which commits on `nil` and rolls back on an error. A store method is `InTx` plus a closure; there is no `Commit` to forget, and the function passes `ctx` to each query. *major*
- A transaction is never held around an outbound call, a queue publish or a long computation. A retry on `40001` or `40P01` runs only when the function has no effect outside the database. *major*
- Per-request session settings (the tenant or user id that row-level security reads) are set inside the transaction as its first statement, with `set_config(name, value, true)`: transaction-local, and Postgres resets it at commit or rollback. Never a session-level `SET`, or `set_config(…, false)`, on acquire with a reset on release: one missed reset hands one tenant's setting to the next request, and it breaks under transaction pooling. *blocker*
- Row-level security tables use `FORCE ROW LEVEL SECURITY`, and the app role is neither the owner nor `BYPASSRLS`. A query may still name the owner: the policy is the wall that holds when one forgets. *major*
- `COPY FROM` (sqlc `:copyfrom`) is never used on a table with row-level security: Postgres refuses it (`0A000`). A tenant table is bulk-filled with `INSERT … SELECT unnest(…) ON CONFLICT … DO NOTHING`; `CopyFrom` fills tables without a policy, such as the outbox. *major*
- A concurrent write uses a `version` column and `UPDATE … WHERE id = @id AND version = @version` as `:execrows`; zero rows is a conflict error, never a silent success. *major*
- No query inside a loop over rows: load children with one `WHERE id = ANY(@ids)` query, or send different statements in one round trip with `pgx.Batch`. *major*
- A paged read ends in a unique key (keyset: `WHERE (created_at, id) < (…) ORDER BY created_at DESC, id DESC`), on an index in that order. `OFFSET` is not used for deep pages, and the page size is clamped before it reaches the query. *major*
- A hand-written query reads with `pgx.CollectRows(rows, pgx.RowToStructByName[T])`, which closes the rows and checks `rows.Err`; a manual `rows.Next` loop closes the rows and checks `rows.Err()` (`rowserrcheck`). *major*
- A `timestamptz` read from pgx is in the local zone: the store calls `.UTC()`. *minor*
- An event row is inserted in the same transaction as the write that announces it (the outbox), and a relay job publishes it (`go-jobs.md`). *major*

## Money columns

- An amount is `BIGINT` minor units beside a `CHAR(3)` currency with `CHECK (currency ~ '^[A-Z]{3}$')`. A rate, a percentage or a fractional quantity is `NUMERIC(p,s)` with both numbers stated. Never `money`, `real` or `double precision`. *blocker for a float column*
- `sqlc.yaml` carries two overrides on **`pg_catalog.numeric`**, a bare `numeric` matches nothing and `pgtype.Numeric` stays with no warning: one to `github.com/shopspring/decimal` `Decimal`, one with `nullable: true` to `NullDecimal`. *major*
- Every `SUM(` in a `.sql` file is `COALESCE(SUM(x), 0)` and cast, `::bigint` for a `BIGINT` column or `::numeric(p,s)` for a `NUMERIC` one. sqlc types every `SUM` as `int64` whatever its argument, so an uncast or un-coalesced sum compiles and fails at run time (`cannot scan NULL into *int64` on no rows, `cannot convert … to integer` on a fraction), and `sqlc diff` does not catch it. *major; blocker for a total over a `numeric` column cast to `bigint` or left bare*
- No scan target is a float: pgx reads `numeric` into a `float64` if the target asks. *blocker*
- A figure is rounded in Go or in SQL, never both (`go-money.md`). *major*

## The integration lane

- A test that needs a real Postgres and the module's internals (the transaction helper, the session setting, each query with logic in it, the constraint mapping, the version conflict) is a Go test in `*_integration_test.go` behind `//go:build integration`, run by `go test -race -tags integration ./...`. HTTP and end-to-end tests are `qa-api-dotnet`'s. *major*
- It runs on the `testcontainers-go` postgres module, one container per package in `TestMain`, on a database that is not `postgres` (`Snapshot` and `Restore` connect to `postgres` to drop and re-create it). Migrate, create the app role and its grants, close every connection, `Snapshot` once; each test calls `Restore` and builds its own pool as the app role. *major*
- No `t.Parallel` in the lane: the tests share one database. A fault is a fixture object, not a branch in the test. *major*
- The default `go test ./...` never starts a container (a build tag, not `testing.Short()`), the lane never counts toward the unit floor, and `go vet -tags integration ./...` and `run.build-tags` in `.golangci.yml` cover the tagged files. *major*
