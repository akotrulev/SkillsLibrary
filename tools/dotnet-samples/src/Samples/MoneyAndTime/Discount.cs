namespace Samples.MoneyAndTime;

public static class Discount
{
    public static IReadOnlyList<Money> PerLine(IReadOnlyList<Money> lines, decimal percent)
    {
        var total = lines.Aggregate((sum, line) => sum + line);
        var discount = Money.Rounded(total.Amount * percent / 100, total.Currency);
        return discount.Allocate([.. lines.Select(line => line.Minor)]);
    }
}
