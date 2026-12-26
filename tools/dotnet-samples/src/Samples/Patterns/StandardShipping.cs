namespace Samples.Patterns;

public sealed class StandardShipping : IShippingStrategy
{
    public ShippingMethod Method => ShippingMethod.Standard;

    public long FeeMinor(Parcel parcel) => 499;
}
