using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

[Category("Database")]
public sealed class LocksDatabaseTests
{
    private static readonly Guid First = Guid.Parse("0198c0de-0000-7000-8000-000000000001");
    private static readonly Guid Second = Guid.Parse("0198c0de-0000-7000-8000-000000000002");

    private readonly BookingsDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_KeepTheLimit_When_TenCustomersJoinAtTheSameMoment()
    {
        var session = await _database.AddSessionAsync(waitlistLimit: 3);
        var together = new MeetBeforeCommand(10);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => JoinAsync(session.Id, Guid.CreateVersion7(), together)));

        Assert.That(
            (results.Count(r => r == WaitlistResult.Joined), results.Count(r => r == WaitlistResult.Full)), Is.EqualTo((3, 7)));
        Assert.That(await WaitingAsync(session.Id), Is.EqualTo(3));
    }

    [Test]
    public async Task Should_KeepOneEntry_When_ACustomerJoinsTwice()
    {
        var session = await _database.AddSessionAsync(waitlistLimit: 1);
        await JoinAsync(session.Id, First);

        var result = await JoinAsync(session.Id, First);

        Assert.That((result, await WaitingAsync(session.Id)), Is.EqualTo((WaitlistResult.Joined, 1)));
    }

    [Test]
    public async Task Should_SayTheSessionIsUnknown_When_ItDoesNotExist()
    {
        var result = await JoinAsync(Guid.CreateVersion7(), First);

        Assert.That(result, Is.EqualTo(WaitlistResult.SessionNotFound));
    }

    [Test]
    public async Task Should_GiveTheLeaseToOne_When_TwoReplicasAskAtTheSameMoment()
    {
        var together = new MeetBeforeCommand(2);

        var taken = await Task.WhenAll(TakeAsync("race", First, 0, together), TakeAsync("race", Second, 0, together));

        Assert.That(taken, Is.EquivalentTo(new[] { true, false }));
    }

    [TestCase(59, false)]
    [TestCase(60, true)]
    public async Task Should_GiveTheLeaseToAnother_When_ItHasExpired(int seconds, bool expected)
    {
        await TakeAsync($"expiry-{seconds}", First, 0);

        var taken = await TakeAsync($"expiry-{seconds}", Second, seconds);

        Assert.That(taken, Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_ExtendTheLease_When_ItsHolderAsksAgain()
    {
        await TakeAsync("extend", First, 0);
        await TakeAsync("extend", First, 30);

        var taken = await TakeAsync("extend", Second, 60);

        Assert.That(taken, Is.False);
    }

    [TestCase("0198c0de-0000-7000-8000-000000000001", true)]
    [TestCase("0198c0de-0000-7000-8000-000000000002", false)]
    public async Task Should_FreeTheLease_When_ItsHolderReleasesIt(string releasedBy, bool expected)
    {
        await TakeAsync($"release-{expected}", First, 0);
        await using var db = _database.NewContext();
        await LeasesAt(db, 0).ReleaseAsync($"release-{expected}", Guid.Parse(releasedBy), CancellationToken.None);

        var taken = await TakeAsync($"release-{expected}", Second, 0);

        Assert.That(taken, Is.EqualTo(expected));
    }

    private async Task<WaitlistResult> JoinAsync(Guid sessionId, Guid customerId, params IInterceptor[] interceptors)
    {
        await using var db = _database.NewContext(interceptors);
        return await new WaitlistWriter(db, new FakeTimeProvider(BookingsDatabase.Noon))
            .JoinAsync(sessionId, customerId, CancellationToken.None);
    }

    private async Task<int> WaitingAsync(Guid sessionId)
    {
        await using var db = _database.NewContext();
        return await db.Waitlist.CountAsync(e => e.SessionId == sessionId);
    }

    private async Task<bool> TakeAsync(string job, Guid holder, int secondsAfterNoon, params IInterceptor[] interceptors)
    {
        await using var db = _database.NewContext(interceptors);
        return await LeasesAt(db, secondsAfterNoon).TryTakeAsync(job, holder, TimeSpan.FromMinutes(1), CancellationToken.None);
    }

    private static JobLeases LeasesAt(BookingsDbContext db, int secondsAfterNoon) =>
        new(db, new FakeTimeProvider(BookingsDatabase.Noon.AddSeconds(secondsAfterNoon)));
}
