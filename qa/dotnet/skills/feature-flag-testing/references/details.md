# Deep-dive details — `qa-dotnet:feature-flag-testing`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Path A — OpenFeature `InMemoryProvider` (the vendor-neutral spine, idea #1)

The provider is the seam. Production code asks an OpenFeature `IFeatureClient` for flag values; the test swaps in
an `InMemoryProvider` holding exactly the flags the scenario pins. `Api.Instance` is a global singleton, so **every
fixture binds its provider to a domain of its own**: tests that pin the same flag to different states can then run in
parallel. `SetProviderAsync` returns once the provider is ready, so the first evaluation never races it. In .NET the
`Flag<T>` context evaluator returns the **variant key** for a given context, not the value.

```csharp
using OpenFeature;
using OpenFeature.Model;
using OpenFeature.Providers.Memory;

namespace Tests.Support.Flags;

public sealed class FlagFixture
{
    private readonly string _domain = $"test-{Guid.NewGuid()}";
    private readonly Dictionary<string, Flag> _flags = [];

    public FlagFixture WithBooleanFlag(string key, bool enabled) =>
        WithVariant(key, new Dictionary<string, bool> { ["on"] = true, ["off"] = false }, enabled ? "on" : "off");

    public FlagFixture WithVariant<T>(string key, Dictionary<string, T> variants, string selected)
    {
        _flags[key] = new Flag<T>(variants, selected);
        return this;
    }

    public FlagFixture WithRule<T>(
        string key,
        Dictionary<string, T> variants,
        string defaultVariant,
        Func<EvaluationContext, string> variantForContext)
    {
        _flags[key] = new Flag<T>(variants, defaultVariant, variantForContext);
        return this;
    }

    public async Task<IFeatureClient> ClientAsync()
    {
        await Api.Instance.SetProviderAsync(_domain, new InMemoryProvider(_flags));
        return Api.Instance.GetClient(_domain);
    }
}
```

### Both sides of the branch — the on/off matrix (idea #2)

One parameterized test per flag-touching behavior; one row per flag state. The rows pin the flag; the assertion
verifies **each branch's own contract** — the off-row asserts the *legacy* behavior, not merely "no error". The code
under test takes the client in its constructor.

```csharp
using NUnit.Framework;
using OpenFeature;
using Tests.Support.Flags;

namespace Tests.Flags;

[TestFixture]
public sealed class CheckoutFlagTests
{
    [TestCase(true, "express-checkout")]
    [TestCase(false, "classic-checkout")]
    public async Task Should_UseTheContractedFlow_When_TheFlagIsInEachState(bool enabled, string expectedFlow)
    {
        IFeatureClient flags = await new FlagFixture().WithBooleanFlag("new-checkout", enabled).ClientAsync();
        CheckoutService checkoutService = new(flags);

        Checkout checkout = await checkoutService.StartAsync("sku-1", Customers.Free);

        Assert.That(checkout.Flow, Is.EqualTo(expectedFlow), $"flow with new-checkout={enabled}");
    }
}
```

> The off-row is **not** a formality: it is the only coverage of the path every un-migrated user is on, and the
> only proof a rollback is safe. A multivariate flag gets one row per variation — exhaustively (`control` /
> `treatment-a` / `treatment-b`), via the same `[TestCase]`/`[TestCaseSource]` mechanics as
> `qa-dotnet:data-driven-testing`.

### Targeting via the evaluation context (idea #3)

The fixture holds the rule, a copy of the one in the flag service. What the test proves is the application's half: it
must put the attribute the rule reads (`tier`) into the `EvaluationContext`. So the test calls the application as a
customer of each kind and never evaluates the flag itself. Three rows: matching, non-matching, and **the
fallthrough/default** (the case targeting bugs hide in).

```csharp
private static readonly Dictionary<string, bool> OnOff = new() { ["on"] = true, ["off"] = false };

private static IEnumerable<TestCaseData> CustomersByTier() =>
[
    new TestCaseData(Customers.Beta, "express-checkout").SetArgDisplayNames("beta tier"),
    new TestCaseData(Customers.Free, "classic-checkout").SetArgDisplayNames("free tier"),
    new TestCaseData(Customers.WithoutTier, "classic-checkout").SetArgDisplayNames("no tier"),
];

[TestCaseSource(nameof(CustomersByTier))]
public async Task Should_OfferTheNewCheckout_When_TheCustomerIsInTheBeta(Customer customer, string expectedFlow)
{
    IFeatureClient flags = await new FlagFixture()
        .WithRule("new-checkout", OnOff, defaultVariant: "off", BetaTierOnly)
        .ClientAsync();
    CheckoutService checkoutService = new(flags);

    Checkout checkout = await checkoutService.StartAsync("sku-1", customer);

    Assert.That(checkout.Flow, Is.EqualTo(expectedFlow), $"flow for customer {customer.Id}");
}

private static string BetaTierOnly(EvaluationContext context) =>
    context.TryGetValue("tier", out Value? tier) && tier?.AsString == "beta" ? "on" : "off";
```

