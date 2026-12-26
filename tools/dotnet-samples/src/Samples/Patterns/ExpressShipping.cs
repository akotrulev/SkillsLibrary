namespace Samples.Patterns;

public sealed class ExpressShipping : IShippingStrategy
{
    public ShippingMethod Method => ShippingMethod.Express;

    public long FeeMinor(Parcel parcel) => parcel.WeightGrams <= 2_000 ? 999 : 1_999;
}
