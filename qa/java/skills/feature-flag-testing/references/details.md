# Deep-dive details — `qa-java:feature-flag-testing`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Path A — OpenFeature `InMemoryProvider` (the vendor-neutral spine, idea #1)

The provider is the seam. Production code asks an OpenFeature `Client` for flag values; the test swaps in an
`InMemoryProvider` holding exactly the flags the scenario pins. `OpenFeatureAPI` is a global singleton, so **every
fixture binds its provider to a domain of its own**: tests that pin the same flag to different states can then run in
parallel. `setProviderAndWait` returns once the provider is ready, so the first evaluation never races it. In Java the
context evaluator returns the variant's **value**, not its key (the .NET one returns the key).

```java
package support.flags;

import dev.openfeature.sdk.Client;
import dev.openfeature.sdk.OpenFeatureAPI;
import dev.openfeature.sdk.providers.memory.ContextEvaluator;
import dev.openfeature.sdk.providers.memory.Flag;
import dev.openfeature.sdk.providers.memory.InMemoryProvider;

import java.util.HashMap;
import java.util.Map;
import java.util.UUID;

public final class FlagFixture {
    private final String domain = "test-" + UUID.randomUUID();
    private final Map<String, Flag<?>> flags = new HashMap<>();

    public FlagFixture withBooleanFlag(String key, boolean enabled) {
        return withVariant(key, Map.of("on", true, "off", false), enabled ? "on" : "off");
    }

    public <T> FlagFixture withVariant(String key, Map<String, T> variants, String selected) {
        Flag.FlagBuilder<T> flag = Flag.builder();
        variants.forEach(flag::variant);
        flags.put(key, flag.defaultVariant(selected).build());
        return this;
    }

    public <T> FlagFixture withRule(String key, Map<String, T> variants, String defaultVariant, ContextEvaluator<T> valueForContext) {
        Flag.FlagBuilder<T> flag = Flag.builder();
        variants.forEach(flag::variant);
        flags.put(key, flag.defaultVariant(defaultVariant).contextEvaluator(valueForContext).build());
        return this;
    }

    public Client client() {
        OpenFeatureAPI api = OpenFeatureAPI.getInstance();
        api.setProviderAndWait(domain, new InMemoryProvider(flags));
        return api.getClient(domain);
    }
}
```

### Both sides of the branch — the on/off matrix (idea #2)

One parameterized test per flag-touching behavior; one row per flag state. The rows pin the flag; the assertion
verifies **each branch's own contract** — the off-row asserts the *legacy* behavior, not merely "no error". The code
under test takes the client in its constructor.

```java
package flags;

import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;
import support.flags.FlagFixture;

@Feature("Checkout")
public class CheckoutFlagTest {

    @DataProvider
    public Object[][] flagStates() {
        return new Object[][] {
            {true, "express-checkout"},
            {false, "classic-checkout"},
        };
    }

    @Test(dataProvider = "flagStates", groups = {"checkout", "critical"})
    public void Should_UseTheContractedFlow_When_TheFlagIsInEachState(boolean enabled, String expectedFlow) {
        CheckoutService checkoutService = new CheckoutService(new FlagFixture().withBooleanFlag("new-checkout", enabled).client());

        Checkout checkout = checkoutService.start("sku-1", Customers.FREE);

        Assert.assertEquals(checkout.flow(), expectedFlow, "flow with new-checkout=" + enabled);
    }
}
```

> The off-row is **not** a formality: it is the only coverage of the path every un-migrated user is on, and the
> only proof a rollback is safe. A multivariate flag gets one row per variation — exhaustively (`control` /
> `treatment-a` / `treatment-b`), via the same `@DataProvider` mechanics as `qa-java:data-driven-testing`.

### Targeting via the evaluation context (idea #3)

The fixture holds the rule, a copy of the one in the flag service. What the test proves is the application's half: it
must put the attribute the rule reads (`tier`) into the `EvaluationContext`. So the test calls the application as a
customer of each kind and never evaluates the flag itself. Three rows: matching, non-matching, and **the
fallthrough/default** (the case targeting bugs hide in).

```java
@DataProvider
public Object[][] customersByTier() {
    return new Object[][] {
        {Customers.BETA, "express-checkout"},
        {Customers.FREE, "classic-checkout"},
        {Customers.WITHOUT_TIER, "classic-checkout"},
    };
}

@Test(dataProvider = "customersByTier", groups = {"checkout", "critical"})
public void Should_OfferTheNewCheckout_When_TheCustomerIsInTheBeta(Customer customer, String expectedFlow) {
    Client flags = new FlagFixture()
        .withRule("new-checkout", Map.of("on", true, "off", false), "off", CheckoutFlagTest::betaTierOnly)
        .client();
    CheckoutService checkoutService = new CheckoutService(flags);

    Checkout checkout = checkoutService.start("sku-1", customer);

    Assert.assertEquals(checkout.flow(), expectedFlow, "flow for " + customer);
}

private static boolean betaTierOnly(Flag<?> flag, EvaluationContext context) {
    Value tier = context.getValue("tier");
    return tier != null && "beta".equals(tier.asString());
}
```

