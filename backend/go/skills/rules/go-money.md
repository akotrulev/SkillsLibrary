---
paths:
  - "**/money/**/*.go"
  - "**/*money*.go"
---

<!-- be-go rules v1 (2026-12-17): money. Installed by /be-go:rules; step 5 adds every folder where this project computes an amount, a fee, a price or a total. Checked on Go 1.27.5 with shopspring/decimal v1.6.0, pgx v5.13.0, sqlc v1.31.1, oapi-codegen v2.9.0 and postgres:18. -->

# Money in Go

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. Go has no decimal type, its signed integers wrap on overflow without a panic, integer division truncates toward zero, and `encoding/json` turns a number into `float64` wherever the target is `any`. So the project owns a small `Money` type (`int64` minor units and a currency, in `internal/money`) and uses one decimal library, `shopspring/decimal`, for rates, prices finer than a minor unit and fractional quantities. A project already on `cockroachdb/apd` or `bojanz/currency` keeps it and applies the same rules. Where a contract and a schema already exist, they decide the shape.

**A float on a money path is a blocker. A hard-coded `100`, an unchecked total and a rounding that is not named are major.**

## The thirteen rules

1. **No float touches money**, as an intermediate or in a test: no `float32`, `float64` or `big.Float` holding an amount or a rate, no `decimal.NewFromFloat*`, no `Decimal.InexactFloat64` or `Float64`. `price := 19.99; int64(price * 100)` is `1998`. *blocker*
2. **The currency carries the scale.** The scale and the increment come from `currency.Standard.Rounding(unit)` of `golang.org/x/text/currency` (JPY 0, EUR 2, KWD 3; `currency.Cash` for cash rounding), never a hard-coded `100`, `2` or `1e2`. Arithmetic on two currencies returns an error. `Money` is built from an upper-case ISO code, and `XXX` is refused. *major*
3. **Arithmetic is checked.** `Add`, `Sub` and `MulInt` return `(Money, error)`, because Go wraps silently and the standard library has no checked operation; a wide intermediate goes through `math/bits.Mul64` or `math/big`. Outside the `Money` type, no `+`, `-` or `*` on raw `int64` minor units. *major*
4. **Every division names its rounding.** `-5 / 3` is `-1` and `-5 % 3` is `-2`, so a refund rounds differently from a charge unless the mode is explicit. No `/` or `%` on an amount; `DivInt(n, mode)`. *major*
5. **Rounded once, in one named function per business rule**, with the mode in its signature. `Round` is half away from zero, `RoundBank` half to even, `DivRound` half away, and `RoundHalfUp` does not exist. Never rounded again downstream, and never in SQL and in Go for the same figure (Postgres `round(numeric)` is half away, and a `NUMERIC(18,6)` column rounds on assignment). *major*
6. **A split sums to the whole.** `Allocate(ratios ...int)` and `Split(n)` hand the leftover minor units out one at a time; a share is never `total / n`. *blocker when a split loses or invents a minor unit; major otherwise*
7. **A rate is applied in decimal, then rounded once** to the currency's scale: `ApplyRate(rate, mode)`, or `Decimal()` then `FromDecimal(d, cur, mode)`. `Money` to `Decimal` is exact; `Decimal` to `Money` always names a mode and checks the range. `Decimal.IntPart()` wraps silently. *major*
8. **`shopspring/decimal`, used safely.** A decimal is built from a string or an integer (`NewFromString`, `NewFromInt`, `New`). `Div` reads the mutable global `DivisionPrecision`, so division is `DivRound(d, places)` or `QuoRem`, and a zero divisor is checked first because it panics. The package globals (`DivisionPrecision`, `MarshalJSONWithoutQuotes`, `MaxDecodeExponent` and the rest) are never assigned. Decimals are compared with `Equal` or `Cmp`, never `==`, `reflect.DeepEqual` or `assert.Equal` (`1.0` and `1.00` are equal and not identical). `RequireFromString` panics, so it is for tests and package-level constants only. One decimal library per module. *major; blocker for `NewFromFloat*` and for an assignment to a package global*
9. **The zero value is invalid, and unknown is not zero.** `Money{}` has no currency and every operation on it fails. An optional amount is a `*Money`; a required one missing from the request fails the decode and never becomes `0`. `Money` refuses `math.MinInt64`, the one `int64` whose negation and magnitude overflow, so `Neg` and the 128-bit helpers need no special case. *major*
10. **JSON and the contract.** Typed fields only; `Money` and `Currency` implement their marshalling once, and `amountMinor` accepts an integer only (`19.99`, `1999.0`, `1e3` and `"1999"` are refused). A money value is never decoded into `any`. The OpenAPI shapes are `go-contracts.md`; a `type: number` money field is a blocker. *blocker*
11. **Postgres.** `BIGINT` minor units beside a `CHAR(3)` currency, `NUMERIC(p,s)` for the rest, two sqlc overrides on `pg_catalog.numeric`, every `SUM(` as `COALESCE(SUM(x), 0)` and cast, no scan target a float. The columns and the cast are `go-persistence.md`. *blocker for a float column or scan target, and for a total over a `numeric` column cast to `bigint` or left bare; major otherwise*
12. **Tests.** Every calculation is table-tested against the literal figures of the test case's worked example. The floor is 90% of statements over the money files. Details below and in `go-tests.md`. *major*
13. **Telemetry and idempotency.** On a span, money is `int64` minor units plus the currency; a total is an `Int64Counter` of minor units per currency; never a float and never a metric attribute. A write that moves money carries an idempotency key (`go-api.md`, `go-jobs.md`). *blocker for a money write with no key; major otherwise*

