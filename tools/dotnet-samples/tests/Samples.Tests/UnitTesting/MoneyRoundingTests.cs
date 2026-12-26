using Samples.MoneyAndTime;

namespace Samples.Tests.UnitTesting;

public sealed class MoneyRoundingTests
{
    private static readonly Currency Eur = Currency.Of("EUR");

    [TestCase(0.005, 0.01)]
    [TestCase(0.004, 0.00)]
    [TestCase(-0.005, -0.01)]
    public void Should_RoundHalfAwayFromZero_When_AThirdDecimalIsPresent(decimal input, decimal expected) =>
        Assert.That(Money.Rounded(input, Eur).Amount, Is.EqualTo(expected));
}
