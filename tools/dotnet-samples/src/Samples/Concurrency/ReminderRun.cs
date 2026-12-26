namespace Samples.Concurrency;

public sealed class ReminderRun(IReminderSender reminders)
{
    public const int AtOnce = 4;

    public Task SendAllAsync(IReadOnlyList<Guid> bookingIds, CancellationToken ct) =>
        Parallel.ForEachAsync(
            bookingIds,
            new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = ct },
            async (bookingId, token) => await reminders.SendAsync(bookingId, token));
}
