namespace Samples.Queries;

public sealed record DailyTotal(DateOnly Day, long TotalMinor, long RunningMinor);
