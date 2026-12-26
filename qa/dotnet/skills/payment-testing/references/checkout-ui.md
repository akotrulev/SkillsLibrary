# Checkout and 3DS2 in the browser (Playwright .NET 1.63 + NUnit)

Every sample derives from `Example.UiTests.Support.BaseTest`
(`qa/dotnet/skills/ui-test-author/playwright/assets/BaseTest.cs`); the Playwright pin is in that skill's
**Versions** table. `StripeSandbox` and `TestCards` are the ones from `stripe-api.md`, copied into the UI
project's `Support` folder.

## 1. Why frames, and which ones

Stripe renders the card fields inside its own iframe, and the 3DS2 test challenge inside a modal iframe that
holds a **second** iframe with the issuer's (here: Stripe's test) page. Playwright reaches both with
`FrameLocator` chains; no frame handle is ever stored, and every action auto-waits for the frame to attach.

The iframe selectors and the challenge's button names are **Stripe's markup, not a contract**. The values below
were observed with Stripe.js v3 and the Payment Element; before you pin them, open your checkout with
`playwright codegen`, take the challenge once, and copy what the inspector shows. They live in two control components (`StripePaymentElement`, `StripeChallenge`) so a
Stripe change is a one-file fix.

| Frame | Observed selector | Anchored on |
|---|---|---|
| Card fields | `iframe[title='Secure payment input frame']` inside `Checkout.PaymentElement` | the app's `data-testid` container |
| 3DS2 modal | `iframe[src*='three-ds-2-challenge']` | top-level page |
| Challenge page | `#challengeFrame` inside the modal | the modal frame |

If your recording shows a third level (some flows add an `acsFrame`), add one more `.FrameLocator(...)` in
`StripeChallenge` and nowhere else.

## 2. Control components and the page object

```csharp
using Microsoft.Playwright;

namespace Example.UiTests.Components.Controls;

public sealed class StripePaymentElement(ILocator root)
{
    private readonly IFrameLocator _cardFrame = root.FrameLocator("iframe[title='Secure payment input frame']");

    public async Task FillCardAsync(string cardNumber)
    {
        await _cardFrame.GetByRole(AriaRole.Textbox, new() { Name = "Card number" }).FillAsync(cardNumber);
        await _cardFrame.GetByRole(AriaRole.Textbox, new() { Name = "Expiration date" }).FillAsync("12 / 34");
        await _cardFrame.GetByRole(AriaRole.Textbox, new() { Name = "Security code" }).FillAsync("123");
    }
}
```

```csharp
using Example.UiTests.Components.Controls;
using Microsoft.Playwright;

namespace Example.UiTests.Pages;

public sealed class CheckoutPage(IPage page)
{
    private readonly StripePaymentElement _paymentElement = new(page.GetByTestId("Checkout.PaymentElement"));

    public StripeChallenge Challenge { get; } = new(page);

    public ILocator Confirmation => page.GetByTestId("Checkout.Confirmation");

    public ILocator PaymentError => page.GetByTestId("Checkout.PaymentError");

    public async Task OpenWithTwoMugsAsync() => await page.GotoAsync("/checkout?sku=MUG&qty=2");

    public async Task<string> OrderIdAsync() => await page.GetByTestId("Checkout.OrderId").InnerTextAsync();

    public async Task PayWithCardAsync(string cardNumber)
    {
        await _paymentElement.FillCardAsync(cardNumber);
        await page.GetByTestId("Checkout.Pay").ClickAsync();
    }
}

public sealed class StripeChallenge(IPage page)
{
    private readonly IFrameLocator _challenge = page
        .FrameLocator("iframe[src*='three-ds-2-challenge']")
        .FrameLocator("#challengeFrame");

    public async Task CompleteAsync() => await _challenge.GetByRole(AriaRole.Button, new() { Name = "Complete" }).ClickAsync();

    public async Task FailAsync() => await _challenge.GetByRole(AriaRole.Button, new() { Name = "Fail" }).ClickAsync();
}
```

```csharp
public static class TestCardNumbers
{
    public const string Visa = "4242424242424242";
    public const string GenericDecline = "4000000000000002";
    public const string InsufficientFunds = "4000000000009995";
    public const string AuthenticationAlways = "4000002760003184";
}
```

The UI types card numbers (`stripe-api.md` §2); the API suite never uses them. Country and postal-code fields appear in the Payment
Element for some locales: fill them in `StripePaymentElement.FillCardAsync` when your recording shows them.

## 3. The PaymentIntent behind the page

The client derives from the UI suite's `BaseApiClient` (`ui-test-author/playwright/assets/BaseApiClient.cs`), which checks the status
and deserializes strictly.

