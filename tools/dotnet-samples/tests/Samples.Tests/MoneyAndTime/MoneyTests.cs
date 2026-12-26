using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class MoneyTests
{
    private static readonly Currency Eur = Currency.Of("EUR");

    [TestCase("EUR", "0.125", 13)]
    [TestCase("EUR", "0.124", 12)]
    [TestCase("EUR", "-0.125", -13)]
    [TestCase("EUR", "19.99", 1999)]
    [TestCase("JPY", "18.5", 19)]
    [TestCase("JPY", "18.4", 18)]
    [TestCase("KWD", "1.2345", 1235)]
    public void Should_RoundHalfAwayFromZero_When_TheCurrencyHasNoSmallerUnit(string currency, decimal amount, long minor) =>
        Assert.That(Money.Rounded(amount, Currency.Of(currency)).Minor, Is.EqualTo(minor));

    [Test]
    public void Should_GiveTheFirstPartTheCent_When_AEuroIsSplitInThree() =>
        Assert.That(Money.OfMinor(100, Eur).Split(3).Select(part => part.Minor), Is.EqualTo(new long[] { 34, 33, 33 }));

    [Test]
    public void Should_GiveTheFirstPartTheCent_When_ARefundOfOneEuroIsSplitInThree() =>
        Assert.That(Money.OfMinor(-100, Eur).Split(3).Select(part => part.Minor), Is.EqualTo(new long[] { -34, -33, -33 }));

    [Test]
    public void Should_KeepTheCurrency_When_AnAmountIsSplit() =>
        Assert.That(Money.OfMinor(100, Eur).Split(3).Select(part => part.Currency), Is.All.EqualTo(Eur));

    [Test]
    public void Should_Add_When_TheCurrencyIsTheSame() =>
        Assert.That(Money.OfMinor(1999, Eur) + Money.OfMinor(1, Eur), Is.EqualTo(Money.OfMinor(2000, Eur)));

    [Test]
    public void Should_Subtract_When_TheCurrencyIsTheSame() =>
        Assert.That(Money.OfMinor(1999, Eur) - Money.OfMinor(2000, Eur), Is.EqualTo(Money.OfMinor(-1, Eur)));

    [Test]
    public void Should_Multiply_When_APriceIsTakenThreeTimes() =>
        Assert.That(Money.OfMinor(1999, Eur) * 3, Is.EqualTo(Money.OfMinor(5997, Eur)));

    [Test]
    public void Should_RefuseToAdd_When_TheCurrenciesDiffer()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => _ = Money.OfMinor(100, Eur) + Money.OfMinor(100, Currency.Of("JPY")));

        Assert.That(refused.Message, Is.EqualTo("EUR and JPY do not add up."));
    }

    [Test]
    public void Should_RefuseToSubtract_When_TheCurrenciesDiffer()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => _ = Money.OfMinor(100, Eur) - Money.OfMinor(100, Currency.Of("JPY")));

        Assert.That(refused.Message, Is.EqualTo("EUR and JPY do not add up."));
    }

    [Test]
    public void Should_NotBeEqual_When_OnlyTheCurrencyDiffers() =>
        Assert.That(Money.OfMinor(100, Eur), Is.Not.EqualTo(Money.OfMinor(100, Currency.Of("USD"))));

    [Test]
    public void Should_Throw_When_ASumOverflows() =>
        Assert.Throws<OverflowException>(() => _ = Money.OfMinor(long.MaxValue, Eur) + Money.OfMinor(1, Eur));

    [Test]
    public void Should_Throw_When_ADifferenceOverflows() =>
        Assert.Throws<OverflowException>(() => _ = Money.OfMinor(long.MinValue, Eur) - Money.OfMinor(1, Eur));

    [Test]
    public void Should_Throw_When_AProductOverflows() =>
        Assert.Throws<OverflowException>(() => _ = Money.OfMinor(long.MaxValue, Eur) * 2);

    [Test]
    public void Should_Throw_When_AnAmountWasNeverSet() =>
        Assert.Throws<InvalidOperationException>(() => _ = default(Money) + Money.OfMinor(1, Eur));

    [TestCase("EUR", 500, "5.00 EUR")]
    [TestCase("JPY", 1500, "1500 JPY")]
    [TestCase("KWD", -1234, "-1.234 KWD")]
    public void Should_ShowTheCurrencysDecimals_When_ItIsWritten(string currency, long minor, string text) =>
        Assert.That(Money.OfMinor(minor, Currency.Of(currency)).ToString(), Is.EqualTo(text));

    [Test]
    public void Should_SaySo_When_AnAmountThatWasNeverSetIsWritten() =>
        Assert.That(default(Money).ToString(), Is.EqualTo("no amount"));

    [Test]
    public void Should_RefuseACurrency_When_ItIsNotSupported() =>
        Assert.Throws<ArgumentException>(() => Currency.Of("eur"));
}
