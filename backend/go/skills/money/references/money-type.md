# Money in Go — the `Money` type and its tests

Compiled and tested on `golang:1.27` (go1.27.5) on 2026-12-17; the type and its tests also pass on `golang:1.26` (go1.26.12, `GOTOOLCHAIN=local`, `go 1.26` line). Module path `example.com/ledger`; change it to the project's. The package is `internal/money`; its test-support package is `internal/money/moneytest` (a role name, the way `orderstest` is). Dependencies: `github.com/shopspring/decimal` v1.6.0, `golang.org/x/text` v0.45.0, testify v1.12.1, `pgregory.net/rapid` v1.3.0. The Postgres side and the wire shapes are `decimal-postgres.md`; the rules and their traps are `SKILL.md`.

Copy the type whole, then rename. It is about 430 lines because each part earns its place: the currency owns its scale, every operation is checked, every division names its rounding, a split sums to the whole, and the zero value is refused.

Contents:

- The type
- The tests
- The commands that proved it

## The type

What each file is for: `currency.go` the ISO code and its scale from `golang.org/x/text/currency`; `money.go` the type, `New`, `Parse`, `String` and the sentinel errors; `arithmetic.go` the checked operations; `rounding.go` the named modes; `decimal.go` the conversions to and from `decimal.Decimal`; `allocate.go` the split; `json.go` the wire shape.

### `internal/money/currency.go`

```go
package money

import (
	"fmt"

	"golang.org/x/text/currency"
)

type Currency struct {
	code  string
	scale int
}

func ParseCurrency(code string) (Currency, error) {
	unit, err := currency.ParseISO(code)
	if err != nil || unit == currency.XXX || unit.String() != code {
		return Currency{}, fmt.Errorf("%w: %q", ErrInvalidCurrency, code)
	}
	scale, _ := currency.Standard.Rounding(unit)
	return Currency{code: code, scale: scale}, nil
}

// RequireCurrency panics on a bad code: for package-level variables and tests only.
func RequireCurrency(code string) Currency {
	parsed, err := ParseCurrency(code)
	if err != nil {
		panic(err)
	}
	return parsed
}

func (c Currency) String() string { return c.code }

func (c Currency) Scale() int { return c.scale }

func (c Currency) IsZero() bool { return c == Currency{} }

func (c Currency) MarshalText() ([]byte, error) {
	if c.IsZero() {
		return nil, ErrInvalidCurrency
	}
	return []byte(c.code), nil
}

func (c *Currency) UnmarshalText(text []byte) error {
	parsed, err := ParseCurrency(string(text))
	if err != nil {
		return err
	}
	*c = parsed
	return nil
}
```

### `internal/money/money.go`

```go
// Package money holds amounts as int64 minor units beside their currency.
// The zero Money has no currency and every operation on it fails.
package money

import (
	"errors"
	"fmt"
	"math"
	"strconv"
	"strings"
)

var (
	ErrInvalidCurrency  = errors.New("money: invalid currency")
	ErrInvalidAmount    = errors.New("money: invalid amount")
	ErrCurrencyMismatch = errors.New("money: currency mismatch")
	ErrOverflow         = errors.New("money: amount overflows int64 minor units")
	ErrDivisionByZero   = errors.New("money: division by zero")
	ErrInvalidRatios    = errors.New("money: ratios must be non-negative with a positive sum")
	ErrInvalidRounding  = errors.New("money: rounding mode not named")
)

const maxMinor = math.MaxInt64

type Money struct {
	minor int64
	cur   Currency
}

// New refuses math.MinInt64 so that negating or taking the magnitude of any Money cannot overflow.
func New(minor int64, cur Currency) (Money, error) {
	if cur.IsZero() {
		return Money{}, ErrInvalidCurrency
	}
	if minor == math.MinInt64 {
		return Money{}, ErrOverflow
	}
	return Money{minor: minor, cur: cur}, nil
}

// Parse reads a plain decimal string ("19.99", "-5", "1500") with at most the currency's scale of
// fractional digits. No sign other than "-", no exponent, no separators.
func Parse(text string, cur Currency) (Money, error) {
	if cur.IsZero() {
		return Money{}, ErrInvalidCurrency
	}
	digits, negative := strings.CutPrefix(text, "-")
	whole, fraction, hasPoint := strings.Cut(digits, ".")
	if !isDigits(whole) || (hasPoint && (!isDigits(fraction) || len(fraction) > cur.scale)) {
		return Money{}, fmt.Errorf("%w: %q", ErrInvalidAmount, text)
	}
	padded := whole + fraction + strings.Repeat("0", cur.scale-len(fraction))
	if negative {
		padded = "-" + padded
	}
	minor, err := strconv.ParseInt(padded, 10, 64)
	if err != nil {
		return Money{}, fmt.Errorf("%w: %q", ErrOverflow, text)
	}
	return New(minor, cur)
}

func isDigits(text string) bool {
	return text != "" && strings.Trim(text, "0123456789") == ""
}

func (m Money) Minor() int64 { return m.minor }

func (m Money) Currency() Currency { return m.cur }

// String is the canonical text Parse reads back; a Money with no currency has none.
func (m Money) String() string {
	if m.cur.IsZero() {
		return "<no currency>"
	}
	sign := ""
	if m.minor < 0 {
		sign = "-"
	}
	digits := strconv.FormatUint(magnitude(m.minor), 10)
	if m.cur.scale == 0 {
		return sign + digits
	}
	digits = strings.Repeat("0", max(0, m.cur.scale+1-len(digits))) + digits
	cut := len(digits) - m.cur.scale
	return sign + digits[:cut] + "." + digits[cut:]
}

func magnitude(x int64) uint64 {
	if x < 0 {
		return -uint64(x) //nolint:gosec // G115: the wrap is the point, it yields the magnitude of a negative int64
	}
	return uint64(x)
}

func (m Money) valid() error {
	if m.cur.IsZero() {
		return ErrInvalidCurrency
	}
	return nil
}

func sameCurrency(a, b Money) error {
	if err := a.valid(); err != nil {
		return err
	}
	if a.cur != b.cur {
		return fmt.Errorf("%w: %s and %s", ErrCurrencyMismatch, a.cur, b.cur)
	}
	return nil
}
```

