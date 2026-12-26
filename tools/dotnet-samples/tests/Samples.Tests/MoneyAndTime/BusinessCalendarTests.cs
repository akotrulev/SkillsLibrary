using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class BusinessCalendarTests
{
    [Test]
    public void Should_Last23Hours_When_TheClocksGoForward()
    {
        var (start, end) = NewCalendar().BoundsOf(new DateOnly(2026, 3, 29));

        Assert.That(start, Is.EqualTo(new DateTimeOffset(2026, 3, 28, 22, 0, 0, TimeSpan.Zero)));
        Assert.That(end, Is.EqualTo(new DateTimeOffset(2026, 3, 29, 21, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Should_Last25Hours_When_TheClocksGoBack()
    {
        var (start, end) = NewCalendar().BoundsOf(new DateOnly(2026, 10, 25));

        Assert.That(start, Is.EqualTo(new DateTimeOffset(2026, 10, 24, 21, 0, 0, TimeSpan.Zero)));
        Assert.That(end, Is.EqualTo(new DateTimeOffset(2026, 10, 25, 22, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Should_BeTomorrowAlready_When_ItIsLateEveningInUtc()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));

        Assert.That(NewCalendar(clock).Today, Is.EqualTo(new DateOnly(2027, 1, 1)));
    }

    [Test]
    public void Should_UseTheConfiguredZone_When_ItIsRegistered()
    {
        using var services = Registered("Europe/Sofia");

        var (start, _) = services.GetRequiredService<BusinessCalendar>().BoundsOf(new DateOnly(2026, 1, 15));

        Assert.That(start, Is.EqualTo(new DateTimeOffset(2026, 1, 14, 22, 0, 0, TimeSpan.Zero)));
    }

    [TestCase("")]
    [TestCase("Europe/Nowhere")]
    [TestCase("FLE Standard Time")]
    public void Should_StopTheStart_When_TheZoneIsNotAnIanaZone(string zone)
    {
        using var services = Registered(zone);

        Assert.Throws<OptionsValidationException>(services.GetRequiredService<IStartupValidator>().Validate);
    }

    private static BusinessCalendar NewCalendar(TimeProvider? clock = null) =>
        new(clock ?? TimeProvider.System, TimeZoneInfo.FindSystemTimeZoneById("Europe/Sofia"));

    private static ServiceProvider Registered(string zone) =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection([new("Business:TimeZone", zone)]).Build())
            .AddBusinessCalendar()
            .BuildServiceProvider();
}
