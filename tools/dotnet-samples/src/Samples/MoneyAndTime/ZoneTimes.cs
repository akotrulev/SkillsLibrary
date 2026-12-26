namespace Samples.MoneyAndTime;

public static class ZoneTimes
{
    /// <summary>
    /// The instant a clock in this zone shows the time. A time shown twice is the first one;
    /// a time that is skipped moves forward by the gap.
    /// </summary>
    public static DateTimeOffset InstantOf(this TimeZoneInfo zone, DateOnly day, TimeOnly time)
    {
        var shown = new DateTimeOffset(day, time, TimeSpan.Zero);
        var before = shown - zone.GetUtcOffset(shown.AddDays(-1));
        var after = shown - zone.GetUtcOffset(shown.AddDays(1));
        return zone.Shows(shown, after) && !zone.Shows(shown, before) ? after : before;
    }

    public static DateOnly DayOf(this TimeZoneInfo zone, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    private static bool Shows(this TimeZoneInfo zone, DateTimeOffset shown, DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, zone).DateTime == shown.DateTime;
}