### `internal/money/arithmetic.go`

```go
package money

import "math/bits"

func (m Money) Add(other Money) (Money, error) {
	if err := sameCurrency(m, other); err != nil {
		return Money{}, err
	}
	if (other.minor > 0 && m.minor > maxMinor-other.minor) || (other.minor < 0 && m.minor < -maxMinor-other.minor) {
		return Money{}, ErrOverflow
	}
	return Money{minor: m.minor + other.minor, cur: m.cur}, nil
}

func (m Money) Sub(other Money) (Money, error) {
	negated, err := other.Neg()
	if err != nil {
		return Money{}, err
	}
	return m.Add(negated)
}

func (m Money) Neg() (Money, error) {
	if err := m.valid(); err != nil {
		return Money{}, err
	}
	return Money{minor: -m.minor, cur: m.cur}, nil
}

// MulInt multiplies through a 128-bit product so that a wrapped result can never be mistaken for a total.
func (m Money) MulInt(factor int64) (Money, error) {
	if err := m.valid(); err != nil {
		return Money{}, err
	}
	high, low := bits.Mul64(magnitude(m.minor), magnitude(factor))
	if high != 0 || low > maxMinor {
		return Money{}, ErrOverflow
	}
	product := int64(low)
	if (m.minor < 0) != (factor < 0) {
		product = -product
	}
	return Money{minor: product, cur: m.cur}, nil
}

// DivInt divides by a whole number and rounds the quotient with the named mode. Go's own `/` truncates toward zero.
func (m Money) DivInt(divisor int64, mode Rounding) (Money, error) {
	if err := m.valid(); err != nil {
		return Money{}, err
	}
	if !mode.valid() {
		return Money{}, ErrInvalidRounding
	}
	if divisor == 0 {
		return Money{}, ErrDivisionByZero
	}
	quotient := m.minor / divisor
	remainder := magnitude(m.minor % divisor)
	if mode.stepsAway(remainder, magnitude(divisor), quotient%2 != 0) {
		quotient += sign(m.minor, divisor)
	}
	return Money{minor: quotient, cur: m.cur}, nil
}

func sign(a, b int64) int64 {
	if (a < 0) != (b < 0) {
		return -1
	}
	return 1
}

func (m Money) Cmp(other Money) (int, error) {
	if err := sameCurrency(m, other); err != nil {
		return 0, err
	}
	switch {
	case m.minor < other.minor:
		return -1, nil
	case m.minor > other.minor:
		return 1, nil
	}
	return 0, nil
}
```

### `internal/money/rounding.go`

```go
package money

import "github.com/shopspring/decimal"

// Rounding is chosen by the caller at every division. Its zero value is not a mode.
type Rounding int

const (
	HalfAwayFromZero Rounding = iota + 1
	HalfToEven
	TowardZero
	AwayFromZero
)

func (r Rounding) valid() bool {
	return r >= HalfAwayFromZero && r <= AwayFromZero
}

// stepsAway reports whether a truncated quotient moves one unit away from zero, given the remainder's
// magnitude, the divisor's magnitude and whether the truncated quotient is odd.
func (r Rounding) stepsAway(remainder, divisor uint64, oddQuotient bool) bool {
	twice := remainder * 2
	switch r {
	case AwayFromZero:
		return remainder != 0
	case HalfAwayFromZero:
		return twice >= divisor
	case HalfToEven:
		return twice > divisor || (twice == divisor && oddQuotient)
	case TowardZero:
	}
	return false
}

func (r Rounding) round(d decimal.Decimal, places int32) (decimal.Decimal, error) {
	switch r {
	case HalfAwayFromZero:
		return d.Round(places), nil
	case HalfToEven:
		return d.RoundBank(places), nil
	case TowardZero:
		return d.RoundDown(places), nil
	case AwayFromZero:
		return d.RoundUp(places), nil
	}
	return decimal.Zero, ErrInvalidRounding
}
```

### `internal/money/decimal.go`

```go
package money

import "github.com/shopspring/decimal"

func (c Currency) places() int32 {
	return int32(c.scale) //nolint:gosec // G115: an ISO 4217 scale is 0 to 4
}

// Decimal is exact: minor units shifted by the currency's scale.
func (m Money) Decimal() decimal.Decimal {
	return decimal.New(m.minor, -m.cur.places())
}

// FromDecimal rounds once, to the currency's scale, with the named mode. The decimal comes from
// arithmetic on a rate in this process, never straight off the wire.
func FromDecimal(d decimal.Decimal, cur Currency, mode Rounding) (Money, error) {
	if cur.IsZero() {
		return Money{}, ErrInvalidCurrency
	}
	rounded, err := mode.round(d, cur.places())
	if err != nil {
		return Money{}, err
	}
	minor := rounded.Shift(cur.places()).BigInt()
	if !minor.IsInt64() {
		return Money{}, ErrOverflow
	}
	return New(minor.Int64(), cur)
}

// ApplyRate multiplies in decimal and rounds once: a fee, a tax, an FX conversion within one currency.
func (m Money) ApplyRate(rate decimal.Decimal, mode Rounding) (Money, error) {
	if err := m.valid(); err != nil {
		return Money{}, err
	}
	return FromDecimal(m.Decimal().Mul(rate), m.cur, mode)
}
```

### `internal/money/allocate.go`

