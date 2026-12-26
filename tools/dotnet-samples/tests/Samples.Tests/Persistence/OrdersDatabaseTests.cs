using Microsoft.EntityFrameworkCore;
using Samples.Persistence;

namespace Samples.Tests.Persistence;

[Category("Database")]
public sealed class OrdersDatabaseTests
{
    private readonly OrdersDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_throw_When_the_row_changed_after_it_was_read()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var first = _database.NewContext();
        await using var second = _database.NewContext();
        var firstCopy = await first.Orders.SingleAsync(o => o.Id == placed.Id);
        var secondCopy = await second.Orders.SingleAsync(o => o.Id == placed.Id);
        firstCopy.TryCancel();
        secondCopy.TryCancel();
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Test]
    public async Task Should_report_a_conflict_When_the_row_changed_after_it_was_read()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();
        await db.Orders.SingleAsync(o => o.Id == placed.Id);
        await TouchAsync(placed.Id);

        var result = await new OrderWriter(db).CancelAsync(placed.Id, CancellationToken.None);

        Assert.That(result, Is.EqualTo(CancelOrderResult.Conflict));
    }

    [Test]
    public async Task Should_cancel_the_order_When_it_is_pending()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();

        var result = await new OrderWriter(db).CancelAsync(placed.Id, CancellationToken.None);

        var stored = await _database.ReadAsync(placed.Id);
        Assert.That((result, stored.Status), Is.EqualTo((CancelOrderResult.Cancelled, OrderStatus.Cancelled)));
    }

    [Test]
    public async Task Should_change_no_row_When_ExecuteUpdate_gets_a_stale_version()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await TouchAsync(placed.Id);
        await using var db = _database.NewContext();

        var cancelled = await new OrderWriter(db).CancelVersionAsync(placed.Id, placed.Version, CancellationToken.None);

        var stored = await _database.ReadAsync(placed.Id);
        Assert.That((cancelled, stored.Status), Is.EqualTo((false, OrderStatus.Pending)));
    }

    [Test]
    public async Task Should_change_the_row_When_ExecuteUpdate_gets_the_current_version()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();

        var cancelled = await new OrderWriter(db).CancelVersionAsync(placed.Id, placed.Version, CancellationToken.None);

        var stored = await _database.ReadAsync(placed.Id);
        Assert.That((cancelled, stored.Status), Is.EqualTo((true, OrderStatus.Cancelled)));
    }

    [Test]
    public async Task Should_replace_the_order_once_When_the_first_commit_fails()
    {
        var customerId = Guid.CreateVersion7();
        var placed = await _database.PlaceAsync(new OrderBuilder().ForCustomer(customerId).Build());
        var replacement = new OrderBuilder().ForCustomer(customerId).Build();
        var fault = new CommitFault();
        await using var db = _database.NewContext(options => options.AddInterceptors(fault));

        var replaced = await new OrderWriter(db)
            .ReplaceAsync(placed.Id, placed.Version, replacement, CancellationToken.None);

        await using var check = _database.NewContext();
        var stored = await check.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .ToDictionaryAsync(o => o.Id, o => o.Status);
        Assert.Multiple(() =>
        {
            Assert.That(replaced, Is.True);
            Assert.That(fault.Commits, Is.EqualTo(2));
            Assert.That(stored, Is.EquivalentTo(new Dictionary<Guid, OrderStatus>
            {
                [placed.Id] = OrderStatus.Cancelled,
                [replacement.Id] = OrderStatus.Pending,
            }));
        });
    }

    [Test]
    public async Task Should_keep_every_digit_When_a_decimal_is_stored()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().WithExchangeRate(1.08765432m).Build());

        var stored = await _database.ReadAsync(placed.Id);

        Assert.That(stored.ExchangeRate, Is.EqualTo(1.08765432m));
    }

    [Test]
    public async Task Should_return_each_order_once_When_page_ends_fall_between_equal_times()
    {
        var customerId = Guid.CreateVersion7();
        var placed = await Task.WhenAll(Enumerable.Range(0, 7).Select(_ =>
            _database.PlaceAsync(new OrderBuilder().ForCustomer(customerId).Build())));
        await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();
        var queries = new OrderQueries(db);

        var first = await queries.FirstPageAsync(customerId, 3, CancellationToken.None);
        var second = await queries.NextPageAsync(customerId, CursorAfter(first), 3, CancellationToken.None);
        var third = await queries.NextPageAsync(customerId, CursorAfter(second), 3, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(new[] { first.Count, second.Count, third.Count }, Is.EqualTo(new[] { 3, 3, 1 }));
            Assert.That(
                first.Concat(second).Concat(third).Select(o => o.Id),
                Is.EquivalentTo(placed.Select(o => o.Id)));
        });
    }

    [Test]
    public async Task Should_return_newest_first_When_times_differ()
    {
        var customerId = Guid.CreateVersion7();
        var older = await _database.PlaceAsync(
            new OrderBuilder().ForCustomer(customerId).PlacedAt(OrderBuilder.Noon.AddHours(-1)).Build());
        var newer = await _database.PlaceAsync(new OrderBuilder().ForCustomer(customerId).Build());
        await using var db = _database.NewContext();
        var queries = new OrderQueries(db);

        var first = await queries.FirstPageAsync(customerId, 1, CancellationToken.None);
        var second = await queries.NextPageAsync(customerId, CursorAfter(first), 1, CancellationToken.None);

        Assert.That(first.Concat(second).Select(o => o.Id), Is.EqualTo(new[] { newer.Id, older.Id }));
    }

    [Test]
    public async Task Should_load_the_lines_in_the_same_query_When_they_are_projected()
    {
        var customerId = Guid.CreateVersion7();
        var placed = await _database.PlaceAsync(new OrderBuilder().ForCustomer(customerId).Build());
        await using var db = _database.NewContext();

        var orders = await new OrderQueries(db).LatestWithLinesAsync(customerId, 10, CancellationToken.None);

        Assert.That(
            orders.Single().Lines,
            Is.EqualTo(new[] { new OrderLineItem(placed.Lines[0].ProductId, 2) }));
    }

    [Test]
    public async Task Should_return_the_status_When_the_query_is_compiled()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();

        var status = await CompiledOrderQueries.StatusById(db, placed.Id, CancellationToken.None);

        Assert.That(status, Is.EqualTo(OrderStatus.Pending));
    }

    private static OrderCursor CursorAfter(IReadOnlyList<OrderListItem> page) => new(page[^1].PlacedAt, page[^1].Id);

    private async Task TouchAsync(Guid id)
    {
        await using var db = _database.NewContext();
        await db.Orders.Where(o => o.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, OrderStatus.Pending));
    }
}
