# Checkout and 3DS2 in the browser (Playwright Java 1.63 + TestNG)

Every sample extends `com.example.uitests.support.BaseTest`
(`qa/java/skills/ui-test-author/playwright/assets/BaseTest.java`), which sets `data-testid` as the test-id
attribute; the Playwright pin is in that skill's **Versions** table. `StripeSandbox` is the one from
`stripe-api.md`, copied into the UI module's `support` package with `com.stripe:stripe-java` added to its
`testImplementation`.

## 1. Why frames, and which ones

Stripe renders the card fields inside its own iframe, and the 3DS2 test challenge inside a modal iframe that
holds a **second** iframe with the issuer's (here: Stripe's test) page. Playwright reaches both with
`frameLocator` chains; no `Frame` handle is ever stored, and every action auto-waits for the frame to attach.

The iframe selectors and the challenge's button names are **Stripe's markup, not a contract**. The values below
were observed with Stripe.js v3 and the Payment Element; before you pin them, open your checkout with
Playwright's `codegen` (the `com.microsoft.playwright.CLI` main class, run through the build), take the challenge once, and copy what the inspector shows. They live in one page object so a Stripe
change is a one-file fix.

| Frame | Observed selector | Anchored on |
|---|---|---|
| Card fields | `iframe[title='Secure payment input frame']` inside `Checkout.PaymentElement` | the app's `data-testid` container |
| 3DS2 modal | `iframe[src*='three-ds-2-challenge']` | top-level page |
| Challenge page | `#challengeFrame` inside the modal | the modal frame |

If your recording shows a third level (some flows add an `acsFrame`), add one more `.frameLocator(...)` in
`StripeChallenge` and nowhere else.

## 2. Page objects

```java
package com.example.uitests.pages;

import com.microsoft.playwright.FrameLocator;
import com.microsoft.playwright.Locator;
import com.microsoft.playwright.Page;
import com.microsoft.playwright.options.AriaRole;

public final class CheckoutPage {
    private final Page page;
    private final FrameLocator cardFrame;
    private final StripeChallenge challenge;

    public CheckoutPage(Page page) {
        this.page = page;
        this.cardFrame = page.getByTestId("Checkout.PaymentElement")
                .frameLocator("iframe[title='Secure payment input frame']");
        this.challenge = new StripeChallenge(page);
    }

    public void openWithTwoMugs() {
        page.navigate("/checkout?sku=MUG&qty=2");
    }

    public String orderId() {
        return page.getByTestId("Checkout.OrderId").innerText();
    }

    public void payWithCard(String cardNumber) {
        cardFrame.getByRole(AriaRole.TEXTBOX, new FrameLocator.GetByRoleOptions().setName("Card number")).fill(cardNumber);
        cardFrame.getByRole(AriaRole.TEXTBOX, new FrameLocator.GetByRoleOptions().setName("Expiration date")).fill("12 / 34");
        cardFrame.getByRole(AriaRole.TEXTBOX, new FrameLocator.GetByRoleOptions().setName("Security code")).fill("123");
        page.getByTestId("Checkout.Pay").click();
    }

    public StripeChallenge challenge() {
        return challenge;
    }

    public Locator confirmation() {
        return page.getByTestId("Checkout.Confirmation");
    }

    public Locator paymentError() {
        return page.getByTestId("Checkout.PaymentError");
    }
}
```

```java
package com.example.uitests.pages;

import com.microsoft.playwright.FrameLocator;
import com.microsoft.playwright.Page;
import com.microsoft.playwright.options.AriaRole;

public final class StripeChallenge {
    private final FrameLocator challenge;

    public StripeChallenge(Page page) {
        this.challenge = page.frameLocator("iframe[src*='three-ds-2-challenge']").frameLocator("#challengeFrame");
    }

    public void complete() {
        challenge.getByRole(AriaRole.BUTTON, new FrameLocator.GetByRoleOptions().setName("Complete")).click();
    }

    public void fail() {
        challenge.getByRole(AriaRole.BUTTON, new FrameLocator.GetByRoleOptions().setName("Fail")).click();
    }
}
```

```java
package com.example.uitests.support;

public final class TestCardNumbers {
    public static final String VISA = "4242424242424242";
    public static final String GENERIC_DECLINE = "4000000000000002";
    public static final String INSUFFICIENT_FUNDS = "4000000000009995";
    public static final String AUTHENTICATION_ALWAYS = "4000002760003184";

    private TestCardNumbers() {
    }
}
```

The UI types card numbers (`stripe-api.md` §2); the API suite never uses them. Country and postal-code fields
appear in the Payment Element for some locales: fill them in `payWithCard` when your recording shows them.

## 3. The PaymentIntent behind the page

The client derives from the UI suite's `BaseApiClient` (`ui-test-author/playwright/assets/BaseApiClient.java`), which checks the status
and deserializes strictly. `CheckoutOrder` is `record CheckoutOrder(String id, String status, String paymentIntentId)`.

