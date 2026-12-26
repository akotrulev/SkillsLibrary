using Samples.Performance;

namespace Samples.Tests.Performance;

public sealed class CurrencyDigitsTests
{
    private readonly CurrencyDigits _digits = new(new Dictionary<string, int> { ["EUR"] = 2, ["JPY"] = 0 });

    [TestCase("EUR", 2)]
    [TestCase("JPY", 0)]
    [TestCase("eur", null)]
    [TestCase("XXX", null)]
    public void Should_KnowOnlyTheListedCodes_When_Asked(string currency, int? digits) =>
        Assert.That(_digits.Of(currency), Is.EqualTo(digits));
}
