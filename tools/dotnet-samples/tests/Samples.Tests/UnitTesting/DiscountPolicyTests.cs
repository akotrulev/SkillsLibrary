using Microsoft.Extensions.Options;
using Samples.UnitTesting;

namespace Samples.Tests.UnitTesting;

public sealed class DiscountPolicyTests
{
    [TestCase(20, 20)]
    [TestCase(21, 20)]
    public void Should_CapTheDiscount_When_ItPassesTheMaximum(int requested, int expected)
    {
        var options = Options.Create(new PricingOptions { MaxDiscountPercent = 20 });
        var policy = new DiscountPolicy(options);

        Assert.That(policy.Cap(requested), Is.EqualTo(expected));
    }
}