```go
package money

import "math/bits"

// Allocate splits the amount in proportion to ratios and hands the leftover minor units out one at a time,
// in order, to the parts with a non-zero ratio, so the parts always sum to the whole. A negative amount
// is allocated by magnitude and the parts keep its sign.
func (m Money) Allocate(ratios ...int) ([]Money, error) {
	if err := m.valid(); err != nil {
		return nil, err
	}
	total, err := sumRatios(ratios)
	if err != nil {
		return nil, err
	}
	whole := magnitude(m.minor)
	parts := make([]uint64, len(ratios))
	assigned := uint64(0)
	for i, ratio := range ratios {
		high, low := bits.Mul64(whole, uint64(ratio)) //nolint:gosec // G115: sumRatios refused a negative ratio
		parts[i], _ = bits.Div64(high, low, total)
		assigned += parts[i]
	}
	for i := 0; assigned < whole; i++ {
		if ratios[i] > 0 {
			parts[i]++
			assigned++
		}
	}
	result := make([]Money, len(parts))
	for i, part := range parts {
		result[i] = Money{minor: int64(part), cur: m.cur} //nolint:gosec // G115: a part never exceeds the whole, which came from an int64
		if m.minor < 0 {
			result[i].minor = -result[i].minor
		}
	}
	return result, nil
}

// Split is Allocate with n equal ratios.
func (m Money) Split(n int) ([]Money, error) {
	if n < 1 {
		return nil, ErrInvalidRatios
	}
	ratios := make([]int, n)
	for i := range ratios {
		ratios[i] = 1
	}
	return m.Allocate(ratios...)
}

func sumRatios(ratios []int) (uint64, error) {
	total := uint64(0)
	for _, ratio := range ratios {
		if ratio < 0 {
			return 0, ErrInvalidRatios
		}
		var carry uint64
		total, carry = bits.Add64(total, uint64(ratio), 0)
		if carry != 0 {
			return 0, ErrOverflow
		}
	}
	if total == 0 {
		return 0, ErrInvalidRatios
	}
	return total, nil
}
```

### `internal/money/json.go`

```go
package money

import (
	"encoding/json"
	"fmt"
)

type wire struct {
	AmountMinor *int64    `json:"amountMinor"`
	Currency    *Currency `json:"currency"`
}

func (m Money) MarshalJSON() ([]byte, error) {
	if err := m.valid(); err != nil {
		return nil, err
	}
	return json.Marshal(wire{AmountMinor: &m.minor, Currency: &m.cur})
}

// UnmarshalJSON requires both fields: a missing amount is an error, never zero.
func (m *Money) UnmarshalJSON(data []byte) error {
	var decoded wire
	if err := json.Unmarshal(data, &decoded); err != nil {
		return fmt.Errorf("%w: %w", ErrInvalidAmount, err)
	}
	if decoded.AmountMinor == nil {
		return fmt.Errorf("%w: amountMinor is required", ErrInvalidAmount)
	}
	if decoded.Currency == nil {
		return fmt.Errorf("%w: currency is required", ErrInvalidCurrency)
	}
	parsed, err := New(*decoded.AmountMinor, *decoded.Currency)
	if err != nil {
		return err
	}
	*m = parsed
	return nil
}
```

## The tests

Every expected value is a literal from a worked example in `SKILL.md`; no test computes a fee, a split or a rounding. Tables are the only loop. `moneytest` is the builder: it takes `t` and a literal and returns a `Money`, so a table row reads as the case states it. `shopspring_test.go` pins what the library does today, so an upgrade that changes a rounding or a panic fails there and not in production.

### `internal/money/moneytest/moneytest.go`

```go
// Package moneytest builds and sums Money values for tests from the literals a test case states.
package moneytest

import (
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/money"
)

// T is what *testing.T and *rapid.T both offer.
type T interface {
	require.TestingT
	Helper()
}

func Of(t T, minor int64, code string) money.Money {
	t.Helper()
	built, err := money.New(minor, money.RequireCurrency(code))
	require.NoError(t, err)
	return built
}

func Parts(t T, code string, minors ...int64) []money.Money {
	t.Helper()
	parts := make([]money.Money, len(minors))
	for i, minor := range minors {
		parts[i] = Of(t, minor, code)
	}
	return parts
}

func Total(t T, parts []money.Money) money.Money {
	t.Helper()
	total := Of(t, 0, parts[0].Currency().String())
	for _, part := range parts {
		var err error
		total, err = total.Add(part)
		require.NoError(t, err)
	}
	return total
}

func Spread(t T, parts []money.Money) int64 {
	t.Helper()
	smallest, largest := parts[0].Minor(), parts[0].Minor()
	for _, part := range parts {
		smallest, largest = min(smallest, part.Minor()), max(largest, part.Minor())
	}
	return largest - smallest
}
```

### `internal/money/currency_test.go`

```go
package money_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/money"
)

func TestParseCurrency_TakesTheScaleFromTheCurrency(t *testing.T) {
	cases := []struct {
		code      string
		wantScale int
	}{
		{"EUR", 2},
		{"USD", 2},
		{"JPY", 0},
		{"KWD", 3},
	}
	for _, tc := range cases {
		t.Run(tc.code, func(t *testing.T) {
			parsed, err := money.ParseCurrency(tc.code)

			require.NoError(t, err)
			assert.Equal(t, tc.wantScale, parsed.Scale())
		})
	}
}

func TestParseCurrency_RejectsWhatIsNotAnUpperCaseIsoCode(t *testing.T) {
	cases := []struct {
		name string
		code string
	}{
		{"empty", ""},
		{"lower case", "eur"},
		{"two letters", "EU"},
		{"four letters", "EURO"},
		{"unknown code", "QQQ"},
		{"no currency", "XXX"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := money.ParseCurrency(tc.code)

			require.ErrorIs(t, err, money.ErrInvalidCurrency)
		})
	}
}

func TestRequireCurrency_PanicsOnABadCode(t *testing.T) {
	assert.Panics(t, func() { money.RequireCurrency("eur") })
}

func TestCurrency_ZeroValueHasNoCodeAndNoText(t *testing.T) {
	var none money.Currency

	_, err := none.MarshalText()

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
	assert.True(t, none.IsZero())
	assert.Empty(t, none.String())
}

func TestCurrency_UnmarshalTextRejectsALowerCaseCode(t *testing.T) {
	var parsed money.Currency

	err := parsed.UnmarshalText([]byte("eur"))

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}
```

### `internal/money/parse_test.go`