## Path B — LaunchDarkly `TestData` (the named real-provider path)

`TestData.DataSource()` replaces LaunchDarkly's streaming connection with a programmable in-process source — the
**real LD evaluation engine** runs your targeting rules against it. `Components.NoEvents` keeps analytics inside the
test run, and the SDK key is a placeholder, never the production key.

```csharp
using LaunchDarkly.Sdk.Server;
using LaunchDarkly.Sdk.Server.Integrations;

namespace Tests.Support.Flags;

public sealed class LaunchDarklyFixture : IDisposable
{
    private readonly Configuration _config;

    public LaunchDarklyFixture()
    {
        _config = Configuration.Builder("test-sdk-key-not-real")
            .DataSource(Data)
            .Events(Components.NoEvents)
            .Build();
        Client = new LdClient(_config);
    }

    public TestData Data { get; } = TestData.DataSource();

    public LdClient Client { get; }

    public void Dispose() => Client.Dispose();
}
```

### Targeting with the real rule engine — `IfMatch` / `VariationForKey` / fallthrough

One flag, three ways to reach it: a customer named by key, a rule on an attribute, and the explicit fallthrough for
everyone else. A fresh fixture per test keeps one test's rules out of the next.

```csharp
using LaunchDarkly.Sdk;
using NUnit.Framework;
using Tests.Support.Flags;

namespace Tests.Flags;

[TestFixture]
public sealed class BetaTargetingTests
{
    private LaunchDarklyFixture _launchDarkly = null!;

    [SetUp]
    public void StartWithFreshFlags() => _launchDarkly = new LaunchDarklyFixture();

    [TearDown]
    public void CloseClient() => _launchDarkly.Dispose();

    [TestCase("qa-canary", "free", "express-checkout")]
    [TestCase("user-7", "beta", "express-checkout")]
    [TestCase("user-9", "free", "classic-checkout")]
    public async Task Should_OfferTheNewCheckout_When_TheCustomerIsTargeted(string customerId, string tier, string expectedFlow)
    {
        _launchDarkly.Data.Update(_launchDarkly.Data.Flag("new-checkout")
            .BooleanFlag()
            .VariationForKey(ContextKind.Default, "qa-canary", true)
            .IfMatch("tier", LdValue.Of("beta")).ThenReturn(true)
            .FallthroughVariation(false));
        CheckoutService checkoutService = new(_launchDarkly.Client);

        Checkout checkout = await checkoutService.StartAsync("sku-1", new Customer(customerId, tier));

        Assert.That(checkout.Flow, Is.EqualTo(expectedFlow), $"flow for {customerId}, tier {tier}");
    }
}
```

### The kill-switch lifecycle — flip mid-flight, assert graceful degradation (idea #4)

`td.Update(...)` propagates to the live client **as if LaunchDarkly streamed the change** — so one test proves
the off-path engages *without a restart*. This is the flag analogue of `qa-dotnet:failure-injection-testing`'s
inject → assert-degraded lifecycle (and the boundary: a *flag* flip is this skill; a *dependency fault* is chaos).
The page is read once with the feature on: without that, a page that never shows recommendations passes.

```csharp
[Test]
public async Task Should_ShowTheFallback_When_TheKillSwitchIsFlipped()
{
    _launchDarkly.Data.Update(_launchDarkly.Data.Flag("recommendations-enabled").BooleanFlag().VariationForAll(true));
    ProductPageService productPages = new(_launchDarkly.Client);
    ProductPage before = await productPages.RenderAsync("sku-1");
    Assert.That(before.RecommendedSkus, Is.Not.Empty, "recommendations before the flip");

    _launchDarkly.Data.Update(_launchDarkly.Data.Flag("recommendations-enabled").BooleanFlag().VariationForAll(false));

    ProductPage after = await productPages.RenderAsync("sku-1");
    Assert.Multiple(() =>
    {
        Assert.That(after.RecommendedSkus, Is.Empty, "recommendations after the flip");
        Assert.That(after.Notice, Is.EqualTo("Recommendations are temporarily unavailable"), "notice after the flip");
    });
}
```

### Bridging both — prod code on OpenFeature, `TestData` behind the LD provider

When production talks OpenFeature but the org runs LaunchDarkly, compose the two: the LD
OpenFeature provider is built from the same `TestData`-backed `Configuration` (it makes its own client), and the code
under test sees pure OpenFeature. This is a method of `LaunchDarklyFixture`:

```csharp
public async Task<IFeatureClient> OpenFeatureClientAsync()
{
    string domain = $"test-{Guid.NewGuid()}";
    await Api.Instance.SetProviderAsync(domain, new Provider(_config));
    return Api.Instance.GetClient(domain);
}
```

`Provider` is `LaunchDarkly.OpenFeature.ServerProvider.Provider`.
