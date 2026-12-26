---
name: money-and-time
description: Use when .NET code adds, rounds, splits, stores or sends money, or needs a business day or time zone. Triggers "split the amount", "wrong day in the report". Not for test mechanics (unit-testing).
disable-model-invocation: true
---

# .NET — Money and time

Both go wrong without an exception. **A cent disappears in a division, and an evening's sales land on the next day.** So each has one type or one method that owns the rule, and tests with literal results.

| Task | Read |
|---|---|
| A create that moves money and must not repeat | `../concurrency/references/outbox-and-messaging.md`, "A create that clients repeat" |
| A timestamp used for paging, an index | `../database-code/SKILL.md` |
| A test over a range of amounts | `../unit-testing/references/property-based-testing.md` |

## Version policy

Read the target framework first. `TimeProvider` and `TimeZoneInfo.TryFindSystemTimeZoneById` exist from .NET 8, a `struct` as an EF complex type from EF Core 10: before that, map the two properties one by one or make `Money` a `record`. The samples are compiled on .NET 10.

**A project that has a money type, or uses NodaTime, keeps it.** Add what it lacks from this page. A second money type is worse than either.

## Which type

| What | .NET | PostgreSQL | JSON |
|---|---|---|---|
| An amount | `Money`: whole minor units and a currency | `bigint` and a three-letter code (`data/_shared/schema-design`) | The project's contract: `"19.99"` as text, or `1999` as minor units. Always with the currency |
| A rate, a percentage, a price finer than a cent | `decimal` | `numeric(p,s)`, both stated for each column | Text, `"0.0125"` |
| Never | `double`, `float` | `money`, `real`, `double precision` | A number with decimals: `System.Text.Json` reads it exactly, a JavaScript client does not |

A project that stores amounts as `decimal` keeps `numeric(19,4)`, which holds every currency. The rules below are the same, with one more: the column rounds what does not fit, without an error, so round before you save.

## Money

```csharp
public readonly record struct Money
{
    private readonly Currency? _currency;

    private Money(long minor, Currency currency) => (Minor, _currency) = (minor, currency);

    public long Minor { get; }
    public Currency Currency => _currency ?? throw new InvalidOperationException("This amount was never set: it has no currency.");
    public decimal Amount => Minor * Currency.Unit;

    public static Money OfMinor(long minor, Currency currency) => new(minor, currency);

    /// <summary>The service's one rounding rule: half a cent goes away from zero, for a charge and for a refund.</summary>
    public static Money Rounded(decimal amount, Currency currency) =>
        new(decimal.ToInt64(decimal.Round(amount / currency.Unit, 0, MidpointRounding.AwayFromZero)), currency);
```

```csharp
public static Money operator +(Money left, Money right) => new(checked(left.Minor + right.In(left.Currency)), left.Currency);

public static Money operator -(Money left, Money right) => new(checked(left.Minor - right.In(left.Currency)), left.Currency);

public static Money operator *(Money price, int quantity) => new(checked(price.Minor * quantity), price.Currency);
```

```csharp
private long In(Currency currency) =>
    Currency == currency ? Minor : throw new InvalidOperationException($"{currency.Code} and {Currency.Code} do not add up.");
```

- **Two currencies never add up.** A conversion is a step of its own: it names the rate and where it came from, and stores the rate with the result
- **`checked` is needed for `long`**, which wraps without an error. `decimal` throws by itself
- **There is no operator for `decimal`.** A share or a percentage goes through `Rounded`, so nobody can multiply by a rate and forget to round
- `default(Money)` has no currency and fails on first use. An unknown amount is `Money?`, never zero

The currency knows its smallest amount, so nothing in the code says `100` or "2 decimals":

```csharp
private static readonly Currency[] Supported =
[
    new("EUR", 0.01m),
    new("USD", 0.01m),
    new("JPY", 1m),
    new("KWD", 0.001m),
];
```

List the currencies the service supports, with the minor unit from ISO 4217, and refuse any other.

## Rounding

**`Math.Round` and `decimal.Round` round half to even unless told otherwise: `Math.Round(0.125m, 2)` is `0.12`.** Name the `MidpointRounding` every time.

| Amount | `AwayFromZero` | `ToEven` (the default) | `ToZero` |
|---|---|---|---|
| 0.125 EUR | 0.13 | 0.12 | 0.12 |
| 0.135 EUR | 0.14 | 0.14 | 0.13 |
| −0.125 EUR | −0.13 | −0.12 | −0.12 |

- **Which one is a business decision.** Take it from the specification, the contract or the code that is there. Nobody to ask: state the choice in the report
- **Round once, at the end**, in the method that owns the rule. Until then the value is a `decimal`. Three lines of 0.333 rounded one by one make 0.99; their sum rounded makes 1.00
- **Never the same figure in SQL and in C#.** PostgreSQL's `round(numeric)` goes away from zero, so the two differ on every midpoint
- A second rule that rounds differently is a second named method, not a parameter that each caller chooses
- To a step other than the unit, such as 0.05 for cash, divide by the step, round, multiply

## Splitting an amount