```go
package money_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/money"
)

func TestParse_ReadsAPlainDecimalIntoMinorUnits(t *testing.T) {
	cases := []struct {
		name string
		text string
		code string
		want int64
	}{
		{"euros and cents", "19.99", "EUR", 1999},
		{"one fractional digit", "19.9", "EUR", 1990},
		{"no fraction", "20", "EUR", 2000},
		{"negative refund", "-5.00", "EUR", -500},
		{"under one unit", "0.05", "EUR", 5},
		{"yen has no fraction", "1500", "JPY", 1500},
		{"dinar has three", "1.234", "KWD", 1234},
		{"largest amount", "9223372036854775807", "JPY", 9223372036854775807},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := money.Parse(tc.text, money.RequireCurrency(tc.code))

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestParse_RejectsWhatIsNotAnAmount(t *testing.T) {
	cases := []struct {
		name string
		text string
		code string
	}{
		{"empty", "", "EUR"},
		{"only a sign", "-", "EUR"},
		{"no whole part", ".5", "EUR"},
		{"point without digits", "19.", "EUR"},
		{"more digits than the scale", "19.999", "EUR"},
		{"fraction on a currency with none", "1500.5", "JPY"},
		{"exponent", "1e3", "EUR"},
		{"plus sign", "+5", "EUR"},
		{"thousands separator", "1,000", "EUR"},
		{"space", "1 000", "EUR"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := money.Parse(tc.text, money.RequireCurrency(tc.code))

			require.ErrorIs(t, err, money.ErrInvalidAmount)
		})
	}
}

func TestParse_RejectsWhatDoesNotFitInt64(t *testing.T) {
	cases := []struct {
		name string
		text string
	}{
		{"one above the largest", "9223372036854775808"},
		{"the smallest int64, which Money refuses", "-9223372036854775808"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := money.Parse(tc.text, money.RequireCurrency("JPY"))

			require.ErrorIs(t, err, money.ErrOverflow)
		})
	}
}

func TestParse_RejectsAZeroCurrency(t *testing.T) {
	_, err := money.Parse("19.99", money.Currency{})

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}

func TestNew_RejectsAZeroCurrencyAndTheSmallestInt64(t *testing.T) {
	cases := []struct {
		name  string
		minor int64
		cur   money.Currency
		want  error
	}{
		{"zero currency", 1999, money.Currency{}, money.ErrInvalidCurrency},
		{"smallest int64", -9223372036854775808, money.RequireCurrency("EUR"), money.ErrOverflow},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := money.New(tc.minor, tc.cur)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestString_WritesTheScaleOfTheCurrency(t *testing.T) {
	cases := []struct {
		name  string
		minor int64
		code  string
		want  string
	}{
		{"euros and cents", 1999, "EUR", "19.99"},
		{"under one unit", 5, "EUR", "0.05"},
		{"zero", 0, "EUR", "0.00"},
		{"negative", -5, "EUR", "-0.05"},
		{"yen", 1500, "JPY", "1500"},
		{"negative yen", -1500, "JPY", "-1500"},
		{"dinar", 1234, "KWD", "1.234"},
		{"under one dinar", 5, "KWD", "0.005"},
		{"largest", 9223372036854775807, "EUR", "92233720368547758.07"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			amount, err := money.New(tc.minor, money.RequireCurrency(tc.code))
			require.NoError(t, err)

			got := amount.String()

			assert.Equal(t, tc.want, got)
		})
	}
}

func TestString_OfTheZeroValueSaysItHasNoCurrency(t *testing.T) {
	assert.Equal(t, "<no currency>", money.Money{}.String())
}
```

### `internal/money/arithmetic_test.go`

