using System.Globalization;

namespace Samples.MoneyAndTime;

public sealed record MoneyBody(string Amount, string Currency)
{
    public static MoneyBody Of(Money money) =>
        new(money.Amount.ToString(CultureInfo.InvariantCulture), money.Currency.Code);

    public bool TryRead(out Money money)
    {
        money = default;
        return MoneyAndTime.Currency.TryOf(Currency, out var currency) && Money.TryParse(Amount, currency, out money);
    }
}
