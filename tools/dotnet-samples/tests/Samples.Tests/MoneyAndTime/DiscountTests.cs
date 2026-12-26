using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class DiscountTests
{
    private static readonly Currency Eur = Currency.Of("EUR");

    [Test]
    public void Should_LoseNoCent_When_TenPercentOf999IsSpreadOverThreeLines()
    {
        var line = Money.OfMinor(333, Eur);

        var discounts = Discount.PerLine([line, line, line], 10m);

        Assert.That(discounts.Select(discount => discount.Minor), Is.EqualTo(new long[] { 34, 33, 33 }));
    }

    [Test]
    public void Should_GiveTheFreeLineNothing_When_ADiscountIsSpread()
    {
        var discounts = Discount.PerLine([Money.OfMinor(0, Eur), Money.OfMinor(1000, Eur)], 12.5m);

        Assert.That(discounts.Select(discount => discount.Minor), Is.EqualTo(new long[] { 0, 125 }));
    }
}
