namespace Samples.Concurrency;

public interface IReminderSender
{
    Task SendAsync(Guid bookingId, CancellationToken ct);
}
