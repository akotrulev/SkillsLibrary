using System.Globalization;

namespace Samples.MoneyAndTime;

/// <summary>An amount its currency can express. Adding two currencies throws, and so does an overflow.</summary>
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

    public IReadOnlyList<Money> Split(int parts) => InShares(MoneyAllocator.Allocate(Minor, parts));

    public IReadOnlyList<Money> Allocate(IReadOnlyList<long> weights) => InShares(MoneyAllocator.Allocate(Minor, weights));

    public static Money operator +(Money left, Money right) => new(checked(left.Minor + right.In(left.Currency)), left.Currency);

    public static Money operator -(Money left, Money right) => new(checked(left.Minor - right.In(left.Currency)), left.Currency);

    public static Money operator *(Money price, int quantity) => new(checked(price.Minor * quantity), price.Currency);

    public override string ToString() =>
        _currency is null ? "no amount" : string.Create(CultureInfo.InvariantCulture, $"{Amount} {_currency.Code}");

    private long In(Currency currency) =>
        Currency == currency ? Minor : throw new InvalidOperationException($"{currency.Code} and {Currency.Code} do not add up.");

    private List<Money> InShares(IReadOnlyList<long> shares)
    {
        var currency = Currency;
        return [.. shares.Select(share => new Money(share, currency))];
    }
}
