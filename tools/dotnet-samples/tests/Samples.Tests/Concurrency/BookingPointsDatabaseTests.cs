using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Samples.Concurrency;
using Samples.Tests.Persistence;

namespace Samples.Tests.Concurrency;

[Category("Database")]
public sealed class BookingPointsDatabaseTests
{
    private readonly BookingsDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_ChangeNothing_When_TheMessageIsRepeated()
    {
        var customer = await NewCustomerAsync();
        var message = MessageFor(customer);
        await HandleAsync(message);

        var changed = await HandleAsync(message);

        Assert.That((changed, await PointsOfAsync(customer)), Is.EqualTo((false, 10)));
    }

    [Test]
    public async Task Should_AddThePointsOnce_When_TheMessageArrivesTwiceAtTheSameMoment()
    {
        var customer = await NewCustomerAsync();
        var message = MessageFor(customer);
        var together = new MeetBeforeCommand(2);

        var changed = await Task.WhenAll(HandleAsync(message, together), HandleAsync(message, together));

        Assert.That(changed, Is.EquivalentTo(new[] { true, false }));
        Assert.That(await PointsOfAsync(customer), Is.EqualTo(10));
    }

    [Test]
    public async Task Should_AddThePointsTwice_When_TwoBookingsAreConfirmed()
    {
        var customer = await NewCustomerAsync();
        await HandleAsync(MessageFor(customer));

        await HandleAsync(MessageFor(customer));

        Assert.That(await PointsOfAsync(customer), Is.EqualTo(20));
    }

    [Test]
    public async Task Should_AddThePointsOnce_When_TheFirstCommitFails()
    {
        var customer = await NewCustomerAsync();
        var fault = new CommitFault();

        var changed = await HandleAsync(MessageFor(customer), fault);

        Assert.That((changed, fault.Commits, await PointsOfAsync(customer)), Is.EqualTo((true, 2, 10)));
    }

    [Test]
    public async Task Should_HandleTheMessageLater_When_TheFirstAttemptFailed()
    {
        var customer = Guid.CreateVersion7();
        var message = MessageFor(customer);
        await Assert.ThrowsAsync<InvalidOperationException>(() => HandleAsync(message));
        await _database.SaveAsync(new PointsAccount { CustomerId = customer });

        var changed = await HandleAsync(message);

        Assert.That((changed, await PointsOfAsync(customer)), Is.EqualTo((true, 10)));
    }

    private async Task<Guid> NewCustomerAsync() =>
        (await _database.SaveAsync(new PointsAccount { CustomerId = Guid.CreateVersion7() })).CustomerId;

    private static BusMessage MessageFor(Guid customer) => new(
        Guid.CreateVersion7(),
        BookingConfirmed.Name,
        JsonSerializer.Serialize(new { bookingId = Guid.CreateVersion7(), customerId = customer }),
        new Dictionary<string, string>());

    private async Task<bool> HandleAsync(BusMessage message, params IInterceptor[] interceptors)
    {
        await using var db = _database.NewContext(interceptors);
        return await new BookingPointsConsumer(db, new FakeTimeProvider(BookingsDatabase.Noon))
            .HandleAsync(message, CancellationToken.None);
    }

    private async Task<int> PointsOfAsync(Guid customer)
    {
        await using var db = _database.NewContext();
        return await db.PointsAccounts.Where(a => a.CustomerId == customer).Select(a => a.Points).SingleAsync();
    }
}
