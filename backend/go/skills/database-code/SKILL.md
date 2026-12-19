---
name: persistence
description: Use when writing Go persistence on Postgres (pgx pool, sqlc queries, goose migrations, transactions, store tests). Triggers "add a Go query", "set up pgx". Not for raw SQL tuning (postgresql).
disable-model-invocation: true
---

# Go — Persistence with pgx, sqlc and goose

The default is **`pgx` v5 and its pool, SQL you write in `.sql` files that `sqlc` compiles to typed Go, and `goose` for forward-only SQL migrations**, on Postgres (`data/postgresql`). No ORM, no generic repository, and no in-memory stand-in for Postgres: SQLite or a fake driver passes where Postgres fails. A project already on `sqlx`, `database/sql` or an ORM keeps it. The whole module, tested against `postgres:18` on 2026-12-17, is in `references/persistence-module.md`; this file shows the parts that carry a decision. Design is `patterns`, the service skeleton `patterns-apply`, money columns `money`, the outbox relay `concurrency`.

## Version policy

Read `go.mod`. Read from `proxy.golang.org` on 2026-12-17: pgx v5.13.0 (Go 1.25), goose v3.30.2 (1.26), sqlc v1.31.1 (pinned; regenerate on every upgrade), `otelpgx` v0.14.0 (1.25), testcontainers-go v0.45.0 (1.26), `backoff/v5` v5.0.3. A `go 1.26` line takes all of them; a lower one pins older releases and is flagged. `go get` rewrites the `go` line when a dependency needs a newer Go: diff `go.mod` after every one. Ids are the standard library's `uuid` on a `go 1.27` line, `github.com/google/uuid` on 1.26 (the sqlc override changes the import). This ran on Postgres 18.7.

## Inputs needed