```go
package money_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/money"
	"example.com/ledger/internal/money/moneytest"
)

func TestAdd_SumsAmountsOfOneCurrency(t *testing.T) {
	got, err := moneytest.Of(t, 1999, "EUR").Add(moneytest.Of(t, 1, "EUR"))

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, 2000, "EUR"), got)
}

func TestAdd_RefusesWhatCannotBeAdded(t *testing.T) {
	cases := []struct {
		name  string
		left  money.Money
		right money.Money
		want  error
	}{
		{"a currency mismatch", moneytest.Of(t, 1999, "EUR"), moneytest.Of(t, 1999, "JPY"), money.ErrCurrencyMismatch},
		{"a positive overflow", moneytest.Of(t, 9223372036854775807, "EUR"), moneytest.Of(t, 1, "EUR"), money.ErrOverflow},
		{"a negative overflow", moneytest.Of(t, -9223372036854775807, "EUR"), moneytest.Of(t, -1, "EUR"), money.ErrOverflow},
		{"a zero Money on the left", money.Money{}, moneytest.Of(t, 1, "EUR"), money.ErrInvalidCurrency},
		{"a zero Money on the right", moneytest.Of(t, 1, "EUR"), money.Money{}, money.ErrCurrencyMismatch},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := tc.left.Add(tc.right)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestSub_TakesOneAmountFromAnother(t *testing.T) {
	cases := []struct {
		name  string
		left  int64
		right int64
		want  int64
	}{
		{"a smaller amount", 1000, 250, 750},
		{"a negative refund", 2500, 4000, -1500},
		{"from a negative", -100, 50, -150},
		{"a negative right-hand side", 100, -50, 150},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := moneytest.Of(t, tc.left, "EUR").Sub(moneytest.Of(t, tc.right, "EUR"))

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestSub_RefusesAZeroMoneyAndAnOverflow(t *testing.T) {
	cases := []struct {
		name  string
		left  money.Money
		right money.Money
		want  error
	}{
		{"a zero Money on the right", moneytest.Of(t, 1, "EUR"), money.Money{}, money.ErrInvalidCurrency},
		{"an overflow", moneytest.Of(t, -9223372036854775807, "EUR"), moneytest.Of(t, 1, "EUR"), money.ErrOverflow},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := tc.left.Sub(tc.right)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestNeg_TurnsACharge1500IntoARefund(t *testing.T) {
	got, err := moneytest.Of(t, 1500, "EUR").Neg()

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, -1500, "EUR"), got)
}

func TestNeg_RefusesAZeroMoney(t *testing.T) {
	_, err := money.Money{}.Neg()

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}

func TestMulInt_MultipliesBySigns(t *testing.T) {
	cases := []struct {
		name   string
		minor  int64
		factor int64
		want   int64
	}{
		{"three of 19.99", 1999, 3, 5997},
		{"a negative amount", -1999, 3, -5997},
		{"a negative factor", 1999, -3, -5997},
		{"two negatives", -1999, -3, 5997},
		{"by zero", 1999, 0, 0},
		{"zero by the smallest int64", 0, -9223372036854775808, 0},
		{"exactly the largest amount", 9223372036854775807, 1, 9223372036854775807},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := moneytest.Of(t, tc.minor, "EUR").MulInt(tc.factor)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestMulInt_RefusesWhatWouldWrap(t *testing.T) {
	cases := []struct {
		name   string
		minor  int64
		factor int64
	}{
		{"one above the largest", 4611686018427387904, 2},
		{"a square that needs 64 bits and more", 3037000500, 3037000500},
		{"a negative that needs 64 bits", -4611686018427387904, 3},
		{"a product past 64 bits whose low word is zero", 1099511627776, 1099511627776},
		{"the smallest int64 as the factor", 1, -9223372036854775808},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := moneytest.Of(t, tc.minor, "EUR").MulInt(tc.factor)

			require.ErrorIs(t, err, money.ErrOverflow)
		})
	}
}

func TestMulInt_RefusesAZeroMoney(t *testing.T) {
	_, err := money.Money{}.MulInt(2)

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}

func TestDivInt_RoundsWithTheNamedMode(t *testing.T) {
	cases := []struct {
		name    string
		minor   int64
		divisor int64
		mode    money.Rounding
		want    int64
	}{
		{"5 / 2 half away", 5, 2, money.HalfAwayFromZero, 3},
		{"5 / 2 half even", 5, 2, money.HalfToEven, 2},
		{"5 / 2 toward zero", 5, 2, money.TowardZero, 2},
		{"5 / 2 away", 5, 2, money.AwayFromZero, 3},
		{"-5 / 2 half away", -5, 2, money.HalfAwayFromZero, -3},
		{"-5 / 2 half even", -5, 2, money.HalfToEven, -2},
		{"-5 / 2 toward zero", -5, 2, money.TowardZero, -2},
		{"-5 / 2 away", -5, 2, money.AwayFromZero, -3},
		{"7 / 2 half even rounds up to the even 4", 7, 2, money.HalfToEven, 4},
		{"5 / 3 half away", 5, 3, money.HalfAwayFromZero, 2},
		{"-5 / 3 half away, where Go's own division gives -1", -5, 3, money.HalfAwayFromZero, -2},
		{"-5 / 3 toward zero, which is Go's own division", -5, 3, money.TowardZero, -1},
		{"4 / 3 half away", 4, 3, money.HalfAwayFromZero, 1},
		{"4 / 3 half even", 4, 3, money.HalfToEven, 1},
		{"4 / 3 away", 4, 3, money.AwayFromZero, 2},
		{"an exact division away", 6, 3, money.AwayFromZero, 2},
		{"a negative divisor", 5, -2, money.HalfAwayFromZero, -3},
		{"two negatives", -5, -2, money.HalfAwayFromZero, 3},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := moneytest.Of(t, tc.minor, "EUR").DivInt(tc.divisor, tc.mode)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestDivInt_Refuses(t *testing.T) {
	cases := []struct {
		name    string
		amount  money.Money
		divisor int64
		mode    money.Rounding
		want    error
	}{
		{"a zero divisor", moneytest.Of(t, 5, "EUR"), 0, money.HalfAwayFromZero, money.ErrDivisionByZero},
		{"a rounding that is not named", moneytest.Of(t, 5, "EUR"), 2, 0, money.ErrInvalidRounding},
		{"a rounding past the last", moneytest.Of(t, 5, "EUR"), 2, 99, money.ErrInvalidRounding},
		{"a zero Money", money.Money{}, 2, money.HalfAwayFromZero, money.ErrInvalidCurrency},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := tc.amount.DivInt(tc.divisor, tc.mode)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestCmp_OrdersAmountsOfOneCurrency(t *testing.T) {
	cases := []struct {
		name  string
		left  int64
		right int64
		want  int
	}{
		{"smaller", 1999, 2000, -1},
		{"equal", 1999, 1999, 0},
		{"larger", 2000, 1999, 1},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := moneytest.Of(t, tc.left, "EUR").Cmp(moneytest.Of(t, tc.right, "EUR"))

			require.NoError(t, err)
			assert.Equal(t, tc.want, got)
		})
	}
}

func TestCmp_RefusesAnotherCurrency(t *testing.T) {
	_, err := moneytest.Of(t, 1999, "EUR").Cmp(moneytest.Of(t, 1999, "JPY"))

	require.ErrorIs(t, err, money.ErrCurrencyMismatch)
}
```

### `internal/money/allocate_test.go`

