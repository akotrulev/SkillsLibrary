using Samples.MoneyAndTime;

namespace Samples.Tests.MoneyAndTime;

public sealed class MoneyAllocatorTests
{
    [TestCase(101, new long[] { 0, 1, 1 }, new long[] { 0, 51, 50 })]
    [TestCase(-101, new long[] { 0, 1, 1 }, new long[] { 0, -51, -50 })]
    [TestCase(1000, new long[] { 50, 30, 20 }, new long[] { 500, 300, 200 })]
    [TestCase(5, new long[] { 3, 7 }, new long[] { 2, 3 })]
    [TestCase(0, new long[] { 1, 2 }, new long[] { 0, 0 })]
    [TestCase(long.MaxValue, new long[] { long.MaxValue, long.MaxValue }, new long[] { 4611686018427387904, 4611686018427387903 })]
    public void Should_ShareByWeight_When_TheWeightsDiffer(long amountMinor, long[] weights, long[] shares) =>
        Assert.That(MoneyAllocator.Allocate(amountMinor, weights), Is.EqualTo(shares));

    [TestCase(new long[0])]
    [TestCase(new long[] { 0, 0 })]
    [TestCase(new long[] { 2, -1 })]
    public void Should_Refuse_When_TheWeightsMakeNoSense(long[] weights) =>
        Assert.Throws<ArgumentException>(() => MoneyAllocator.Allocate(100, weights));
}