1. The schema (the spec's `## Data model` or `data-architect`), the module owning each table, and whether isolation is row-level security
2. Who runs migrations: an operator verb or the goose image. Never app start

## Layout

```
migrations/           goose SQL, zero-padded (00001_…), and embed.go
sqlc.yaml             one sql: block per module
internal/postgres/    NewPool, Migrate: the only package that builds a pool
internal/<module>/    the store (Store, InTx, mapError), domain types, service; queries/ holds its .sql
internal/<module>/internal/<module>db/   sqlc output: generated, never edited
```

## The pool

One `pgxpool.Pool`, built in `main` from `pgxpool.ParseConfig`, closed after the server. Every query takes the request's context; a caller waiting for a connection waits until its context ends, so every call carries a deadline.

```go
poolConfig.MaxConns = cfg.MaxConns
poolConfig.ConnConfig.RuntimeParams["statement_timeout"] = strconv.FormatInt(cfg.StatementTimeout.Milliseconds(), 10)
poolConfig.ConnConfig.Tracer = otelpgx.NewTracer()
poolConfig.AfterConnect = func(ctx context.Context, conn *pgx.Conn) error {
	return registerTypes(ctx, conn, cfg.Types)
}
poolConfig.PrepareConn = func(_ context.Context, conn *pgx.Conn) (bool, error) {
	return onPrimary(conn), nil
}
```

- **`statement_timeout` is a startup parameter: `ConnConfig.RuntimeParams`.** The server applies it from a connection's first statement, with no extra round trip. Tested: `SHOW statement_timeout` on two connections, and `pg_sleep(5)` dies with `57014`. `SET` in `AfterConnect` also works, at a statement per new connection; `ALTER ROLE … SET statement_timeout` moves it into the database. Behind PgBouncer a startup parameter outside its tracked list is an error unless `ignore_startup_parameters` names it.
- **`AfterConnect` registers types**: `LoadType` and `RegisterType` for each enum your migrations created, and its array type (`_name`). Unregistered, a `[]OrderStatus` argument fails with `unable to encode` (a plain `[]string` happens to work). Migrations run before the app starts, so the types exist; a migration pool passes none.
- **`PrepareConn` checks a connection out** (`BeforeAcquire` is deprecated, and ignored when both are set). `false, nil` destroys the connection and acquires another. `onPrimary` reads the `in_hot_standby` parameter status, which costs no round trip, so a connection that landed on a standby after a failover is dropped. A primary is accepted; on a real hot standby every connection is dropped and `NewPool` fails.
- **Size** is a budget: `replicas × MaxConns` stays under the server's `max_connections` minus headroom.
- **`NewPool` pings**, so a bad URL ends `main`, not the first request. Readiness is `pool.Ping` (`Dependencies.Ready` in `patterns-apply`'s `run`; the diff is in the reference). The URL is a required secret (`required,notEmpty`, no default), read in `main` only.

## sqlc

`sqlc.yaml` is version 2 with `sql_package: pgx/v5`, one `sql:` block and one output package per module (`internal/<module>/internal/<module>db`).

- **The goose directory is the schema** (`schema: migrations`). sqlc reads `-- +goose Up`, ignores `Down`, and reads files in lexicographic order, so versions are zero-padded: `10_` sorts before `9_`.
- **`emit_pointers_for_null_types: true`** gives a nullable column `*string`, so `pgtype` stays out of the domain. `pgx/v5` maps `uuid` and `timestamptz` to `pgtype` types by default; two `overrides` (`db_type: uuid` to `uuid.UUID`, `db_type: timestamptz` to `time.Time`) name the domain's types. The `db_type` is `timestamptz`: the docs' `pg_catalog.` prefix did not match under v1.31.1 (checked by generating).
- **No `emit_interface`.** It generates one provider-side interface with every query; the consumer declares the two or three methods it calls (`patterns`). `Queries` is concrete and `New(db)` takes pgx's `DBTX`.
- Run `go tool sqlc generate` (`go get -tool github.com/sqlc-dev/sqlc/cmd/sqlc@v1.31.1`) or the `sqlc/sqlc:1.31.1` image: the output was byte-identical. **CI runs `sqlc diff`**, which fails when a query or migration changed and the generated code did not. A parameter named `references` is a SQL keyword and does not parse.

```sql
-- name: ChangeOrderStatus :execrows
UPDATE orders SET status = @status, version = version + 1
WHERE id = @id AND version = @version;
```

## Migrations

goose SQL files, **forward-only in production**: a mistake is a new migration, never an edit to an applied one. A change to a live table is expand, migrate data, contract, across releases (`data/_shared/migrations`). The migrator owns the tables; the app role has `SELECT, INSERT, UPDATE, DELETE` only.

`goose.NewProvider(goose.DialectPostgres, stdlib.OpenDBFromPool(pool), migrations)` takes the `embed.FS` (`migrations/embed.go`), so the binary carries the files; `provider.Up(ctx)` applies them (`Migrate`, in the reference). It runs from an operator verb (`<app> migrate`) or from the goose image as a one-shot container before the rollout: `docker run --rm --network net -v "$PWD/migrations":/migrations ghcr.io/pressly/goose:v3.30.2 -dir /migrations postgres "$MIGRATE_URL" up` (applied both migrations on `postgres:18`). **Never at app start**: replicas race and a slow migration blocks every pod. Each migration works with the previous release's code.

## Errors are mapped at the store

```go
func mapError(err error) error {
	if errors.Is(err, pgx.ErrNoRows) {
		return ErrNotFound
	}
	if pgErr, ok := errors.AsType[*pgconn.PgError](err); ok && pgErr.Code == uniqueViolation && pgErr.ConstraintName == referenceConstraint {
		return ErrDuplicateReference
	}
	return err
}
```

`pgx.ErrNoRows` becomes the module's `ErrNotFound`. A `*pgconn.PgError` is read with `errors.As` (`errors.AsType` from 1.26) by `Code` and `ConstraintName`: `23505` on the named constraint is `ErrDuplicateReference`; another constraint is not. **Name constraints in the migration** (`CONSTRAINT orders_reference_key UNIQUE …`): the mapper matches that string. The sentinel replaces the cause, so nothing above the store imports pgx or sees `pgx.ErrNoRows` (tested). Unmapped errors keep their chain, wrapped with what was attempted; the HTTP mapper answers them `500`.

## Transactions

```go
func (s *Store) InTx(ctx context.Context, tenant TenantID, fn func(Tx) error) error {
	return mapError(s.run(ctx, tenant, pgx.TxOptions{}, fn))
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
```

- **`pgx.BeginTxFunc` already commits on nil and rolls back on an error**; the module wraps it once as `InTx`, which hands the function a `Tx` (the generated `*Queries` bound to the transaction, plus `db` for a hand-written query) and maps the error on the way out. A store method is `InTx` plus a closure; there is no `Commit` to forget.
- **`ctx` reaches only `BEGIN`, `COMMIT` and `ROLLBACK`** (the `BeginTxFunc` docs). The function passes it to each query, or the work outlives the request.
- **Never around an outbound call**, a queue publish or a long computation: it pins a connection and holds row locks.
- **Retry on `40001` and `40P01` only when the function has no effect outside the database** and reads what it decides on inside the transaction. `InTxRetrying` (three tries, 20 ms backoff from `backoff/v5`, `backoff.Permanent` for any other error) was tested with a real `40001` (a second connection commits the row mid-transaction, `RepeatableRead`) and a real `40P01` (each of two transactions waits on the other's row): the second try re-reads and commits. An ordinary error runs once.

**Per-request session settings.** The tenant or user id that row-level security reads is set **inside the transaction**, as the first statement of `run`: `SELECT set_config('app.tenant_id', @tenant_id::text, true)` (a sqlc `:exec` query). The `true` makes it transaction-local, and Postgres resets it at commit or rollback (`is_local`, Postgres docs). On 18.7 the connection then reads `''`, and a policy `tenant_id = current_setting('app.tenant_id', true)` lets no row through.

**The form to avoid**: a session-level `SET` (or `set_config(…, false)`) on acquire, reset on release. One missed reset (a panic between, a connection that dies, a release that never runs) hands one tenant's setting to the next request, and it breaks under transaction-level pooling. Run with `false`, the tests fail: the connection reads `acme` after the transaction and `count(*)` sees `1` row with no tenant.

Row-level security does not apply to superusers or `BYPASSRLS` roles, and to the table owner only with `FORCE ROW LEVEL SECURITY` (Postgres docs): the app role is neither, and the tests connect as it. A query for one owner's rows may still name the owner; the policy is the wall that holds when one forgets.

## Writes

- **Optimistic concurrency**: a `version` column and `UPDATE … WHERE id = @id AND version = @version` as `:execrows`; zero rows is `ErrVersionConflict` (`409` or `412`). A missing row and a stale one look alike: read it first in the same transaction when the API must tell `404` from `409`. A refused state transition is checked in the domain before the update.
- **Bulk**: `CopyFrom` is fastest (sqlc's `:copyfrom`), **but Postgres refuses `COPY FROM` on a table with row-level security** (`0A000`; the `COPY` docs say so; reproduced). So a tenant table is filled with `INSERT … SELECT unnest(@ids::uuid[]), @tenant_id::text, unnest(@order_references::text[]) … ON CONFLICT ON CONSTRAINT … DO NOTHING` (`:execrows` returns what was new; sqlc cannot parse `FROM unnest(a, b) AS t(…)`), and `CopyFrom` fills tables without RLS, such as the outbox.
- **N+1**: load the children of many parents with one `WHERE id = ANY(@ids::uuid[])` query. Different statements in one round trip are a `pgx.Batch`; sqlc generates it for `:batchone`, `:batchmany` and `:batchexec`, each result arriving in a callback with its own error (a missing row is `pgx.ErrNoRows` there, mapped at the exit). A query inside a loop over rows is the finding.

## Reads

- **Keyset pagination** ending in a unique key: `WHERE (created_at, id) < (@after_created_at::timestamptz, @after_id::uuid) ORDER BY created_at DESC, id DESC LIMIT @page_size`, on an index in that order. `OFFSET` scans and discards rows. The first page has no cursor, so the module defines `FirstPage()` (far-future time, `uuid.Max()`) and `Order.Cursor()` returns the next. The page size is clamped before it reaches the query.
- **A hand-written query** (a dynamic report sqlc cannot express) uses `pgx.CollectRows(rows, pgx.RowToStructByName[StatusCount])`, which closes the rows and checks `rows.Err`. The struct's field names match the column names.
- **Types at the store**: an enum is a generated defined string, converted to the domain's. `pgx` returns `timestamptz` in the local zone, so the store calls `.UTC()`, or `assert.Equal` disagrees with `time.Date(…, time.UTC)`.
- **The outbox**: the event row is inserted in the same transaction as the write (`PlaceWithEvent`; a refused order leaves no event: tested), and a relay publishes it (`concurrency`).

## The integration lane

Tests that need a real Postgres and the module's internals (the transaction helper, the session setting, each query with logic in it, the constraint mapping, the version conflict) are Go tests behind `//go:build integration`, in `*_integration_test.go`, run by `go test -race -tags integration ./...`. HTTP and end-to-end tests stay with `qa-api-dotnet`. The tag hides these files from `go vet`, gopls and the linter until each is told: `go vet -tags integration ./...`, `run: build-tags: [integration]` in `.golangci.yml` (checked on v2.16.0), gopls `buildFlags`.

- **`testcontainers-go`'s postgres module**, one container per package in `TestMain`: `tcpostgres.Run(ctx, "postgres:18", WithDatabase("orders_test"), WithSQLDriver("pgx"), BasicWaitStrategies())`. **The database is never `postgres`**: `Snapshot` and `Restore` connect to `postgres` to drop and re-create it, which they cannot do to the database they are connected to. Migrate, create the app role and its grants, close every connection (`CREATE DATABASE … TEMPLATE` refuses a source in use), `Snapshot` once; each test calls `Restore` and builds its own pool as the app role. `TestMain` ends with `testcontainers.TerminateContainer`.
- **No `t.Parallel`**: the tests share one database; each starts from the snapshot, so any order passes.
- **A fault is a fixture object**, not a branch in the test: `racingStatusChange.Run` commits a rival change on its first attempt, and the test body is `store.InTxRetrying(…, race.Run)` and two assertions.
- **CI needs Docker.** The default `go test ./...` never starts a container (a tag, not `testing.Short()`). Inside a `golang` container, mounting `/var/run/docker.sock` was enough to start `postgres:18`. It does not count toward the unit coverage floor.

## Rules

The standards are the be-go rule files: the project's copy in `.claude/rules/be-go/` (`go.md`, `go-persistence.md`, `go-tests.md`), or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Read `go.mod`, the migrations, `sqlc.yaml` and the store; match the project's layout over these defaults
2. Write the migration (zero-padded, named constraints, enums before use) and the app role's grants
3. Write the queries, run `sqlc generate`, write each store method as `InTx` plus a closure; wire `NewPool` and the store in `main`, enums in `Config.Types`
4. Integration-test each query with logic, each mapped error and each version check; unit-test the logic around them (`unit-testing`)

## Validation

- `go build ./...`, `go vet ./...`, `go vet -tags integration ./...`, `golangci-lint run`
- `sqlc diff` and `go mod tidy -diff` clean; the `go` line unchanged
- `go test -race -shuffle=on -count=1 ./...` with no container, then the same with `-tags integration`

Read 2026-12-17: pgx v5 `pgxpool.Config`, `BeginTxFunc`, `CollectRows`, `pgconn.PgError` (pkg.go.dev and the v5.13.0 source), the sqlc v1.31.1 configuration, overrides, goose and query-annotation pages, goose v3 `NewProvider`, the testcontainers-go postgres module (v0.45.0 source), PgBouncer `ignore_startup_parameters`, Postgres 18 `COPY`, row security and `set_config`.