```go
package money_test

import (
	"math"
	"slices"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"
	"pgregory.net/rapid"

	"example.com/ledger/internal/money"
	"example.com/ledger/internal/money/moneytest"
)

func TestAllocate_HandsTheLeftoverOutOneUnitAtATime(t *testing.T) {
	cases := []struct {
		name   string
		amount money.Money
		ratios []int
		want   []money.Money
	}{
		{"100 minor units in three", moneytest.Of(t, 100, "EUR"), []int{1, 1, 1}, moneytest.Parts(t, "EUR", 34, 33, 33)},
		{"70 to 30", moneytest.Of(t, 100, "EUR"), []int{70, 30}, moneytest.Parts(t, "EUR", 70, 30)},
		{"5 in two", moneytest.Of(t, 5, "EUR"), []int{1, 1}, moneytest.Parts(t, "EUR", 3, 2)},
		{"a zero ratio gets nothing", moneytest.Of(t, 100, "EUR"), []int{1, 0, 2}, moneytest.Parts(t, "EUR", 34, 0, 66)},
		{"the leftover skips a leading zero ratio", moneytest.Of(t, 101, "EUR"), []int{0, 1, 1}, moneytest.Parts(t, "EUR", 0, 51, 50)},
		{"a negative refund in three", moneytest.Of(t, -100, "EUR"), []int{1, 1, 1}, moneytest.Parts(t, "EUR", -34, -33, -33)},
		{"one unit in three", moneytest.Of(t, 1, "EUR"), []int{1, 1, 1}, moneytest.Parts(t, "EUR", 1, 0, 0)},
		{"nothing in two", moneytest.Of(t, 0, "EUR"), []int{1, 1}, moneytest.Parts(t, "EUR", 0, 0)},
		{"100 yen in three", moneytest.Of(t, 100, "JPY"), []int{1, 1, 1}, moneytest.Parts(t, "JPY", 34, 33, 33)},
		{"the largest amount in two", moneytest.Of(t, math.MaxInt64, "EUR"), []int{1, 1}, moneytest.Parts(t, "EUR", 4611686018427387904, 4611686018427387903)},
		{"ratios that fill 64 bits", moneytest.Of(t, math.MaxInt64, "EUR"), []int{math.MaxInt, math.MaxInt}, moneytest.Parts(t, "EUR", 4611686018427387904, 4611686018427387903)},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := tc.amount.Allocate(tc.ratios...)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got)
		})
	}
}

func TestAllocate_RefusesWhatCannotBeShared(t *testing.T) {
	cases := []struct {
		name   string
		amount money.Money
		ratios []int
		want   error
	}{
		{"no ratios", moneytest.Of(t, 100, "EUR"), nil, money.ErrInvalidRatios},
		{"only zero ratios", moneytest.Of(t, 100, "EUR"), []int{0, 0}, money.ErrInvalidRatios},
		{"a negative ratio", moneytest.Of(t, 100, "EUR"), []int{1, -1}, money.ErrInvalidRatios},
		{"ratios that overflow their sum", moneytest.Of(t, 100, "EUR"), []int{math.MaxInt, math.MaxInt, math.MaxInt}, money.ErrOverflow},
		{"a zero Money", money.Money{}, []int{1, 1}, money.ErrInvalidCurrency},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := tc.amount.Allocate(tc.ratios...)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestSplit_ShareTheLeftoverFromTheFirstPart(t *testing.T) {
	got, err := moneytest.Of(t, 100, "EUR").Split(3)

	require.NoError(t, err)
	assert.Equal(t, moneytest.Parts(t, "EUR", 34, 33, 33), got)
}

func TestSplit_RefusesFewerThanOnePart(t *testing.T) {
	cases := []struct {
		name  string
		parts int
	}{
		{"zero", 0},
		{"negative", -1},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := moneytest.Of(t, 100, "EUR").Split(tc.parts)

			require.ErrorIs(t, err, money.ErrInvalidRatios)
		})
	}
}

func TestAllocate_AnyAllocationSumsToTheWhole(t *testing.T) {
	rapid.Check(t, func(rt *rapid.T) {
		minor := rapid.Int64Range(-math.MaxInt64, math.MaxInt64).Draw(rt, "minor")
		ratios := rapid.SliceOfN(rapid.IntRange(0, 1000), 1, 8).
			Filter(func(r []int) bool { return slices.Max(r) > 0 }).
			Draw(rt, "ratios")
		whole := moneytest.Of(rt, minor, "EUR")

		parts, err := whole.Allocate(ratios...)

		require.NoError(rt, err)
		assert.Equal(rt, whole, moneytest.Total(rt, parts))
	})
}

func TestSplit_AnySplitSumsToTheWholeAndPartsDifferByAtMostOne(t *testing.T) {
	rapid.Check(t, func(rt *rapid.T) {
		minor := rapid.Int64Range(0, math.MaxInt64).Draw(rt, "minor")
		n := rapid.IntRange(1, 50).Draw(rt, "parts")
		whole := moneytest.Of(rt, minor, "EUR")

		parts, err := whole.Split(n)

		require.NoError(rt, err)
		assert.Equal(rt, whole, moneytest.Total(rt, parts))
		assert.LessOrEqual(rt, moneytest.Spread(rt, parts), int64(1))
	})
}
```

### `internal/money/decimal_test.go`

```go
package money_test

import (
	"testing"

	"github.com/shopspring/decimal"
	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/ledger/internal/money"
	"example.com/ledger/internal/money/moneytest"
)

func TestDecimal_IsExactAtTheScaleOfTheCurrency(t *testing.T) {
	cases := []struct {
		name  string
		minor int64
		code  string
		want  string
	}{
		{"euros", 1999, "EUR", "19.99"},
		{"negative euros", -5, "EUR", "-0.05"},
		{"yen", 1500, "JPY", "1500"},
		{"dinar", 1234, "KWD", "1.234"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got := moneytest.Of(t, tc.minor, tc.code).Decimal()

			assert.Equal(t, tc.want, got.String())
		})
	}
}

func TestFromDecimal_RoundsOnceWithTheNamedMode(t *testing.T) {
	cases := []struct {
		name  string
		value string
		code  string
		mode  money.Rounding
		want  int64
	}{
		{"0.125 half away", "0.125", "EUR", money.HalfAwayFromZero, 13},
		{"0.125 half even", "0.125", "EUR", money.HalfToEven, 12},
		{"0.125 toward zero", "0.125", "EUR", money.TowardZero, 12},
		{"0.125 away", "0.125", "EUR", money.AwayFromZero, 13},
		{"-0.125 half away", "-0.125", "EUR", money.HalfAwayFromZero, -13},
		{"-0.125 half even", "-0.125", "EUR", money.HalfToEven, -12},
		{"-0.125 toward zero", "-0.125", "EUR", money.TowardZero, -12},
		{"-0.125 away", "-0.125", "EUR", money.AwayFromZero, -13},
		{"0.135 half even rounds up to the even 14", "0.135", "EUR", money.HalfToEven, 14},
		{"2.5 yen half away", "2.5", "JPY", money.HalfAwayFromZero, 3},
		{"2.5 yen half even", "2.5", "JPY", money.HalfToEven, 2},
		{"0.0005 dinar half away", "0.0005", "KWD", money.HalfAwayFromZero, 1},
		{"0.0005 dinar half even", "0.0005", "KWD", money.HalfToEven, 0},
		{"an exact amount", "19.99", "EUR", money.HalfToEven, 1999},
		{"the largest amount", "92233720368547758.07", "EUR", money.HalfToEven, 9223372036854775807},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := money.FromDecimal(decimal.RequireFromString(tc.value), money.RequireCurrency(tc.code), tc.mode)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestFromDecimal_Refuses(t *testing.T) {
	cases := []struct {
		name  string
		value string
		cur   money.Currency
		mode  money.Rounding
		want  error
	}{
		{"one minor unit above the largest", "92233720368547758.08", money.RequireCurrency("EUR"), money.HalfToEven, money.ErrOverflow},
		{"the smallest int64, which Money refuses", "-92233720368547758.08", money.RequireCurrency("EUR"), money.HalfToEven, money.ErrOverflow},
		{"a rounding that is not named", "1.00", money.RequireCurrency("EUR"), 0, money.ErrInvalidRounding},
		{"a zero currency", "1.00", money.Currency{}, money.HalfToEven, money.ErrInvalidCurrency},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := money.FromDecimal(decimal.RequireFromString(tc.value), tc.cur, tc.mode)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestApplyRate_RoundsTheFeeOnce(t *testing.T) {
	cases := []struct {
		name  string
		minor int64
		code  string
		rate  string
		mode  money.Rounding
		want  int64
	}{
		{"tier one, 1.25% of 10.00, half away", 1000, "EUR", "0.0125", money.HalfAwayFromZero, 13},
		{"tier one, 1.25% of 10.00, half even", 1000, "EUR", "0.0125", money.HalfToEven, 12},
		{"tier one, 1.25% of 19.99", 1999, "EUR", "0.0125", money.HalfAwayFromZero, 25},
		{"tier two, 1.00% of 1500.00", 150000, "EUR", "0.01", money.HalfAwayFromZero, 1500},
		{"a refund of 10.00 at 1.25%, half away", -1000, "EUR", "0.0125", money.HalfAwayFromZero, -13},
		{"a refund of 10.00 at 1.25%, half even", -1000, "EUR", "0.0125", money.HalfToEven, -12},
		{"1500 yen at 1.25%, half away", 1500, "JPY", "0.0125", money.HalfAwayFromZero, 19},
		{"1500 yen at 1.25%, toward zero", 1500, "JPY", "0.0125", money.TowardZero, 18},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got, err := moneytest.Of(t, tc.minor, tc.code).ApplyRate(decimal.RequireFromString(tc.rate), tc.mode)

			require.NoError(t, err)
			assert.Equal(t, tc.want, got.Minor())
		})
	}
}

func TestApplyRate_RefusesAZeroMoneyAndAnOverflow(t *testing.T) {
	cases := []struct {
		name   string
		amount money.Money
		want   error
	}{
		{"a zero Money", money.Money{}, money.ErrInvalidCurrency},
		{"a product above the largest amount", moneytest.Of(t, 9223372036854775807, "EUR"), money.ErrOverflow},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := tc.amount.ApplyRate(decimal.NewFromInt(2), money.HalfToEven)

			require.ErrorIs(t, err, tc.want)
		})
	}
}
```

