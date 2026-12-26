using Microsoft.EntityFrameworkCore;
using Samples.Persistence;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

public sealed class OrderPagesTests
{
    [Test]
    public void Should_CompareTheCursorAsOneRowValue_When_TheNextPageIsRead()
    {
        using var db = new OrdersDbContext(
            new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql("Host=unused").Options);
        var last = new OrderCursor(OrderBuilder.Noon, Guid.CreateVersion7());

        var sql = db.Orders.NextPage(Guid.CreateVersion7(), last, 20).ToQueryString();

        Assert.That(sql, Does.Contain("AND (o.placed_at, o.id) < (@last_PlacedAt, @last_Id)"));
    }
}
