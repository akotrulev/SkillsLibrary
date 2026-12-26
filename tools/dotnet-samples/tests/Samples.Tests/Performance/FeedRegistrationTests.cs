using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Samples.Performance;
using Samples.Queries;

namespace Samples.Tests.Performance;

public sealed class FeedRegistrationTests
{
    [Test]
    public void Should_UseTheGeneratedCode_When_AnEndpointReturnsPayments()
    {
        using var provider = new ServiceCollection().AddLogging().AddPaymentFeed().BuildServiceProvider();

        var json = provider.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        Assert.That(
            json.GetTypeInfo(typeof(IReadOnlyList<PaymentItem>)).OriginatingResolver, Is.SameAs(FeedJson.Default));
    }
}
