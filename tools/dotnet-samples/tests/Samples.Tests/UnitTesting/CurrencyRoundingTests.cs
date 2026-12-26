using Samples.UnitTesting;

namespace Samples.Tests.UnitTesting;

public sealed class CurrencyRoundingTests
{
    [TestCase(0.005, 0.01)]
    [TestCase(0.004, 0.00)]
    [TestCase(-0.005, -0.01)]
    public void Should_RoundHalfAwayFromZero_When_AThirdDecimalIsPresent(decimal input, decimal expected) =>
        Assert.That(CurrencyRounding.ToCents(input), Is.EqualTo(expected));
}