## Path B — LaunchDarkly `TestData` (the named real-provider path)

`TestData.dataSource()` replaces LaunchDarkly's streaming connection with a programmable in-process source — the
**real LD evaluation engine** runs your targeting rules against it. `Components.noEvents()` keeps analytics inside the
test run, and the SDK key is a placeholder, never the production key.

```java
package support.flags;

import com.launchdarkly.sdk.server.Components;
import com.launchdarkly.sdk.server.LDClient;
import com.launchdarkly.sdk.server.LDConfig;
import com.launchdarkly.sdk.server.integrations.TestData;

import java.io.IOException;

public final class LaunchDarklyFixture {
    private static final String PLACEHOLDER_KEY = "test-sdk-key-not-real";

    private final TestData data = TestData.dataSource();
    private final LDConfig config = new LDConfig.Builder()
            .dataSource(data)
            .events(Components.noEvents())
            .build();
    private final LDClient client = new LDClient(PLACEHOLDER_KEY, config);

    public TestData data() {
        return data;
    }

    public LDClient client() {
        return client;
    }

    public void close() throws IOException {
        client.close();
    }
}
```

### Targeting with the real rule engine — `ifMatch` / `variationForKey` / fallthrough

One flag, three ways to reach it: a customer named by key, a rule on an attribute, and the explicit fallthrough for
everyone else. A fresh fixture per test keeps one test's rules out of the next.

```java
package flags;

import com.launchdarkly.sdk.ContextKind;
import com.launchdarkly.sdk.LDValue;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;
import support.flags.LaunchDarklyFixture;

import java.io.IOException;

@Feature("Checkout")
public class BetaTargetingTest {
    private LaunchDarklyFixture launchDarkly;

    @BeforeMethod(alwaysRun = true)
    public void startWithFreshFlags() {
        launchDarkly = new LaunchDarklyFixture();
    }

    @AfterMethod(alwaysRun = true)
    public void closeClient() throws IOException {
        launchDarkly.close();
    }

    @DataProvider
    public Object[][] customers() {
        return new Object[][] {
            {"qa-canary", "free", "express-checkout"},
            {"user-7", "beta", "express-checkout"},
            {"user-9", "free", "classic-checkout"},
        };
    }

    @Test(dataProvider = "customers", groups = {"checkout", "critical"})
    public void Should_OfferTheNewCheckout_When_TheCustomerIsTargeted(String customerId, String tier, String expectedFlow) {
        launchDarkly.data().update(launchDarkly.data().flag("new-checkout")
                .booleanFlag()
                .variationForKey(ContextKind.DEFAULT, "qa-canary", true)
                .ifMatch("tier", LDValue.of("beta")).thenReturn(true)
                .fallthroughVariation(false));
        CheckoutService checkoutService = new CheckoutService(launchDarkly.client());

        Checkout checkout = checkoutService.start("sku-1", new Customer(customerId, tier));

        Assert.assertEquals(checkout.flow(), expectedFlow, "flow for " + customerId + ", tier " + tier);
    }
}
```

### The kill-switch lifecycle — flip mid-flight, assert graceful degradation (idea #4)

`td.update(...)` propagates to the live client **as if LaunchDarkly streamed the change** — so one test proves
the off-path engages *without a restart*. This is the flag analogue of `qa-java:failure-injection-testing`'s
inject → assert-degraded lifecycle (and the boundary: a *flag* flip is this skill; a *dependency fault*
is chaos). The page is read once with the feature on: without that, a page that never shows recommendations passes.

```java
@Test(groups = {"catalogue", "critical"})
public void Should_ShowTheFallback_When_TheKillSwitchIsFlipped() {
    launchDarkly.data().update(launchDarkly.data().flag("recommendations-enabled").booleanFlag().variationForAll(true));
    ProductPageService productPages = new ProductPageService(launchDarkly.client());
    ProductPage before = productPages.render("sku-1");
    Assert.assertFalse(before.recommendedSkus().isEmpty(), "no recommendations before the flip");

    launchDarkly.data().update(launchDarkly.data().flag("recommendations-enabled").booleanFlag().variationForAll(false));

    ProductPage after = productPages.render("sku-1");
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(after.recommendedSkus(), List.of(), "recommendations after the flip: " + after);
    softly.assertEquals(after.notice(), "Recommendations are temporarily unavailable", "notice after the flip");
    softly.assertAll();
}
```

### Bridging both — prod code on OpenFeature, `TestData` behind the LD provider

When production talks OpenFeature but the org runs LaunchDarkly, compose the two: the LD OpenFeature provider is built from the
same `TestData`-backed `LDConfig` (it makes its own client), and the code under test sees pure OpenFeature. This is a method of
`LaunchDarklyFixture`:

```java
public Client openFeatureClient() {
    String domain = "test-" + UUID.randomUUID();
    OpenFeatureAPI api = OpenFeatureAPI.getInstance();
    api.setProviderAndWait(domain, new Provider(PLACEHOLDER_KEY, config));
    return api.getClient(domain);
}
```

`Provider` is `com.launchdarkly.openfeature.serverprovider.Provider`.
