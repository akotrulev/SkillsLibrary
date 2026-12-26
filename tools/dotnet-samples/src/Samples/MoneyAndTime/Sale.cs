namespace Samples.MoneyAndTime;

public sealed class Sale
{
    private Sale() { }

    public required Guid Id { get; init; }
    public required Money Price { get; init; }
    public required DateTimeOffset SoldAt { get; init; }
    public required DateOnly DueOn { get; init; }

    public static Sale Of(Money price, DateOnly dueOn, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), Price = price, SoldAt = now, DueOn = dueOn };
}