### `internal/money/json_test.go`

```go
package money_test

import (
	"encoding/json"
	"math"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"
	"pgregory.net/rapid"

	"example.com/ledger/internal/money"
	"example.com/ledger/internal/money/moneytest"
)

func TestMarshalJSON_WritesMinorUnitsAndTheCurrency(t *testing.T) {
	got, err := json.Marshal(moneytest.Of(t, 1999, "EUR"))

	require.NoError(t, err)
	assert.JSONEq(t, `{"amountMinor":1999,"currency":"EUR"}`, string(got))
}

func TestMarshalJSON_RefusesAZeroMoney(t *testing.T) {
	_, err := json.Marshal(money.Money{})

	require.ErrorIs(t, err, money.ErrInvalidCurrency)
}

func TestUnmarshalJSON_ReadsMinorUnitsAndTheCurrency(t *testing.T) {
	var got money.Money

	err := json.Unmarshal([]byte(`{"amountMinor":-1500,"currency":"EUR"}`), &got)

	require.NoError(t, err)
	assert.Equal(t, moneytest.Of(t, -1500, "EUR"), got)
}

func TestUnmarshalJSON_NeverTurnsAMissingFieldIntoZero(t *testing.T) {
	cases := []struct {
		name string
		body string
		want error
	}{
		{"an empty object", `{}`, money.ErrInvalidAmount},
		{"null", `null`, money.ErrInvalidAmount},
		{"no amount", `{"currency":"EUR"}`, money.ErrInvalidAmount},
		{"a null amount", `{"amountMinor":null,"currency":"EUR"}`, money.ErrInvalidAmount},
		{"no currency", `{"amountMinor":1999}`, money.ErrInvalidCurrency},
		{"a lower-case currency", `{"amountMinor":1999,"currency":"eur"}`, money.ErrInvalidCurrency},
		{"the smallest int64", `{"amountMinor":-9223372036854775808,"currency":"EUR"}`, money.ErrOverflow},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			var got money.Money

			err := json.Unmarshal([]byte(tc.body), &got)

			require.ErrorIs(t, err, tc.want)
		})
	}
}

func TestUnmarshalJSON_RefusesAnAmountThatIsNotAnInteger(t *testing.T) {
	cases := []struct {
		name string
		body string
	}{
		{"a fraction", `{"amountMinor":19.99,"currency":"EUR"}`},
		{"a whole number with a point", `{"amountMinor":1999.0,"currency":"EUR"}`},
		{"an exponent", `{"amountMinor":1e3,"currency":"EUR"}`},
		{"a string", `{"amountMinor":"1999","currency":"EUR"}`},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			var got money.Money
			var typeError *json.UnmarshalTypeError

			err := json.Unmarshal([]byte(tc.body), &got)

			require.ErrorAs(t, err, &typeError)
			assert.Equal(t, "amountMinor", typeError.Field)
		})
	}
}

func TestJSON_AnyAmountRoundTrips(t *testing.T) {
	rapid.Check(t, func(rt *rapid.T) {
		minor := rapid.Int64Range(-math.MaxInt64, math.MaxInt64).Draw(rt, "minor")
		code := rapid.SampledFrom([]string{"EUR", "JPY", "KWD"}).Draw(rt, "currency")
		before := moneytest.Of(rt, minor, code)
		var after money.Money

		encoded, err := json.Marshal(before)
		require.NoError(rt, err)
		require.NoError(rt, json.Unmarshal(encoded, &after))

		assert.Equal(rt, before, after)
	})
}

func TestParse_ReadsBackWhatStringWrites(t *testing.T) {
	rapid.Check(t, func(rt *rapid.T) {
		minor := rapid.Int64Range(-math.MaxInt64, math.MaxInt64).Draw(rt, "minor")
		code := rapid.SampledFrom([]string{"EUR", "JPY", "KWD"}).Draw(rt, "currency")
		before := moneytest.Of(rt, minor, code)

		after, err := money.Parse(before.String(), before.Currency())

		require.NoError(rt, err)
		assert.Equal(rt, before, after)
	})
}

func FuzzParse(f *testing.F) {
	f.Add("19.99", uint8(0))
	f.Add("-0.05", uint8(0))
	f.Add("1500", uint8(1))
	f.Add("1.234", uint8(2))
	f.Add("", uint8(0))
	f.Add("9223372036854775807", uint8(1))
	f.Fuzz(func(t *testing.T, text string, pick uint8) {
		cur := []money.Currency{money.RequireCurrency("EUR"), money.RequireCurrency("JPY"), money.RequireCurrency("KWD")}[pick%3]
		first, _ := money.Parse(text, cur)

		second, _ := money.Parse(first.String(), cur)

		assert.Equal(t, first.String(), second.String())
	})
}
```