```csharp
using Microsoft.Playwright;

namespace Example.UiTests.Clients;

public sealed record CheckoutOrder(string Id, string Status, string PaymentIntentId);

public sealed class CheckoutClient(IAPIRequestContext request) : BaseApiClient(request)
{
    public Task<CheckoutOrder> GetOrderAsync(string orderId) => ReadAsync<CheckoutOrder>($"/api/checkout/orders/{orderId}");
}
```

`Page.APIRequest` shares the context's base URL and cookies, so it reads the order as the signed-in shopper.

## 4. Tests

```csharp
using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using NUnit.Framework;
using Stripe;

namespace Example.UiTests.Tests;

[AllureFeature("Checkout")]
public class CardCheckoutTests : BaseTest
{
    private CheckoutPage _checkoutPage = null!;
    private CheckoutClient _checkoutClient = null!;
    private StripeSandbox _stripe = null!;
    private CheckoutOrder _order = null!;

    [SetUp]
    public async Task OpenCheckoutWithTwoMugs()
    {
        _stripe = StripeSandbox.FromEnvironment();
        _checkoutClient = new CheckoutClient(Page.APIRequest);
        _checkoutPage = new CheckoutPage(Page);
        await _checkoutPage.OpenWithTwoMugsAsync();
        _order = await _checkoutClient.GetOrderAsync(await _checkoutPage.OrderIdAsync());
        _stripe.Track(_order.PaymentIntentId);
    }

    [TearDown]
    public Task ReleaseSandboxObjects() => _stripe.CleanUpAsync();

    [Test]
    [Category("critical")]
    public async Task Should_CaptureThePayment_When_TheShopperPassesTheChallenge()
    {
        await _checkoutPage.PayWithCardAsync(TestCardNumbers.AuthenticationAlways);

        await _checkoutPage.Challenge.CompleteAsync();

        await Expect(_checkoutPage.Confirmation, "order confirmation").ToBeVisibleAsync();
        PaymentIntent intent = await _stripe.PaymentIntentAsync(_order.PaymentIntentId);
        Assert.That(intent.Status, Is.EqualTo("succeeded"), "PaymentIntent status");
    }

    [Test]
    [Category("critical")]
    public async Task Should_LeaveTheOrderUnpaid_When_TheShopperFailsTheChallenge()
    {
        await _checkoutPage.PayWithCardAsync(TestCardNumbers.AuthenticationAlways);

        await _checkoutPage.Challenge.FailAsync();

        await Expect(_checkoutPage.PaymentError, "payment error").ToHaveTextAsync("Your bank did not confirm the payment. Try another card.");
        CheckoutOrder unpaidOrder = await _checkoutClient.GetOrderAsync(_order.Id);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(_order.PaymentIntentId);
        Assert.Multiple(() =>
        {
            Assert.That(unpaidOrder.Status, Is.EqualTo("AwaitingPayment"), "order status");
            Assert.That(intent.Status, Is.EqualTo("requires_payment_method"), "PaymentIntent status");
            Assert.That(intent.LastPaymentError.Code, Is.EqualTo("payment_intent_authentication_failure"), "error at Stripe");
        });
    }

    [TestCase(TestCardNumbers.GenericDecline, "generic_decline")]
    [TestCase(TestCardNumbers.InsufficientFunds, "insufficient_funds")]
    [Category("critical")]
    public async Task Should_LeaveTheOrderUnpaid_When_TheCardIsDeclined(string cardNumber, string expectedDeclineCode)
    {
        await _checkoutPage.PayWithCardAsync(cardNumber);

        await Expect(_checkoutPage.PaymentError, "payment error").ToBeVisibleAsync();
        CheckoutOrder unpaidOrder = await _checkoutClient.GetOrderAsync(_order.Id);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(_order.PaymentIntentId);
        Assert.Multiple(() =>
        {
            Assert.That(unpaidOrder.Status, Is.EqualTo("AwaitingPayment"), "order status");
            Assert.That(intent.LastPaymentError.DeclineCode, Is.EqualTo(expectedDeclineCode), "decline code at Stripe");
        });
    }
}
```

- The sample SUT creates the PaymentIntent when the checkout page opens and shows the order id; read the id from
  wherever your page exposes it (a `data-testid`, or the `payment_intent` query parameter Stripe appends to the
  `return_url` after a redirect).
- `Expect(...)` is the wait: it retries until the confirmation or error renders. Never wait on the modal closing
  with a delay.
- The error text asserted is the app's own, from its copy deck. Do not assert Stripe's wording.

## Anti-patterns

- `Page.Frames[2]` or a stored `IFrame` — indexes shift when Stripe adds a frame; chain `FrameLocator` instead.
- Locating the card field by a CSS class from Stripe's bundle — use the role and accessible name.
- `Task.Delay` "for the 3DS modal" — the click on the challenge button already waits for it.
- Treating the confirmation banner as proof of payment — retrieve the PaymentIntent.
- Typing a `pm_card_*` token into the card field — the UI takes card numbers; tokens are for API calls.
