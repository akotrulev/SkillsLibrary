using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Samples.Caching;

namespace Samples.Tests.Caching;

public sealed class AddPriceHandlerTests
{
    private static readonly AddPrice Command = new(Guid.CreateVersion7(), "SKU-1", "EUR", 200);

    [Test]
    public async Task Should_ShowTheNewPrice_When_AReaderFilledTheCacheDuringTheSave()
    {
        var time = new FakeTimeProvider();
        using var source = new PriceListSourceStub();
        source.SetPrice(Command.TenantId, 100);
        using var replica = new Replica(source, time);
        var save = new SaveDuringARead(replica, source);
        await using var db = new PricingDbContext(
            new DbContextOptionsBuilder<PricingDbContext>().UseNpgsql("Host=unused").AddInterceptors(save).Options);

        await new AddPriceHandler(db, replica.Prices, time).HandleAsync(Command, CancellationToken.None);

        Assert.That(await replica.PriceAsync(Command.TenantId), Is.EqualTo(200));
    }
}
