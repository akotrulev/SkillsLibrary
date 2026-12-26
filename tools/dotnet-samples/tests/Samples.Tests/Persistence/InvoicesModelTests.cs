using Microsoft.EntityFrameworkCore;
using Samples.Persistence.SqlServer;

namespace Samples.Tests.Persistence;

public sealed class InvoicesModelTests
{
    [Test]
    public void Should_map_the_version_to_rowversion_When_the_engine_is_SQL_Server()
    {
        using var db = NewOfflineContext();

        var version = db.Model.FindEntityType(typeof(Invoice))!.FindProperty(nameof(Invoice.Version))!;

        Assert.That((version.GetColumnType(), version.IsConcurrencyToken), Is.EqualTo(("rowversion", true)));
    }

    [Test]
    public void Should_bound_the_sort_column_on_its_own_When_the_next_page_is_read()
    {
        using var db = NewOfflineContext();
        var last = new InvoiceCursor(OrderBuilder.Noon, Guid.CreateVersion7());

        var sql = db.Invoices.NextPage(Guid.CreateVersion7(), last, 20).ToQueryString();

        Assert.That(sql, Does.Contain(
            "[i].[issued_at] <= @last_IssuedAt AND ([i].[issued_at] < @last_IssuedAt OR [i].[id] < @last_Id)"));
    }

    private static InvoicesDbContext NewOfflineContext() =>
        new(new DbContextOptionsBuilder<InvoicesDbContext>().UseSqlServer("Server=unused").Options);
}
