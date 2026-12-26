# Seam examples — time and config

Time: the clock starts at a fixed instant and the test advances it past the boundary.

```csharp
[Test]
public async Task Should_RefuseTheRefund_When_TheWindowHasClosed()
{
    var clock = new FakeTimeProvider(PaidAt);
    var handler = new RefundPaymentHandler(Substitute.For<IPaymentGateway>(), clock);
    clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromTicks(1));

    var result = await handler.HandleAsync(Command, CancellationToken.None);

    Assert.That(result, Is.EqualTo(RefundResult.WindowClosed));
}
```

Config: the options object is built in the test; no configuration file is read.

```csharp
var options = Options.Create(new PricingOptions { MaxDiscountPercent = 20 });
var policy = new DiscountPolicy(options);

Assert.That(policy.Cap(requested), Is.EqualTo(expected));
```
