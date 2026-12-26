using Microsoft.Extensions.DependencyInjection;
using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class ShippingQuotesTests
{
    [TestCase(ShippingMethod.Standard, 5_000, 499)]
    [TestCase(ShippingMethod.Express, 2_000, 999)]
    [TestCase(ShippingMethod.Express, 2_001, 1_999)]
    public void Should_QuoteTheFee_When_TheMethodIsRegistered(ShippingMethod method, int weightGrams, long expected)
    {
        using var provider = new ServiceCollection().AddShipping().BuildServiceProvider();

        var fee = provider.GetRequiredService<ShippingQuotes>().FeeMinor(method, new Parcel(weightGrams));

        Assert.That(fee, Is.EqualTo(expected));
    }

    [Test]
    public void Should_RefuseTheQuote_When_TheMethodIsNotRegistered()
    {
        var quotes = new ShippingQuotes([new StandardShipping()]);

        Assert.Throws<ArgumentOutOfRangeException>(() => quotes.FeeMinor(ShippingMethod.Express, new Parcel(500)));
    }

    [Test]
    public void Should_RefuseToStart_When_TwoStrategiesShareAMethod() =>
        Assert.Throws<ArgumentException>(() => _ = new ShippingQuotes([new StandardShipping(), new StandardShipping()]));
}
