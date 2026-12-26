namespace Samples.MoneyAndTime;

public sealed class BusinessCalendar(TimeProvider clock, TimeZoneInfo zone)
{
    public DateOnly Today => zone.DayOf(clock.GetUtcNow());

    public (DateTimeOffset Start, DateTimeOffset End) BoundsOf(DateOnly day) =>
        (zone.InstantOf(day, TimeOnly.MinValue), zone.InstantOf(day.AddDays(1), TimeOnly.MinValue));
}
