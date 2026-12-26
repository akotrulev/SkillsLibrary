using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class PaymentsRegistrationTests
{
    [Test]
    public void Should_WrapTheHandler_When_PaymentsAreRegistered()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(Substitute.For<IPaymentGateway>())
            .AddPayments()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<RefundPayment, RefundResult>>();

        Assert.That(handler, Is.InstanceOf<LoggingHandler<RefundPayment, RefundResult>>());
    }

    [Test]
    public async Task Should_ReturnTheInnerResult_When_TheHandlerIsWrapped()
    {
        var inner = Substitute.For<ICommandHandler<RefundPayment, RefundResult>>();
        var command = new RefundPayment(Guid.CreateVersion7(), 1050, DateTimeOffset.UnixEpoch);
        inner.HandleAsync(command, CancellationToken.None).Returns(RefundResult.WindowClosed);
        var wrapped = new LoggingHandler<RefundPayment, RefundResult>(
            inner, NullLogger<LoggingHandler<RefundPayment, RefundResult>>.Instance);

        var result = await wrapped.HandleAsync(command, CancellationToken.None);

        Assert.That(result, Is.EqualTo(RefundResult.WindowClosed));
    }
}
