using Microsoft.Extensions.DependencyInjection;
using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class RetryingPriceCatalogTests
{
    [Test]
    public async Task Should_ReturnThePrice_When_TheThirdReadSucceeds()
    {
        var script = new TimingOutPriceCatalog.Script { TimeoutsBeforeSuccess = 2 };
        await using var provider = NewProvider(script);
        await using var scope = provider.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IPriceCatalog>();

        var price = await catalog.FindPriceMinorAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.That((price, script.Reads), Is.EqualTo((1050L, 3)));
    }

    [Test]
    public async Task Should_StopReading_When_EveryAttemptTimesOut()
    {
        var script = new TimingOutPriceCatalog.Script { TimeoutsBeforeSuccess = 10 };
        await using var provider = NewProvider(script);
        await using var scope = provider.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IPriceCatalog>();

        await Assert.ThrowsAsync<TimeoutException>(
            () => catalog.FindPriceMinorAsync(Guid.CreateVersion7(), CancellationToken.None));

        Assert.That(script.Reads, Is.EqualTo(3));
    }

    [Test]
    public async Task Should_SendAWriteOnce_When_ItTimesOut()
    {
        var script = new TimingOutPriceCatalog.Script();
        await using var provider = NewProvider(script);
        await using var scope = provider.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IPriceCatalog>();

        await Assert.ThrowsAsync<TimeoutException>(
            () => catalog.ChangePriceAsync(Guid.CreateVersion7(), 1050, CancellationToken.None));

        Assert.That(script.Writes, Is.EqualTo(1));
    }

    private static ServiceProvider NewProvider(TimingOutPriceCatalog.Script script) =>
        new ServiceCollection().AddSingleton(script).AddPriceCatalog<TimingOutPriceCatalog>().BuildServiceProvider();
}
