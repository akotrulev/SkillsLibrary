using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

[Category("Database")]
public sealed class OutboxDatabaseTests
{
    private readonly BookingsDatabase _database = new();
    private FakeTimeProvider _clock = null!;

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [SetUp]
    public async Task EmptyTheOutbox()
    {
        _clock = new FakeTimeProvider(BookingsDatabase.Noon);
        await using var db = _database.NewContext();
        await db.Outbox.ExecuteDeleteAsync();
    }

    [Test]
    public async Task Should_TakeOtherRows_When_AnotherDispatcherHoldsTheFirstOnes()
    {
        var ids = await AddMessagesAsync(2 * OutboxClaims.BatchSize);
        await using var first = _database.NewContextWithoutRetries();
        await using var second = _database.NewContextWithoutRetries();
        await using var open = await first.Database.BeginTransactionAsync();

        var held = await first.Outbox.ClaimAsync(BookingsDatabase.Noon, CancellationToken.None);
        var others = await second.Outbox.ClaimAsync(BookingsDatabase.Noon, CancellationToken.None);

        Assert.That((held.Count, others.Count), Is.EqualTo((OutboxClaims.BatchSize, OutboxClaims.BatchSize)));
        Assert.That(held.Concat(others).Select(m => m.Id), Is.EquivalentTo(ids));
    }

    [Test]
    public async Task Should_PublishEachMessageOnce_When_TwoDispatchersClaimAtTheSameMoment()
    {
        var ids = await AddMessagesAsync(2 * OutboxClaims.BatchSize);
        var publisher = new RecordingPublisher();
        var together = new MeetBeforeCommand(2);

        await Task.WhenAll(DispatchAsync(publisher, together), DispatchAsync(publisher, together));

        Assert.That(publisher.Received.Select(m => m.Id), Is.EquivalentTo(ids));
    }

    [Test]
    public async Task Should_NotSendAgain_When_TheMessageWasSent()
    {
        await AddMessagesAsync(1);
        await DispatchAsync(new RecordingPublisher());
        _clock.Advance(TimeSpan.FromDays(1));

        var claimed = await DispatchAsync(new RecordingPublisher());

        Assert.That(claimed, Is.Zero);
    }

    [TestCase(59, 0)]
    [TestCase(60, 1)]
    public async Task Should_OfferTheMessageAgainAfterAMinute_When_ADispatcherDiedWithIt(int seconds, int expected)
    {
        await AddMessagesAsync(1);
        await using var db = _database.NewContext();
        await db.Outbox.ClaimAsync(BookingsDatabase.Noon, CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(seconds));

        var claimed = await DispatchAsync(new RecordingPublisher());

        Assert.That(claimed, Is.EqualTo(expected));
    }