## Three traps the checked runs settled

- **A sum is cast, always.** sqlc v1.31.1 generates `int64` for `SUM(amount_minor)`, for `SUM(amount_minor)::bigint` and for `SUM(rate)` over a `numeric` column, whatever Postgres returns. They compile and fail at run time. Only `COALESCE(SUM(amount_minor), 0)::bigint` (an `int64`) and `COALESCE(SUM(rate), 0)::numeric(18,6)` (a `decimal.Decimal`) are right, and the override's `db_type` is `pg_catalog.numeric`. *major; blocker for a `numeric` total cast to `bigint` or left bare*
- **A required decimal in a contract is `x-go-type: '*decimal.Decimal'`.** The plain form generates a non-pointer `Decimal`, and a missing or `null` field decodes to `0` with no error. The handler and the constructor take the pointer and report a `nil` as a field error. `Money` needs nothing: it requires both fields in `UnmarshalJSON`. *blocker*
- **`Money` refuses `math.MinInt64`** in `New` and in every result, so the amount `-92233720368547758.08` EUR cannot exist, and no operation special-cases the minimum. *major*

## Tests of money

- The expected value is a literal from the worked example of the test case: a fee of `0.125` on `10.00` EUR is `0.13` half away from zero and `0.12` half to even; a three-way split of `100` minor units is `34, 33, 33`, and of `-100` is `-34, -33, -33`. Never a second formula, a `*Calculator` or the rate table copied into the test. *major*
- Table rows per tier, branch, boundary and sign: a negative refund, zero, one minor unit, the largest amount, a currency with no minor unit (JPY) and one with three (KWD). *major*
- A `rapid` property for "a split sums to the whole" and for parse and JSON round trips; a fuzz target on `Parse`, its corpus committed. *minor*
- 90% of statements over the money files, measured as `go-tests.md` states. *major*
- A `moneytest` package builds `Money` from literals (`Of`, `Parts`, `Total`), and tests never build a `Money` from a float. *minor*
- A `Money` compares with `==` (and `assert.Equal`); a `decimal.Decimal` compares with `Equal` or `Cmp`. *major*

## Enforced by the build

`go-lint.md` carries the rows; the money ones are:

- `forbidigo` bans `decimal.NewFromFloat`, `NewFromFloat32` and `NewFromFloatWithExponent`, and the methods `InexactFloat64`, `Float64` and `IntPart` (it wraps silently), outside tests, and `Div` in favour of `DivRound` or `QuoRem` (it reads `DivisionPrecision`). A conversion from a decimal goes through `money.FromDecimal`, which checks the range.
- `reassign` catches an assignment to `decimal.DivisionPrecision` and the other package globals.
- `depguard` allows one decimal library.

## Validation

- No `float32`, `float64`, `NewFromFloat`, `InexactFloat64` or `IntPart` on a money path; no `money`, `real` or `double precision` column.
- Every `SUM` in a `.sql` file is `COALESCE(…, 0)` and cast; both overrides are on `pg_catalog.numeric`.
- Every division and every rate names its `Rounding`; one function per business rule.
- A split's parts sum to the whole (a `rapid` property); a currency mismatch and an overflow are tested.
- A required decimal in a contract is `*decimal.Decimal`; no `number` money field.
- Coverage over the money files is at least 90% of statements.
