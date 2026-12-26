using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

[Category("Database")]
public sealed class BookSeatDatabaseTests
{
    private readonly BookingsDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_StoreTheEventWithTheBooking_When_ASeatIsBooked()
    {
        var command = await NewCommandAsync();

        var result = await BookAsync(command, "key-1");

        Assert.That(result.Outcome, Is.EqualTo(BookSeatOutcome.Booked));
        Assert.That(await StoredAsync(command), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Should_AnswerWithTheFirstBooking_When_TheRequestIsRepeated()
    {
        var command = await NewCommandAsync();
        var first = await BookAsync(command, "key-1");

        var second = await BookAsync(command, "key-1");

        Assert.That(second, Is.EqualTo(first));
        Assert.That(await StoredAsync(command), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Should_BookOnce_When_TheSameRequestArrivesTwiceAtTheSameMoment()
    {
        var command = await NewCommandAsync();
        var together = new MeetBeforeSaving(2);

        var results = await Task.WhenAll(BookAsync(command, "key-1", together), BookAsync(command, "key-1", together));

        Assert.That(results[1], Is.EqualTo(results[0]));
        Assert.That(results[0].Outcome, Is.EqualTo(BookSeatOutcome.Booked));
        Assert.That(await StoredAsync(command), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Should_SayTheSeatIsTaken_When_TwoCustomersBookItAtTheSameMoment()
    {
        var command = await NewCommandAsync();
        var rival = command with { CustomerId = Guid.CreateVersion7() };
        var together = new MeetBeforeSaving(2);

        var results = await Task.WhenAll(BookAsync(command, "key-1", together), BookAsync(rival, "key-2", together));

        Assert.That(results.Select(r => r.Outcome), Is.EquivalentTo(new[] { BookSeatOutcome.Booked, BookSeatOutcome.SeatTaken }));
        Assert.That(await StoredAsync(command), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Should_RefuseTheKey_When_ItCameWithAnotherRequest()
    {
        var command = await NewCommandAsync();
        await BookAsync(command, "key-1");

        var result = await BookAsync(command with { Seat = 2 }, "key-1");

        Assert.That(result, Is.EqualTo(new BookSeatResult(BookSeatOutcome.KeyUsedForAnotherRequest)));
        Assert.That(await StoredAsync(command), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Should_KeepKeysApart_When_TwoCustomersUseTheSameOne()
    {
        var command = await NewCommandAsync();
        await BookAsync(command, "key-1");

        var result = await BookAsync(command with { CustomerId = Guid.CreateVersion7(), Seat = 2 }, "key-1");

        Assert.That(result.Outcome, Is.EqualTo(BookSeatOutcome.Booked));
    }

    private async Task<BookSeat> NewCommandAsync()
    {
        var session = await _database.AddSessionAsync();
        return new BookSeat(session.Id, Guid.CreateVersion7(), 1);
    }

    private async Task<BookSeatResult> BookAsync(BookSeat command, string key, params IInterceptor[] interceptors)
    {
        await using var db = _database.NewContext(interceptors);
        return await new BookSeatHandler(db, new FakeTimeProvider(BookingsDatabase.Noon))
            .HandleAsync(command, key, CancellationToken.None);
    }

    private async Task<(int Bookings, int Events)> StoredAsync(BookSeat command)
    {
        await using var db = _database.NewContext();
        var bookings = await db.Bookings.Where(b => b.SessionId == command.SessionId).Select(b => b.Id).ToListAsync();
        var payloads = await db.Outbox.Select(m => m.Payload).ToListAsync();
        return (bookings.Count, payloads.Count(p => bookings.Any(id => p.Contains(id.ToString(), StringComparison.Ordinal))));
    }
}