Divide, and 100 cents among three become 99. Hand out what is left, one unit at a time:

```csharp
/// <summary>What the division leaves over goes to the first parts, one unit each. A part of weight zero gets nothing.</summary>
public static IReadOnlyList<long> Allocate(long amountMinor, IReadOnlyList<long> weights)
{
    var total = weights.Aggregate((Int128)0, (sum, weight) => sum + weight);
    if (total == 0 || weights.Any(weight => weight < 0))
        throw new ArgumentException("The weights are not negative, and one is above zero.", nameof(weights));

    var shares = weights.Select(weight => (long)((Int128)amountMinor * weight / total)).ToArray();
    var left = amountMinor - shares.Sum();
    for (var part = 0; left != 0; part++)
    {
        if (weights[part] == 0) continue;
        shares[part] += Math.Sign(left);
        left -= Math.Sign(left);
    }
    return shares;
}
```

- `100` in three parts is `34, 33, 33`; **a refund of `-100` is `-34, -33, -33`**. Test the negative case: a loop that only adds loses the cent there
- The product of an amount and a weight can pass `long`, hence `Int128`
- **The order of the parts decides who gets the cent.** Sort them by something stable, such as the line number, or a second run gives another result

A percentage over several lines is rounded once on the total and then shared, never line by line:

```csharp
public static IReadOnlyList<Money> PerLine(IReadOnlyList<Money> lines, decimal percent)
{
    var total = lines.Aggregate((sum, line) => sum + line);
    var discount = Money.Rounded(total.Amount * percent / 100, total.Currency);
    return discount.Allocate([.. lines.Select(line => line.Minor)]);
}
```

10% of three lines of 3.33 is `0.34, 0.33, 0.33`, together the 1.00 the customer was promised.

## Storing it

One extension gives each amount its two columns:

```csharp
public static void HasMoney<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, Money>> property, string name)
    where T : class =>
    builder.ComplexProperty(property, money =>
    {
        money.Property(m => m.Minor).HasColumnName($"{name}_minor");
        money.Property(m => m.Currency).HasColumnName($"{name}_currency").HasMaxLength(3)
            .HasConversion(currency => currency.Code, code => Currency.Of(code));
    });
```

- Called as `builder.HasMoney(s => s.Price, "price")`
- **A sum in SQL groups by the currency.** Without the `GroupBy` it adds euros to yen:

```csharp
var totals = await db.Sales
    .Where(s => s.SoldAt >= start && s.SoldAt < end)
    .GroupBy(s => s.Price.Currency)
    .Select(sales => new { Currency = sales.Key, Minor = sales.Sum(s => s.Price.Minor) })
    .ToListAsync(ct);
```

- A `decimal` column without a stated precision is caught by the model test in `../database-code/SKILL.md`, "Configurations"

## Sending and reading it

```csharp
public static bool TryParse(string? text, Currency currency, out Money money)
{
    money = default;
    if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
        || Math.Abs(amount) > long.MaxValue * currency.Unit
        || !decimal.IsInteger(amount / currency.Unit))
        return false;
    money = new(decimal.ToInt64(amount / currency.Unit), currency);
    return true;
}
```

- **State the culture and the styles.** `decimal.Parse("1,99", CultureInfo.InvariantCulture)` is `199`: the comma is a thousands separator there. On a machine set to German the dot is
- **An amount the currency cannot express is refused, not rounded**: `19.999` EUR is a mistake of the sender
- Write `Amount` with the invariant culture. `Minor * 0.01m` keeps two decimals, so 500 cents become `"5.00"`
- An amount from a request is what the client claims. A price comes from the server's own data
- Symbols, separators and the position of the currency are the client's work

## Time: which type

| What | .NET | PostgreSQL |
|---|---|---|
| When something happened | `DateTimeOffset` in UTC, from `TimeProvider` | `timestamptz` |
| A day people agree on: due date, birthday, holiday | `DateOnly` | `date` |
| An appointment in the future: "09:00 in Sofia" | `DateOnly`, `TimeOnly` and the zone's id | `date`, `time`, `text` |
| A duration | `TimeSpan` | `interval`, or a number whose name has the unit |

- **`timestamptz` stores no zone, only the UTC instant.** Npgsql refuses a `DateTimeOffset` whose offset is not zero, so convert before saving. Where the person's zone matters later, store its id beside it
- **A future appointment stored as an instant goes wrong when a country changes its rules.** Store what was agreed, and compute the instant shortly before it is needed
- `timestamptz` keeps microseconds, .NET counts ten times finer: a value read back may differ from the one saved
- **A due date is not midnight UTC.** As a `DateOnly` it is the same day for everyone; as an instant it is the day before in New York
- Month steps start from the first date: 31 January plus one month is 28 February, and one more month from there is 28 March, not 31 March. Compute `start.AddMonths(n)`

## A person's day

"Today", "sales of Monday" and "until the end of the month" need a zone: the shop's, the account's or the user's. **Ask whose day it is.** The server's zone is never the answer, and UTC rarely is.

