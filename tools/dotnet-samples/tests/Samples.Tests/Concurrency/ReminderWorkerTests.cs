using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class ReminderWorkerTests
{
    private static readonly Guid[] Bookings =
    [
        Guid.Parse("0198c0de-0000-7000-8000-000000000001"),
        Guid.Parse("0198c0de-0000-7000-8000-000000000002"),
        Guid.Parse("0198c0de-0000-7000-8000-000000000003"),
    ];

    private FakeLogger<ReminderWorker> _log = null!;
    private ReminderQueue _queue = null!;

    [SetUp]
    public async Task FillTheQueue()
    {
        _log = new FakeLogger<ReminderWorker>();
        _queue = new ReminderQueue();
        await Task.WhenAll(Bookings.Select(id => _queue.EnqueueAsync(id, CancellationToken.None).AsTask()));
    }

    [Test]
    public async Task Should_SendTheNextReminders_When_OneFails()
    {
        var sender = new ReminderSenderStub(expectedAtOnce: 1, failing: Bookings[0]);
        using var worker = await StartAsync(sender);
        sender.Release();

        await worker.StopAsync(CancellationToken.None);

        Assert.That(sender.Sent, Is.EqualTo(Bookings[1..]));
        Assert.That(
            _log.Collector.GetSnapshot().Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Error, $"The reminder for booking {Bookings[0]} was not sent") }));
    }

    [Test]
    public async Task Should_SendWhatIsWaiting_When_TheServiceStops()
    {
        var sender = new ReminderSenderStub(expectedAtOnce: 1);
        using var worker = await StartAsync(sender);
        await sender.WaitUntilReachedAsync();

        var stop = worker.StopAsync(CancellationToken.None);
        sender.Release();
        await stop;

        Assert.That(sender.Sent, Is.EqualTo(Bookings));
    }

    [Test]
    public async Task Should_SayWhatWasLost_When_TheTimeToStopIsOver()
    {
        var sender = new ReminderSenderStub(expectedAtOnce: 1);
        using var worker = await StartAsync(sender);
        await sender.WaitUntilReachedAsync();

        await worker.StopAsync(new CancellationToken(canceled: true));

        Assert.That(sender.Sent, Is.Empty);
        Assert.That(_log.LatestRecord.Message, Is.EqualTo("The service stopped with 2 reminders not sent"));
    }

    private async Task<ReminderWorker> StartAsync(IReminderSender sender)
    {
        var services = new ServiceCollection().AddScoped(_ => sender).BuildServiceProvider();
        var worker = new ReminderWorker(_queue, services.GetRequiredService<IServiceScopeFactory>(), _log);
        await worker.StartAsync(CancellationToken.None);
        return worker;
    }
}
