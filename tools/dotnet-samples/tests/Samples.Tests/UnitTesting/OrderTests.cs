using Samples.Tests.Persistence;

namespace Samples.Tests.UnitTesting;

public sealed class OrderTests
{
    [Test]
    public void Should_RefuseASecondCancellation_When_TheOrderIsCancelled()
    {
        var order = new OrderBuilder().ForCustomer(Guid.CreateVersion7()).Build();
        order.TryCancel();

        Assert.That(order.TryCancel(), Is.False);
    }
}