```java
package com.example.uitests.clients;

import com.microsoft.playwright.APIRequestContext;

public final class CheckoutClient extends BaseApiClient {
    public CheckoutClient(APIRequestContext request) {
        super(request);
    }

    public CheckoutOrder getOrder(String orderId) {
        return read("/api/checkout/orders/" + orderId, CheckoutOrder.class);
    }
}
```

`page.request()` shares the context's base URL and cookies, so it reads the order as the signed-in shopper.

## 4. Tests

```java
package com.example.uitests.tests;

import com.example.uitests.clients.CheckoutClient;
import com.example.uitests.clients.CheckoutOrder;
import com.example.uitests.pages.CheckoutPage;
import com.example.uitests.support.BaseTest;
import com.example.uitests.support.StripeSandbox;
import com.example.uitests.support.TestCardNumbers;
import com.stripe.exception.StripeException;
import com.stripe.model.PaymentIntent;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

@Feature("Checkout")
public class CardCheckoutTest extends BaseTest {
    private CheckoutPage checkoutPage;
    private CheckoutClient checkoutClient;
    private StripeSandbox stripe;
    private CheckoutOrder order;

    @BeforeMethod(alwaysRun = true)
    public void openCheckoutWithTwoMugs() {
        stripe = StripeSandbox.fromEnvironment();
        checkoutClient = new CheckoutClient(page.request());
        checkoutPage = new CheckoutPage(page);
        checkoutPage.openWithTwoMugs();
        order = checkoutClient.getOrder(checkoutPage.orderId());
        stripe.track(order.paymentIntentId());
    }

    @AfterMethod(alwaysRun = true)
    public void releaseSandboxObjects() throws StripeException {
        stripe.cleanUp();
    }

    @Test(groups = {"checkout", "critical"})
    public void Should_CaptureThePayment_When_TheShopperPassesTheChallenge() throws StripeException {
        checkoutPage.payWithCard(TestCardNumbers.AUTHENTICATION_ALWAYS);

        checkoutPage.challenge().complete();

        assertThat(checkoutPage.confirmation()).isVisible();
        PaymentIntent intent = stripe.paymentIntent(order.paymentIntentId());
        Assert.assertEquals(intent.getStatus(), "succeeded", "PaymentIntent status");
    }

    @Test(groups = {"checkout", "critical"})
    public void Should_LeaveTheOrderUnpaid_When_TheShopperFailsTheChallenge() throws StripeException {
        checkoutPage.payWithCard(TestCardNumbers.AUTHENTICATION_ALWAYS);

        checkoutPage.challenge().fail();

        assertThat(checkoutPage.paymentError()).hasText("Your bank did not confirm the payment. Try another card.");
        CheckoutOrder unpaidOrder = checkoutClient.getOrder(order.id());
        PaymentIntent intent = stripe.paymentIntent(order.paymentIntentId());
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(unpaidOrder.status(), "AwaitingPayment", "order status");
        softly.assertEquals(intent.getStatus(), "requires_payment_method", "PaymentIntent status");
        softly.assertEquals(intent.getLastPaymentError().getCode(), "payment_intent_authentication_failure", "error at Stripe");
        softly.assertAll();
    }

    @DataProvider
    public Object[][] declinedCards() {
        return new Object[][] {
                {TestCardNumbers.GENERIC_DECLINE, "generic_decline"},
                {TestCardNumbers.INSUFFICIENT_FUNDS, "insufficient_funds"},
        };
    }

    @Test(dataProvider = "declinedCards", groups = {"checkout", "critical"})
    public void Should_LeaveTheOrderUnpaid_When_TheCardIsDeclined(String cardNumber, String expectedDeclineCode) throws StripeException {
        checkoutPage.payWithCard(cardNumber);

        assertThat(checkoutPage.paymentError()).isVisible();
        CheckoutOrder unpaidOrder = checkoutClient.getOrder(order.id());
        PaymentIntent intent = stripe.paymentIntent(order.paymentIntentId());
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(unpaidOrder.status(), "AwaitingPayment", "order status");
        softly.assertEquals(intent.getLastPaymentError().getDeclineCode(), expectedDeclineCode, "decline code at Stripe");
        softly.assertAll();
    }
}
```

- `BaseTest`'s `@AfterMethod` closes the context; TestNG runs the subclass's `@AfterMethod` first, so cleanup
  still has the sandbox client it needs (it does not need the page).
- The sample SUT creates the PaymentIntent when the checkout page opens and shows the order id; read the id from
  wherever your page exposes it (a `data-testid`, or the `payment_intent` query parameter Stripe appends to the
  `return_url` after a redirect).
- `assertThat(locator)` is the wait: it retries until the confirmation or error renders. Never wait on the modal
  closing with a sleep.
- The error text asserted is the app's own, from its copy deck. Do not assert Stripe's wording.

## Anti-patterns

- `page.frames().get(2)` or a stored `Frame` — indexes shift when Stripe adds a frame; chain `frameLocator`.
- Locating the card field by a CSS class from Stripe's bundle — use the role and accessible name.
- `Thread.sleep` "for the 3DS modal" — the click on the challenge button already waits for it.
- Treating the confirmation banner as proof of payment — retrieve the PaymentIntent.
- Typing a `pm_card_*` token into the card field — the UI takes card numbers; tokens are for API calls.
