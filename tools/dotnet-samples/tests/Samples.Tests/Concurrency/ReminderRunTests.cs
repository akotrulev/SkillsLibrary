using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class ReminderRunTests
{
    [Test]
    public async Task Should_SendFourAtOnce_When_ThereAreManyReminders()
    {
        var bookings = Enumerable.Range(0, 50).Select(_ => Guid.CreateVersion7()).ToList();
        var sender = new ReminderSenderStub(expectedAtOnce: 4);

        var run = new ReminderRun(sender).SendAllAsync(bookings, CancellationToken.None);
        await sender.WaitUntilReachedAsync();
        sender.Release();
        await run;

        Assert.That(sender.RunningAtOnce.Max(), Is.EqualTo(4));
        Assert.That(sender.Sent, Is.EquivalentTo(bookings));
    }
}
