using CsCheck;
using Samples.UnitTesting;

namespace Samples.Tests.UnitTesting;

public sealed class BasketProperties
{
    private static readonly Gen<string> Sku = Gen.String[Gen.Char.AlphaNumeric, 3, 8];

    [Test]
    public void Should_ReachTheSameBasket_When_ItemsAreAddedInEitherOrder()
    {
        Gen.Const(() => new Basket())
            .SampleMetamorphic(
                Gen.Select(Sku, Sku).Metamorphic<Basket>(
                    (basket, skus) => { basket.Add(skus.Item1); basket.Add(skus.Item2); },
                    (basket, skus) => { basket.Add(skus.Item2); basket.Add(skus.Item1); }),
                equal: (left, right) => left.Quantities.SequenceEqual(right.Quantities));
    }
}
