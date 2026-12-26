namespace Samples.UnitTesting;

public static class CurrencyRounding
{
    public static decimal ToCents(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