    [TestCase(9, 0)]
    [TestCase(10, 1)]
    public async Task Should_WaitTenSeconds_When_TheFirstAttemptFailed(int seconds, int expected)
    {
        await AddMessagesAsync(1);
        await DispatchAsync(Broken());
        _clock.Advance(TimeSpan.FromSeconds(seconds));

        var claimed = await DispatchAsync(new RecordingPublisher());

        Assert.That(claimed, Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_SendTheOthers_When_OneMessageFails()
    {
        var ids = await AddMessagesAsync(3);
        var publisher = new RecordingPublisher((message, _) =>
            message.Id == ids[0] ? throw new InvalidOperationException("The broker refuses this one.") : Task.CompletedTask);

        await DispatchAsync(publisher);

        await using var db = _database.NewContext();
        var sent = await db.Outbox.Where(m => m.SentAt != null).Select(m => m.Id).ToListAsync();
        Assert.That(sent, Is.EquivalentTo(ids[1..]));
    }

    [Test]
    public async Task Should_CountAFailedAttempt_When_TheBrokerDoesNotAnswer()
    {
        await AddMessagesAsync(1);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var silent = new RecordingPublisher((_, ct) =>
        {
            asked.SetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, _clock, ct);
        });

        var dispatch = DispatchAsync(silent);
        await asked.Task;
        _clock.Advance(TimeSpan.FromSeconds(2));
        await dispatch.WaitAsync(TimeSpan.FromSeconds(20));

        var stored = await SingleAsync();
        Assert.That((stored.Attempts, stored.LastError, stored.SentAt), Is.EqualTo((1, "TaskCanceledException", (DateTimeOffset?)null)));
    }

    [TestCase(8, false)]
    [TestCase(9, true)]
    public async Task Should_ParkTheMessage_When_TheTenthAttemptFails(int earlierAttempts, bool parked)
    {
        await AddMessagesAsync(1);
        await SetAttemptsAsync(earlierAttempts);

        await DispatchAsync(Broken());

        var stored = await SingleAsync();
        Assert.That(stored.ParkedAt, Is.EqualTo(parked ? BookingsDatabase.Noon : (DateTimeOffset?)null));
    }

    [Test]
    public async Task Should_NotOfferTheMessage_When_ItIsParked()
    {
        await AddMessagesAsync(1);
        await SetAttemptsAsync(9);
        await DispatchAsync(Broken());
        _clock.Advance(TimeSpan.FromDays(1));

        var claimed = await DispatchAsync(new RecordingPublisher());

        Assert.That(claimed, Is.Zero);
    }

    [Test]
    public async Task Should_ParkWithoutPublishing_When_TheProcessDiedInTheLastAttempt()
    {
        await AddMessagesAsync(1);
        await SetAttemptsAsync(OutboxDispatcher.MaxAttempts);
        var publisher = new RecordingPublisher();

        await DispatchAsync(publisher);

        var stored = await SingleAsync();
        Assert.That((publisher.Received.Count, stored.ParkedAt), Is.EqualTo((0, (DateTimeOffset?)BookingsDatabase.Noon)));
    }

    [Test]
    public async Task Should_KeepTheNewClaim_When_AnOlderAttemptFailsLate()
    {
        await AddMessagesAsync(1);
        var late = new RecordingPublisher(async (_, ct) =>
        {
            await using var other = _database.NewContext();
            await other.Outbox.ClaimAsync(BookingsDatabase.Noon.AddMinutes(1), ct);
            throw new InvalidOperationException("Too late.");
        });

        await DispatchAsync(late);

        var stored = await SingleAsync();
        Assert.That((stored.Attempts, stored.NextAttemptAt), Is.EqualTo((2, BookingsDatabase.Noon.AddMinutes(2))));
    }

    [Test]
    public async Task Should_ContinueTheTraceOfTheRequest_When_TheMessageIsPublishedLater()
    {
        using var sdk = Sdk.CreateTracerProviderBuilder().AddSource("App.Bookings").Build();
        using var request = new Activity("POST /bookings").Start();
        await AddMessagesAsync(1);
        request.Stop();
        var publisher = new RecordingPublisher();

        await DispatchAsync(publisher);

        var parent = ActivityContext.Parse(publisher.Received.Single().Headers["traceparent"], null);
        Assert.That(parent.TraceId, Is.EqualTo(request.TraceId));
        Assert.That(parent.SpanId, Is.Not.EqualTo(request.SpanId));
    }

    private static RecordingPublisher Broken() => new((_, _) => throw new InvalidOperationException("The broker is down."));

    private async Task<int> DispatchAsync(IMessagePublisher publisher, params IInterceptor[] interceptors)
    {
        await using var db = _database.NewContext(interceptors);
        await using var services = new ServiceCollection().AddMetrics().AddSingleton<OutboxMetrics>().BuildServiceProvider();
        return await new OutboxDispatcher(
                db, publisher, services.GetRequiredService<OutboxMetrics>(), _clock, NullLogger<OutboxDispatcher>.Instance)
            .DispatchAsync(CancellationToken.None);
    }

    private async Task<Guid[]> AddMessagesAsync(int count)
    {
        var messages = Enumerable.Range(0, count)
            .Select(_ => OutboxMessage.Of(
                BookingConfirmed.Name, new BookingConfirmed(Guid.CreateVersion7(), Guid.CreateVersion7()), BookingsDatabase.Noon))
            .ToArray();
        await using var db = _database.NewContext();
        db.Outbox.AddRange(messages);
        await db.SaveChangesAsync();
        return [.. messages.Select(m => m.Id)];
    }

    private async Task SetAttemptsAsync(int attempts)
    {
        await using var db = _database.NewContext();
        await db.Outbox.ExecuteUpdateAsync(set => set.SetProperty(m => m.Attempts, attempts));
    }

    private async Task<OutboxMessage> SingleAsync()
    {
        await using var db = _database.NewContext();
        return await db.Outbox.AsNoTracking().SingleAsync();
    }
}