### `internal/money/shopspring_test.go`

```go
package money_test

import (
	"testing"

	"github.com/shopspring/decimal"
	"github.com/stretchr/testify/assert"
)

func TestFloat_LosesAMinorUnitThatParseKeeps(t *testing.T) {
	price := 19.99

	lost := int64(price * 100)

	assert.Equal(t, int64(1998), lost)
}

func TestDecimal_RoundAndRoundBankDifferAtTheMidpoint(t *testing.T) {
	cases := []struct {
		name  string
		value string
		want  string
		bank  string
	}{
		{"2.5", "2.5", "3", "2"},
		{"-2.5", "-2.5", "-3", "-2"},
		{"3.5", "3.5", "4", "4"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			value := decimal.RequireFromString(tc.value)

			assert.Equal(t, tc.want, value.Round(0).String())
			assert.Equal(t, tc.bank, value.RoundBank(0).String())
		})
	}
}

func TestDecimal_EqualIsNotIdentity(t *testing.T) {
	one, onePointZero := decimal.RequireFromString("1.0"), decimal.RequireFromString("1.00")

	assert.True(t, one.Equal(onePointZero))
	assert.False(t, one == onePointZero) //nolint:testifylint // the trap under test is the == operator itself
}

func TestDecimal_DivReadsThePackageGlobalAndDivRoundDoesNot(t *testing.T) {
	one, three := decimal.NewFromInt(1), decimal.NewFromInt(3)

	assert.Equal(t, "0.3333333333333333", one.Div(three).String())
	assert.Equal(t, "0.333333", one.DivRound(three, 6).String())
}

func TestDecimal_DividingByZeroPanics(t *testing.T) {
	assert.Panics(t, func() { decimal.NewFromInt(1).Div(decimal.Zero) })
}

func TestDecimal_IntPartWrapsWithoutAnError(t *testing.T) {
	tooLarge := decimal.RequireFromString("9223372036854775808")

	assert.Equal(t, int64(-9223372036854775808), tooLarge.IntPart())
	assert.False(t, tooLarge.BigInt().IsInt64())
}

func TestDecimal_NewFromFloatCarriesTheFloatsError(t *testing.T) {
	price := 19.99

	assert.Equal(t, "1998.9999999999998", decimal.NewFromFloat(price*100).String())
}
```

## The commands that proved it

```bash
S=/path/to/the/module
docker run --rm -v "$S":/w -w /w golang:1.27 sh -c 'gofmt -l . ; go vet ./... && go test -race -shuffle=on -count=1 ./...'
docker run --rm -v "$S":/w -w /w golang:1.27 sh -c '
  go test -race -covermode=atomic -coverprofile=cover.out ./... >/dev/null
  { head -1 cover.out; grep -E "/internal/money/[a-z]+\.go:" cover.out; } > changed.out
  go tool cover -func=changed.out | tail -1'
docker run --rm -v "$S":/w -w /w golang:1.27 go test -run '^$' -fuzz FuzzParse -fuzztime 20s ./internal/money
docker run --rm -v "$S":/w -w /w golangci/golangci-lint:v2.16.0 golangci-lint run ./...   # with go-lint.md's .golangci.yml in "$S"
```

```text
ok  	example.com/ledger/internal/money	1.04s
total:							(statements)	100.0%
fuzz: elapsed: 21s, execs: 1518150 (0/sec), new interesting: 122 (total: 128)
0 issues.
```

The regular expression `[a-z]+\.go:` keeps `internal/money/*.go` and leaves `moneytest/` out: the support package is named in the report as left out, as `unit-testing` says. 100% of statements is the number `go test -cover` reports; it does not look inside `&&` and `||`, so the short-circuit operands were checked by mutation instead.

**Mutants.** 26 hand-made changes to the type, each run against the whole suite (`perl -pi -e` on a copy, `go test`): `>` to `>=` on both overflow bounds of `Add`, the `high != 0` and `low > maxMinor` halves of `MulInt` one at a time, the sign rule of `MulInt`, `>=` to `>` in half-away, each half of the half-even condition, `remainder != 0` to `true` in away-from-zero, the `ratios[i] > 0` guard of the leftover loop, the negative-ratio and carry checks, the `len(fraction) > scale` bound, the `isDigits` empty check, each half of the `Parse` condition, the zero padding in `String`, the `MinInt64` refusal, the `XXX` and upper-case checks of `ParseCurrency`, the `IsInt64` check of `FromDecimal`, `RoundBank` swapped for `Round`, the missing-amount check of `UnmarshalJSON`, the currency check of `sameCurrency`, and `>` to `>=` in `Cmp`. One survived the first draft of the tests and produced a row: `[0, 1, 1]` over 101 (the leftover must skip a leading zero ratio). One row was written before the run for a reason the statement count cannot see: `1099511627776 * 1099511627776` is a product past 64 bits whose low word is zero, so only the `high != 0` half rejects it. Two mutants first read as killed because they did not compile (`high` declared and not used); the mutants that count are the ones that built and failed a named test.

Not run: the type on a `go` line below 1.26, and a mutation tool (Gremlins, `unit-testing`'s) over it.