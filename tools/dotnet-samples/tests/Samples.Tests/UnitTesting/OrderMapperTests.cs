using Samples.Tests.Persistence;
using Samples.UnitTesting;

namespace Samples.Tests.UnitTesting;

public sealed class OrderMapperTests
{
    [Test]
    public Task Should_MapEveryOrderField_When_OrderIsMapped()
    {
        var order = new OrderBuilder().Build();

        var dto = OrderMapper.ToDto(order);

        return Verify(dto);
    }
}
