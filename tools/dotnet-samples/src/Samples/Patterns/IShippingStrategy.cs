namespace Samples.Patterns;

public interface IShippingStrategy
{
    ShippingMethod Method { get; }

    long FeeMinor(Parcel parcel);
}