```csharp
public static class ZoneTimes
{
    /// <summary>
    /// The instant a clock in this zone shows the time. A time shown twice is the first one;
    /// a time that is skipped moves forward by the gap.
    /// </summary>
    public static DateTimeOffset InstantOf(this TimeZoneInfo zone, DateOnly day, TimeOnly time)
    {
        var shown = new DateTimeOffset(day, time, TimeSpan.Zero);
        var before = shown - zone.GetUtcOffset(shown.AddDays(-1));
        var after = shown - zone.GetUtcOffset(shown.AddDays(1));
        return zone.Shows(shown, after) && !zone.Shows(shown, before) ? after : before;
    }

    public static DateOnly DayOf(this TimeZoneInfo zone, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    private static bool Shows(this TimeZoneInfo zone, DateTimeOffset shown, DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, zone).DateTime == shown.DateTime;
}
```

```csharp
public sealed class BusinessCalendar(TimeProvider clock, TimeZoneInfo zone)
{
    public DateOnly Today => zone.DayOf(clock.GetUtcNow());

    public (DateTimeOffset Start, DateTimeOffset End) BoundsOf(DateOnly day) =>
        (zone.InstantOf(day, TimeOnly.MinValue), zone.InstantOf(day.AddDays(1), TimeOnly.MinValue));
}
```

- **A query takes the two bounds, `>= start` and `< end`**, as in the sum above. It then uses the index on the column. `.Date` on the column, or a cast to `date` in SQL, asks for the day in UTC and skips the index
- **A day has 23, 24 or 25 hours.** `start.AddDays(1)` on a `DateTimeOffset` adds 24, so the end is the start of the next `DateOnly`
- **`TimeZoneInfo.ConvertTimeToUtc` throws for a skipped time and takes the second of two equal ones.** Midnight itself is skipped in Cairo and comes twice in Havana, so such a day fails or is an hour short. `IsInvalidTime` does not see every gap (Asunción until 2023, Windhoek), so the sample asks only for offsets of instants. It agreed with Python's `zoneinfo` around every change of every zone from 2005 to 2029
- What a skipped or repeated time means is a decision of the product. The sample takes the first moment; say so in the report

### The zone's id

```csharp
.Validate(
    business => TimeZoneInfo.TryFindSystemTimeZoneById(business.TimeZone, out var zone) && zone.HasIanaId,
    "Business:TimeZone is not an IANA time zone this machine knows.")
.ValidateOnStart();
```

- **Store the IANA id (`Europe/Sofia`), never an offset**: `+02:00` is wrong for half the year. A person's zone is asked or taken from the profile, not guessed from the address
- **The Alpine and chiseled runtime images have no time zone data.** The lookup fails there and nowhere else, which this validation shows at start. Use an `extra` image, or install `tzdata`
- The rules come from the image or the machine: rebuild it regularly, or a country's change arrives late

## Tests

Expected values are literals from the case, never the formula again:

| Case | Result |
|---|---|
| 0.125 EUR, and the refund of it | 13, and −13 |
| 18.5 JPY | 19: no decimals |
| 100 in three; −100 in three | `34, 33, 33`; `-34, -33, -33` |
| EUR + JPY; the largest amount + 1 | An exception each |
| `19.999` EUR, `19,99` EUR, `1500.5` JPY | Refused |
| 29 March 2026 in Sofia | from 28 March 22:00 to 29 March 21:00 UTC: 23 hours |
| 25 October 2026 in Sofia | from 24 October 21:00 to 25 October 22:00 UTC: 25 hours |
| 03:30 on each of these days | 01:30 and 00:30 UTC |
| 22:30 UTC on 31 December, in Sofia | 1 January |

```csharp
public void Should_Last25Hours_When_TheClocksGoBack()
{
    var (start, end) = NewCalendar().BoundsOf(new DateOnly(2026, 10, 25));

    Assert.That(start, Is.EqualTo(new DateTimeOffset(2026, 10, 24, 21, 0, 0, TimeSpan.Zero)));
    Assert.That(end, Is.EqualTo(new DateTimeOffset(2026, 10, 25, 22, 0, 0, TimeSpan.Zero)));
}
```

Add a property test that the parts of a split sum to the whole, negative amounts included. "Now" is a `FakeTimeProvider`.

## Rules

The standards are the be-dotnet rule files `dotnet.md` (money, calendar days, injected clock) and `dotnet-contracts.md`: the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has none (`/be-dotnet:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Find the money type, the rounding rule and the zone the project already has. Reuse them
2. Decide for each figure: an amount or a rate; for each date: an instant, a day or an appointment
3. Name the rounding mode and its source, and whose day it is. What nobody answered is an assumption in the report
4. Write the test from the case's worked example, then the one method that rounds
5. Round once, share with `Allocate`, group sums by currency, query days by their bounds
6. Report: the rounding rule, who gets the odd cent, the zone, what was assumed

Read 2026-12-26: Microsoft's pages on `MidpointRounding`, `TimeZoneInfo` (`FindSystemTimeZoneById`, `ConvertTimeToUtc`) and EF Core complex types; the variants of the .NET container images; Npgsql's page on dates and times; PostgreSQL's on numeric functions.
