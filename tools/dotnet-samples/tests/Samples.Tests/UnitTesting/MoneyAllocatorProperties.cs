using CsCheck;
using Samples.MoneyAndTime;

namespace Samples.Tests.UnitTesting;

public sealed class MoneyAllocatorProperties
{
    private static readonly Gen<long> AmountMinor = Gen.Long[-100_000_000, 100_000_000];
    private static readonly Gen<int> Parts = Gen.Int[1, 50];

    [Test]
    public void Should_PreserveTheTotal_When_AnAmountIsAllocatedAcrossParts()
    {
        Gen.Select(AmountMinor, Parts).Sample((amountMinor, parts) =>
        {
            var shares = MoneyAllocator.Allocate(amountMinor, parts);

            Assert.That(shares.Sum(), Is.EqualTo(amountMinor));
        });
    }
}
