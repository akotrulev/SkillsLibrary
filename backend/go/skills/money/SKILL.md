---
name: money
description: Use when Go code holds, adds, splits, rounds, stores or sends money or a rate (Money, shopspring/decimal, sqlc numeric, JSON). Triggers "add a price field". Not for test mechanics (unit-testing).
disable-model-invocation: true
---

# Go — Money

Go has no decimal type (golang/go#19787 is open), its signed integers wrap on overflow without a panic, integer division truncates toward zero, and `encoding/json` turns a number into `float64` wherever the target is `any`. C# hides all three behind `decimal`; here the project owns a small `Money` type and one decimal library. Every figure and trap below was run on 2026-12-17 (Go 1.27.5, `postgres:18`); the type with its tests is `references/money-type.md`, the columns, `sqlc` and the wire are `references/decimal-postgres.md`. Money in telemetry is `opentelemetry`, test mechanics `unit-testing`, the table and the pool `persistence`.

## Version policy

Read `go.mod`; Go 1.27 primary, 1.26 supported (the type's tests pass on both). Read 2026-12-17: `shopspring/decimal` v1.6.0 (2026-10-18), `golang.org/x/text` v0.45.0, pgx v5.13.0, sqlc v1.31.1, oapi-codegen v2.9.0, rapid v1.3.0. A project already on `cockroachdb/apd` or `bojanz/currency` keeps it and applies the same rules.

## The representation

| What | Go | Postgres | JSON |
|---|---|---|---|
| An amount | `money.Money`: unexported `int64` minor units and a `Currency`, built by `money.New(minor, cur)` or `money.Parse("19.99", cur)`; compared with `==` | `BIGINT` minor units beside `CHAR(3)` with a `CHECK (currency ~ '^[A-Z]{3}$')` | `{"amountMinor":1999,"currency":"EUR"}` (`be-dotnet`'s `TotalMinor` shape) |
| A rate, percentage, FX rate, unit price finer than a minor unit, fractional quantity | `decimal.Decimal` | `NUMERIC(p,s)`, both stated | a string, `"0.0125"` |
| Never | `float32`, `float64`, `big.Float` | `money`, `real`, `double precision` | a number decoded into `any` |

Where a contract and a schema already exist, they decide; this skill covers both shapes.

## The worked figures

The tests assert these literals; a test never recomputes one.

| Case | Input | Result |
|---|---|---|
| Fee tier one, 1.25% | `10.00` EUR | `0.125` is `€0.13` half away from zero, `€0.12` half to even |
| Fee tier one | `19.99` EUR | `0.249875` is `€0.25` |
| Fee tier two, 1.00% | `1,500.00` EUR | `€15.00` |
| Refund of the same fee | `-10.00` EUR | `-€0.13` half away, `-€0.12` half even |
| 1.25% of a yen amount | `¥1500` | `18.75`: `¥19` half away, `¥18` toward zero |
| A three-way split | `100` minor units | `34, 33, 33`; of `-100`: `-34, -33, -33` |
| A split by `0:1:1` | `101` minor units | `0, 51, 50`: a zero ratio gets nothing |
| Division | `5 / 2` and `-5 / 2` minor units | half away `3`, `-3`; half even `2`, `-2` |
| Parse | `"19.99"` EUR, `"1500"` JPY, `"1.234"` KWD | `1999`, `1500`, `1234` minor units; `"1500.5"` JPY is an error |
| Overflow | `MaxInt64 + 1` | `ErrOverflow`, never a wrapped total |
| Mismatch | `EUR + JPY` | `ErrCurrencyMismatch` |

## The thirteen rules

| # | Rule | The trap, in one line | Where |
|---|---|---|---|
| 1 | **No float touches money**, as an intermediate or in a test | `price := 19.99; int64(price * 100)` is `1998` (the constant `int64(19.99 * 100)` is `1999`, so the variable is the trap); `decimal.NewFromFloat(price*100)` is `1998.9999999999998` | `shopspring_test.go` |
| 2 | **The currency carries the scale** | `currency.Standard.Rounding(unit)` returns `(scale, increment)`: JPY 0, EUR 2, KWD 3; `currency.Cash` has increments (CHF 5, DKK 50). `ParseISO` accepts `"eur"` and `XXX`, so `ParseCurrency` requires the upper-case code and refuses `XXX` | `currency.go` |
| 3 | **Arithmetic is checked** | Go wraps silently; `Add`, `Sub`, `MulInt` return `(Money, error)`, the product goes through `bits.Mul64`, the sum through a bound test. `Money` refuses `math.MinInt64`, so negating or taking a magnitude never overflows | `arithmetic.go` |
| 4 | **Every division names its rounding** | The spec: `-5 / 3` is `-1` and `-5 % 3` is `-2`. `DivInt(n, mode)`. `big.Int.Divide` (1.27) offers `Trunc`, `Floor`, `Round` (to nearest even) and `Ceil`, and no half away from zero, so `DivInt` works on `uint64` | `arithmetic.go`, `rounding.go` |
| 5 | **Rounded once, in one named function per business rule**, the mode in its signature | shopspring `Round` is half away, `RoundBank` half to even, `RoundHalfUp` does not exist, `DivRound` is half away. Postgres `round(numeric)` is half away, and a `NUMERIC(18,6)` column rounds an assignment too (`0.0000005` is stored as `0.000001`). Never in SQL and in Go for one figure; never twice | `rounding.go` |
| 6 | **A split sums to the whole** | `Allocate(ratios ...int)` and `Split(n)` floor each share through a 128-bit product and hand the leftover out one unit at a time to the parts with a non-zero ratio | `allocate.go` |
| 7 | **A rate is applied in decimal, then rounded once** | `Decimal()` is exact; `FromDecimal(d, cur, mode)` names a mode and checks it fits; `m.ApplyRate(rate, mode)` is both. `Decimal.IntPart()` wraps silently (`9223372036854775808` gives `-9223372036854775808`) | `decimal.go` |
| 8 | **`shopspring/decimal`, used safely** | Built from a string or an integer. `Div` reads the global `DivisionPrecision` (16 digits: `1/3` is `0.3333333333333333`): use `DivRound(d, places)` or `QuoRem`; a zero divisor panics; `1.0 == 1.00` is `false` where `Equal` is `true`; the package globals are never assigned; `RequireFromString` panics (tests and constants only); an exponent past `MaxDecodeExponent` (10,000) is refused | `shopspring_test.go` |
| 9 | **The zero value is invalid, and unknown is not zero** | `Money{}` has no currency and every operation on it fails. An optional amount is `*Money`. A required decimal missing from a body, or `null`, decodes to `0` unless its field is `*decimal.Decimal` | `wire_test.go` |
| 10 | **JSON and the contract** | `amountMinor` must be an integer: `19.99`, `1999.0`, `1e3` and `"1999"` are refused. oapi-codegen maps a bare `type: number` to `float32` (`16777217` becomes `16777216`): a `number` money field is a blocker | `wire_test.go` |
| 11 | **Postgres** | sqlc types every `SUM` as `int64` whatever the argument and Postgres returns `numeric` or `NULL`, so a total is `COALESCE(SUM(x), 0)::bigint` or `::numeric(18,6)`; two overrides on `pg_catalog.numeric`; pgx reads `numeric` into a `float64` if the target asks | `decimal-postgres.md` |
| 12 | **Tests** | Table tests on the literals above, one row per tier, branch, boundary and sign; a `rapid` property for the split and for parse and JSON round trips; a fuzz target on `Parse`; 90% of statements | `money-type.md` |
| 13 | **Telemetry and idempotency** | A write that moves money carries an idempotency key (`go-api.md`, `go-jobs.md`); telemetry is `opentelemetry` | those skills |

## The type

```go
type Money struct { minor int64; cur Currency }

func New(minor int64, cur Currency) (Money, error)
func Parse(text string, cur Currency) (Money, error)
func (m Money) Add(o Money) (Money, error)
func (m Money) MulInt(factor int64) (Money, error)
func (m Money) DivInt(divisor int64, mode Rounding) (Money, error)
func (m Money) Allocate(ratios ...int) ([]Money, error)
func (m Money) Decimal() decimal.Decimal
func (m Money) ApplyRate(rate decimal.Decimal, mode Rounding) (Money, error)
func FromDecimal(d decimal.Decimal, cur Currency, mode Rounding) (Money, error)
```

`Sub`, `Neg` and `Cmp` follow `Add`, and `Split(n)` follows `Allocate`. `Rounding` is `HalfAwayFromZero`, `HalfToEven`, `TowardZero` or `AwayFromZero`; its zero value is not a mode, so a caller who forgot to choose gets `ErrInvalidRounding`. The four lines that carry a decision are the `MinInt64` refusal in `New` (so `abs` and `Neg` stay safe), the 128-bit product in `MulInt`, its test and the 128-bit quotient in `Allocate`:

```go
if minor == math.MinInt64 { return Money{}, ErrOverflow }
high, low := bits.Mul64(magnitude(m.minor), magnitude(factor))
if high != 0 || low > maxMinor { return Money{}, ErrOverflow }
parts[i], _ = bits.Div64(high, low, total)
```

A business rule is one function that names its mode and nothing else rounds:

```go
func (s Schedule) Fee(amount money.Money) (money.Money, error) {
	return amount.ApplyRate(s.rateFor(amount), money.HalfAwayFromZero)
}
```

`Money` compares with `==` and `assert.Equal`; a `decimal.Decimal` compares with `Equal` or `Cmp`, never `==`, `reflect.DeepEqual` or `assert.Equal`. `Normalize()` (v1.6.0) gives equal decimals one representation.

## Postgres

```yaml
overrides:
  - db_type: "pg_catalog.numeric"
    go_type: { import: "github.com/shopspring/decimal", type: "Decimal" }
  - db_type: "pg_catalog.numeric"
    nullable: true
    go_type: { import: "github.com/shopspring/decimal", type: "NullDecimal" }
```

- **The `db_type` is `pg_catalog.numeric`.** A bare `numeric` matches nothing under v1.31.1 and `pgtype.Numeric` stays, with no warning; for `timestamptz` it is the other way round (`persistence`). Generate and read the output. With `emit_pointers_for_null_types: true` the nullable column is still `decimal.NullDecimal`, which the store maps to `*decimal.Decimal`.
- **pgx reads `NUMERIC` into `decimal.Decimal`, `decimal.NullDecimal` and a wide parameter (`12345678901234567890.123456789`) with no codec module** (through `sql.Scanner` and `driver.Valuer`): run against `postgres:18`. `jackc/pgx-shopspring-decimal` has no release since 2022 and its codec accepts floats; it is not used. A `NULL` into a plain `Decimal` is an error that says to use `NullDecimal`; `NaN` is refused.
- **A sum is cast, always.** sqlc v1.31.1 generates `int64` for `SUM(amount_minor)`, for `SUM(amount_minor)::bigint` and for `SUM(rate)`: they compile and fail at run time (`cannot scan NULL into *int64` on no rows; `cannot convert … to integer` on a fraction). Only `COALESCE(SUM(amount_minor), 0)::bigint` (an `int64`) and `COALESCE(SUM(rate), 0)::numeric(18,6)` (a `decimal.Decimal`) are right. `sqlc diff` does not catch the others; the integration test does.
- **A `BIGINT` total past `2^53` round-trips**: `9007199254740993 + 2` read back as `9007199254740995`, which no `float64` holds.
- **Scale is the column's.** `NUMERIC(18,6)` reads back with six places and `String()` trims them (`0.012500` prints `0.0125`; `StringFixed(6)` keeps them).

## The wire

```yaml
Money:
  type: object
  required: [amountMinor, currency]
  x-go-type: money.Money
  x-go-type-import: { path: example.com/ledger/internal/money }
  properties:
    amountMinor: { type: integer, format: int64 }
    currency: { type: string, pattern: '^[A-Z]{3}$' }
Rate:
  type: string
  pattern: '^-?[0-9]+(\.[0-9]+)?$'
  x-go-type: decimal.Decimal
  x-go-type-import: { path: github.com/shopspring/decimal }
```

The generated structs hold `money.Money`, so its `UnmarshalJSON` runs and requires both fields. A **required** decimal field uses `x-go-type: '*decimal.Decimal'`: a missing or `null` value is `nil` and the constructor refuses it, where a plain `decimal.Decimal` becomes `0` without an error. A decimal encodes as a string; the decoder also accepts a bare number and reads its text exactly (`0.1234567890123456789` survives), so the contract's `pattern` and the constructor are what stop a number on the wire. `type: integer` without `format` is `int`.

## Rules

The standards are the be-go rule files `go.md` and `go-money.md`: the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where they and this skill disagree, the rule files win. Float money is a **blocker**; a hard-coded `100`, an unnamed rounding and an unchecked total are **major**.

## Generation steps

1. Read `go.mod`, the contract, the schema and any money type already present: reuse it, never add a second
2. Decide what each figure is (table above); name the rounding mode of every division and every rate
3. Copy `references/money-type.md` into `internal/money`, rename the module, keep every test
4. Write the column, the two overrides and the casted sums (`references/decimal-postgres.md`); run `go tool sqlc generate`
5. Write the business rule's test from the case's worked example, then the function that names its rounding
6. Verify: `go vet ./...`, `go test -race -shuffle=on -count=1 ./...`, D5's three commands over `internal/money` (≥ 90%), `go test -race -tags integration ./...` beside Postgres

## Validation

- [ ] No `float32`/`float64`/`NewFromFloat`/`InexactFloat64`/`IntPart` on a money path; no `money`, `real` or `double precision` column
- [ ] Every `SUM` in a `.sql` file is `COALESCE(…, 0)` and cast; both overrides are on `pg_catalog.numeric`
- [ ] Every division and every rate names its `Rounding`; one function per business rule
- [ ] A split's parts sum to the whole (a `rapid` property); a currency mismatch and an overflow are tested
- [ ] A required decimal in a contract is `*decimal.Decimal`; no `number` money field
- [ ] Coverage over the money files is ≥ 90% of statements

Read 2026-12-17: `github.com/shopspring/decimal` (the package page and the v1.6.0 source), `golang.org/x/text/currency`, `math/bits`, `math/big` (`Int.Divide`, `Trunc`, `Floor`, `Round`, `Ceil`), `go.dev/ref/spec` ("Integer overflow", "Integer operators"), `pgtype` (pgx v5), sqlc's "Overriding types" (v1.31.1), oapi-codegen's `docs/extensions.md` (`x-go-type`) and README, Postgres 18 "Aggregate Functions" and "Numeric Types".
