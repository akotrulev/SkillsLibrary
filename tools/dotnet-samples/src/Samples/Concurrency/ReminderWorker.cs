using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Samples.Concurrency;

public sealed class ReminderWorker(ReminderQueue queue, IServiceScopeFactory scopes, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var bookingId in queue.ReadAllAsync(stoppingToken))
            await SendAsync(bookingId, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Complete();
        if (ExecuteTask is { } running)
            await running.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await base.StopAsync(cancellationToken);
        if (queue.Waiting > 0)
            logger.LogWarning("The service stopped with {Waiting} reminders not sent", queue.Waiting);
    }

    private async Task SendAsync(Guid bookingId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IReminderSender>().SendAsync(bookingId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The reminder for booking {BookingId} was not sent", bookingId);
        }
    }
}
