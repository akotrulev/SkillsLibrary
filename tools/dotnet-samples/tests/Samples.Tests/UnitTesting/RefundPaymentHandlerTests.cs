using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Samples.Patterns;

namespace Samples.Tests.UnitTesting;

public sealed class RefundPaymentHandlerTests
{
    private static readonly DateTimeOffset PaidAt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly RefundPayment Command = new(Guid.CreateVersion7(), 1050, PaidAt);

    [Test]
    public async Task Should_RefundOnce_When_TheWindowIsOpen()
    {
        var gateway = Substitute.For<IPaymentGateway>();
        var clock = new FakeTimeProvider(PaidAt);
        var handler = new RefundPaymentHandler(gateway, clock);
        clock.Advance(TimeSpan.FromDays(30));

        var result = await handler.HandleAsync(Command, CancellationToken.None);

        Assert.That(result, Is.EqualTo(RefundResult.Refunded));
        await gateway.Received(1).RefundAsync(Command.PaymentId, 1050, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Should_RefuseTheRefund_When_TheWindowHasClosed()
    {
        var clock = new FakeTimeProvider(PaidAt);
        var handler = new RefundPaymentHandler(Substitute.For<IPaymentGateway>(), clock);
        clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromTicks(1));

        var result = await handler.HandleAsync(Command, CancellationToken.None);

        Assert.That(result, Is.EqualTo(RefundResult.WindowClosed));
    }
}
