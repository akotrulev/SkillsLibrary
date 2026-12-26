using Microsoft.Extensions.Options;

namespace Samples.UnitTesting;

public sealed class DiscountPolicy(IOptions<PricingOptions> options)
{
    public int Cap(int requestedPercent) => Math.Min(requestedPercent, options.Value.MaxDiscountPercent);
}
