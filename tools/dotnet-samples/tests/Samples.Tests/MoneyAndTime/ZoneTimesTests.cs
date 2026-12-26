using System.Globalization;
using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class ZoneTimesTests
{
    [TestCase("Europe/Sofia", "2026-03-28", "09:00", "2026-03-28T07:00Z")]
    [TestCase("Europe/Sofia", "2026-03-29", "09:00", "2026-03-29T06:00Z")]
    [TestCase("Europe/Sofia", "2026-03-29", "03:30", "2026-03-29T01:30Z")]
    [TestCase("Europe/Sofia", "2026-10-25", "03:30", "2026-10-25T00:30Z")]
    [TestCase("America/Edmonton", "2026-03-08", "02:30", "2026-03-08T09:30Z")]
    [TestCase("America/Asuncion", "2023-10-01", "00:00", "2023-10-01T04:00Z")]
    [TestCase("Africa/Cairo", "2026-04-24", "00:00", "2026-04-23T22:00Z")]
    [TestCase("America/Havana", "2026-11-01", "00:00", "2026-11-01T04:00Z")]
    public void Should_FindTheInstant_When_AClockShowsTheTime(string zone, string day, string time, string instant) =>
        Assert.That(
            Zone(zone).InstantOf(DateOnly.Parse(day, CultureInfo.InvariantCulture), TimeOnly.Parse(time, CultureInfo.InvariantCulture)),
            Is.EqualTo(Instant(instant)));

    [Test]
    public void Should_AnswerInUtc_When_AnInstantIsFound() =>
        Assert.That(Zone("Europe/Sofia").InstantOf(new DateOnly(2026, 7, 1), new TimeOnly(9, 0)).Offset, Is.EqualTo(TimeSpan.Zero));

    [TestCase("2026-03-28T21:59Z", "2026-03-28")]
    [TestCase("2026-03-28T22:00Z", "2026-03-29")]
    [TestCase("2026-10-24T21:00Z", "2026-10-25")]
    [TestCase("2026-10-25T21:59Z", "2026-10-25")]
    [TestCase("2026-10-25T22:00Z", "2026-10-26")]
    public void Should_FindThePersonsDay_When_UtcMayBeOnAnotherOne(string instant, string day) =>
        Assert.That(
            Zone("Europe/Sofia").DayOf(Instant(instant)),
            Is.EqualTo(DateOnly.Parse(day, CultureInfo.InvariantCulture)));

    private static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);

    private static DateTimeOffset Instant(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
