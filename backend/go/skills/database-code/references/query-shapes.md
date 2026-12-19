# Query shapes, override spellings and foreign migrations

Checked by generating with sqlc v1.31.1 on 2026-12-19.

## The `db_type` follows the migration's spelling

A column written `timestamptz` matches `db_type: timestamptz` only; one written `timestamp with time zone` (Drizzle, `pg_dump`, EF Core) matches `pg_catalog.timestamptz` only. An override that matches nothing is silent and leaves `pgtype.Timestamptz`, so a schema with both spellings carries both, each with its `nullable: true` twin:

```yaml
overrides:
  go:
    overrides:
      - db_type: timestamptz
        go_type: { import: time, type: Time }
      - db_type: pg_catalog.timestamptz
        go_type: { import: time, type: Time }
      - db_type: pg_catalog.timestamptz
        nullable: true
        go_type: { import: time, type: Time, pointer: true }
```

Generate and read `models.go` after adding one.

## Queries that change shape

Stay in sqlc for as long as one statement can say it; leave it for a hand-written query, never for an ORM.

- **An optional filter**: `WHERE (sqlc.narg('status')::text IS NULL OR status = sqlc.narg('status'))`. The method takes a `*string`, and `nil` drops the filter (generated under v1.31.1).
- **A sort the caller picks**: one `CASE` per choice in `ORDER BY`, keyed on a parameter the handler has checked against an allow-list: `ORDER BY CASE WHEN @sort::text = 'name' THEN name END, CASE WHEN @sort::text = 'created' THEN created_at END DESC, id` (generated: `sort string`). Each `CASE` defeats an index on that column; a sort that must use one is its own query.
- **Filters that combine beyond that** (an admin search, a report with optional joins): a hand-written method on the store, built from fixed SQL fragments, or with a builder such as `squirrel` (`PlaceholderFormat(sq.Dollar)`), and read with `pgx.CollectRows`. Every value is a `$n` parameter and every identifier comes from an allow-list in code. It gets the same integration tests as a generated query.

## Migrations another stack owns

When another stack owns the migrations (a Go service ported beside, or out of, an app whose TypeScript, .NET or Java tool still migrates the database), there is no goose: `schema:` points at that tool's migration directory, Go writes no migration, and the override spellings follow that tool's output (Drizzle writes `timestamp with time zone`). sqlc read 150 Drizzle migrations this way, `--> statement-breakpoint` comments included. One owner at a time: goose takes over in one step, when the other stack stops migrating, from a baseline of the live schema.
