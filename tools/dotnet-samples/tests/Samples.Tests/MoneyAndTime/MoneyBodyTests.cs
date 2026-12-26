using System.Text.Json;
using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class MoneyBodyTests
{
    [TestCase("EUR", 1999, """{"amount":"19.99","currency":"EUR"}""")]
    [TestCase("EUR", 500, """{"amount":"5.00","currency":"EUR"}""")]
    [TestCase("JPY", 1500, """{"amount":"1500","currency":"JPY"}""")]
    [TestCase("EUR", 900719925474099301, """{"amount":"9007199254740993.01","currency":"EUR"}""")]
    public void Should_WriteTheAmountAsText_When_ItIsSerialized(string currency, long minor, string json) =>
        Assert.That(
            JsonSerializer.Serialize(MoneyBody.Of(Money.OfMinor(minor, Currency.Of(currency))), JsonSerializerOptions.Web),
            Is.EqualTo(json));

    [TestCase("19.99", "EUR", 1999)]
    [TestCase("-0.5", "EUR", -50)]
    [TestCase("1500", "JPY", 1500)]
    [TestCase("1.234", "KWD", 1234)]
    [TestCase("92233720368547758.07", "EUR", long.MaxValue)]
    public void Should_ReadTheAmount_When_TheCurrencyCanExpressIt(string amount, string currency, long minor)
    {
        var read = new MoneyBody(amount, currency).TryRead(out var money);

        Assert.That((read, money), Is.EqualTo((true, Money.OfMinor(minor, Currency.Of(currency)))));
    }

    [TestCase("19.999", "EUR")]
    [TestCase("1500.5", "JPY")]
    [TestCase("19,99", "EUR")]
    [TestCase("1,500", "JPY")]
    [TestCase("1e3", "EUR")]
    [TestCase(" 5", "EUR")]
    [TestCase("", "EUR")]
    [TestCase(null, "EUR")]
    [TestCase("92233720368547758.08", "EUR")]
    [TestCase("79228162514264337593543950335", "EUR")]
    [TestCase("5", "eur")]
    [TestCase("5", "XXX")]
    [TestCase("5", null)]
    public void Should_RefuseTheAmount_When_ItIsNotOneOfThatCurrency(string? amount, string? currency) =>
        Assert.That(new MoneyBody(amount!, currency!).TryRead(out _), Is.False);
}
