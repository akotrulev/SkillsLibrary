# Stripe sandbox at the API layer (TestNG + REST Assured + stripe-java)

**Contents:**

- Versions
- 1. The guard and the sandbox client
- 2. Test cards
- 3. The SUT contract used in the samples
- 4. Payment outcomes
- 5. Minor units, idempotency, refunds
- 6. Subscriptions with a test clock
- Anti-patterns

Test cards and tokens checked against [docs.stripe.com/testing](https://docs.stripe.com/testing) and test clocks
against [docs.stripe.com/billing/testing/test-clocks/api-advanced-usage](https://docs.stripe.com/billing/testing/test-clocks/api-advanced-usage)
on 2026-11-14. SDK surface checked in the `stripe-java` 34.1.0 source (`StripeClient.v1()`, `Webhook.Signature`).

## Versions

| Artifact | Version | Note |
|---|---|---|
| `com.stripe:stripe-java` | **34.1.0** | Each major pins one Stripe API version (`Stripe.API_VERSION`); match the SUT's major, never up-level it as a side effect |
| `io.rest-assured:rest-assured` | the project's | Clients come from `api-client-writer`; this skill adds no HTTP code of its own |
| `org.awaitility:awaitility` | 4.4.1 | The lane's bounded poll |
| Stripe CLI | 1.55.11 | `stripe listen` / `stripe trigger` — see `webhooks.md` |

```kotlin
testImplementation("com.stripe:stripe-java:34.1.0")
testImplementation("com.google.code.gson:gson:2.15.0")
testImplementation("org.awaitility:awaitility:4.4.1")
```

## 1. The guard and the sandbox client

`support/StripeSandbox.java`. The only place that holds the key, refuses a live one, reads provider state and owns
cleanup.

```java
package com.example.apitests.support;

import com.stripe.StripeClient;
import com.stripe.exception.StripeException;
import com.stripe.model.Customer;
import com.stripe.model.PaymentIntent;
import com.stripe.model.PaymentMethod;
import com.stripe.model.Refund;
import com.stripe.model.testhelpers.TestClock;
import com.stripe.param.CustomerCreateParams;
import com.stripe.param.CustomerUpdateParams;
import com.stripe.param.PaymentMethodAttachParams;
import com.stripe.param.RefundListParams;
import com.stripe.param.testhelpers.TestClockAdvanceParams;
import com.stripe.param.testhelpers.TestClockCreateParams;

import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;
import java.util.UUID;

import static org.awaitility.Awaitility.await;

public final class StripeSandbox {
    private static final List<String> TEST_MODE_PREFIXES = List.of("sk_test_", "rk_test_");
    private static final Set<String> CANCELLABLE =
            Set.of("requires_payment_method", "requires_confirmation", "requires_action", "requires_capture");

    private final StripeClient client;
    private final List<String> paymentIntentIds = new ArrayList<>();
    private final List<String> clockIds = new ArrayList<>();

    private StripeSandbox(StripeClient client) {
        this.client = client;
    }

    public static StripeSandbox fromEnvironment() {
        String key = System.getenv("STRIPE_SECRET_KEY");
        if (key == null || key.isBlank()) {
            throw new IllegalStateException("STRIPE_SECRET_KEY is not set");
        }
        if (TEST_MODE_PREFIXES.stream().noneMatch(key::startsWith)) {
            throw new IllegalStateException("Refusing to run payment tests: STRIPE_SECRET_KEY starts with '"
                    + key.substring(0, Math.min(8, key.length())) + "', not a test-mode prefix");
        }
        return new StripeSandbox(new StripeClient(key));
    }

    public void track(String paymentIntentId) {
        paymentIntentIds.add(paymentIntentId);
    }

    public PaymentIntent paymentIntent(String id) throws StripeException {
        PaymentIntent intent = client.v1().paymentIntents().retrieve(id);
        if (Boolean.TRUE.equals(intent.getLivemode())) {
            throw new IllegalStateException("PaymentIntent " + id + " is live-mode: the SUT is not on a sandbox key");
        }
        return intent;
    }

    public Refund onlyRefundOf(String paymentIntentId) throws StripeException {
        List<Refund> refunds = client.v1().refunds()
                .list(RefundListParams.builder().setPaymentIntent(paymentIntentId).build())
                .getData();
        if (refunds.size() != 1) {
            throw new AssertionError("PaymentIntent " + paymentIntentId + " has " + refunds.size() + " refunds, expected one");
        }
        return refunds.getFirst();
    }

    public TestClock startClock(Instant frozenTime, String name) throws StripeException {
        TestClock clock = client.v1().testHelpers().testClocks().create(TestClockCreateParams.builder()
                .setFrozenTime(frozenTime.getEpochSecond())
                .setName(name)
                .build());
        clockIds.add(clock.getId());
        return clock;
    }

    public Customer customerOnClock(String clockId, String paymentMethodToken) throws StripeException {
        Customer customer = client.v1().customers().create(CustomerCreateParams.builder()
                .setTestClock(clockId)
                .setEmail("qa." + UUID.randomUUID() + "@example.test")
                .build());
        PaymentMethod method = client.v1().paymentMethods().attach(paymentMethodToken,
                PaymentMethodAttachParams.builder().setCustomer(customer.getId()).build());
        return client.v1().customers().update(customer.getId(), CustomerUpdateParams.builder()
                .setInvoiceSettings(CustomerUpdateParams.InvoiceSettings.builder()
                        .setDefaultPaymentMethod(method.getId())
                        .build())
                .build());
    }

    public void advanceClock(String clockId, Instant frozenTime) throws StripeException {
        client.v1().testHelpers().testClocks().advance(clockId,
                TestClockAdvanceParams.builder().setFrozenTime(frozenTime.getEpochSecond()).build());
        TestClock settled = await("test clock " + clockId + " to stop advancing")
                .atMost(Duration.ofSeconds(90))
                .pollInterval(Duration.ofSeconds(1))
                .until(() -> client.v1().testHelpers().testClocks().retrieve(clockId),
                        clock -> !"advancing".equals(clock.getStatus()));
        if (!"ready".equals(settled.getStatus())) {
            throw new IllegalStateException("Test clock " + clockId + " ended in status " + settled.getStatus());
        }
    }

    public void cleanUp() throws StripeException {
        for (String id : paymentIntentIds) {
            PaymentIntent intent = client.v1().paymentIntents().retrieve(id);
            if (CANCELLABLE.contains(intent.getStatus())) {
                client.v1().paymentIntents().cancel(id);
            }
        }
        for (String clockId : clockIds) {
            client.v1().testHelpers().testClocks().delete(clockId);
        }
        paymentIntentIds.clear();
        clockIds.clear();
    }
}
```

- The guard covers the test's key. The SUT holds its own: a PaymentIntent the SUT created under another account or
  a live key cannot be read with the test key (`resource_missing`), and the `livemode` check catches the rest.
- `onlyRefundOf` throws unless there is exactly one refund, so a refund sent twice fails the test.
- Deleting a clock deletes its customers and cancels their subscriptions. Succeeded payments stay in the sandbox;
  tag what the SUT creates with an order id in `metadata` so a leftover can be traced.

## 2. Test cards

```java
package com.example.apitests.support;

public final class TestCards {
    public static final String VISA = "pm_card_visa";
    public static final String GENERIC_DECLINE = "pm_card_visa_chargeDeclined";
    public static final String INSUFFICIENT_FUNDS = "pm_card_visa_chargeDeclinedInsufficientFunds";
    public static final String LOST_CARD = "pm_card_visa_chargeDeclinedLostCard";
    public static final String EXPIRED_CARD = "pm_card_chargeDeclinedExpiredCard";
    public static final String INCORRECT_CVC = "pm_card_chargeDeclinedIncorrectCvc";
    public static final String AUTHENTICATION_ALWAYS = "pm_card_authenticationRequired";
    public static final String DISPUTE = "pm_card_createDispute";
    public static final String REFUND_FAILS = "pm_card_refundFail";

    private TestCards() {
    }
}
```

| Scenario | Number (UI only) | Token (API) | Outcome on the PaymentIntent |
|---|---|---|---|
| Success | `4242424242424242` | `pm_card_visa` | `succeeded` |
| Generic decline | `4000000000000002` | `pm_card_visa_chargeDeclined` | `card_declined` / `generic_decline` |
| Insufficient funds | `4000000000009995` | `pm_card_visa_chargeDeclinedInsufficientFunds` | `card_declined` / `insufficient_funds` |
| Lost card | `4000000000009987` | `pm_card_visa_chargeDeclinedLostCard` | `card_declined` / `lost_card` |
| Expired card | `4000000000000069` | `pm_card_chargeDeclinedExpiredCard` | code `expired_card`, no decline code |
| Incorrect CVC | `4000000000000127` | `pm_card_chargeDeclinedIncorrectCvc` | code `incorrect_cvc`, no decline code |
| 3DS always | `4000002760003184` | `pm_card_authenticationRequired` | `requires_action` until the challenge is answered |
| 3DS unless set up | `4000002500003155` | `pm_card_authenticationRequiredOnSetup` | `requires_action` on-session; off-session after setup succeeds |
| 3DS then declined | `4000008260003178` | `pm_card_authenticationRequiredChargeDeclinedInsufficientFunds` | challenge, then `insufficient_funds` |
| 3DS failed | `4000002760003184`, answer **Fail** | — | `requires_payment_method`, code `payment_intent_authentication_failure` |
| Dispute (fraudulent) | `4000000000000259` | `pm_card_createDispute` | `charge.dispute.created` after the charge |
| Refund fails later | `4000000000005126` | `pm_card_refundFail` | refund `succeeded`, then `failed` |
| Refund pending | `4000000000007726` | `pm_card_pendingRefund` | refund `pending`, then `succeeded` |

In the UI, any future expiry (`12/34`) and any three-digit CVC work. Expired and incorrect-CVC declines set
`code`, not `decline_code`: test them in their own data provider against `getLastPaymentError().getCode()`.

## 3. The SUT contract used in the samples

The samples assume these routes. Take yours from the contract.

| Route | `CheckoutClient` method | Answers |
|---|---|---|
| `POST /api/checkout/orders` | `createOrder` | `201` and the order |
| `GET /api/checkout/orders/{id}` | `getOrder` | `200` and the order |
| `POST /api/checkout/orders/{id}/payments`, header `Idempotency-Key` | `pay(orderId, paymentMethodId, idempotencyKey)` | `200` and the payment, or a `402` problem with `declineCode` and `paymentIntentId` |
| `POST /api/checkout/orders/{id}/refunds` | `refund` | `201` and the order |
| `GET /api/checkout/orders/{id}/shipments` | `getShipments` | `200` and the shipments |

`CheckoutClient` is written by `api-client-writer` on the suite's `BaseApiClient`: the overload without a status is raw,
the one with it is typed. `readPaymentProblem` is `readError` for the `402`'s own DTO.
`CheckoutOrders.twoMugsIn("EUR")` is an ObjectMother over a seeded catalog where a mug costs EUR 34.00 / JPY 500.

## 4. Payment outcomes

```java
package com.example.apitests.tests;

import com.example.apitests.clients.CheckoutClient;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.models.CheckoutOrderDto;
import com.example.apitests.models.PaymentDto;
import com.example.apitests.models.PaymentProblemDto;
import com.example.apitests.support.BaseApiTest;
import com.example.apitests.support.CheckoutOrders;
import com.example.apitests.support.StripeSandbox;
import com.example.apitests.support.TestCards;
import com.stripe.exception.StripeException;
import com.stripe.model.PaymentIntent;
import io.qameta.allure.Feature;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.util.UUID;

@Feature("Checkout")
public class PayOrderTest extends BaseApiTest {
    private CheckoutClient checkoutClient;
    private StripeSandbox stripe;
    private CheckoutOrderDto order;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        checkoutClient = new CheckoutClient(new TokenProvider().tokenFor(TokenProvider.ANA));
    }

    @BeforeMethod(alwaysRun = true)
    public void connectToSandboxAndOrderTwoMugs() {
        stripe = StripeSandbox.fromEnvironment();
        order = checkoutClient.createOrder(CheckoutOrders.twoMugsIn("EUR"), HttpStatus.SC_CREATED);
    }

    @AfterMethod(alwaysRun = true)
    public void releaseSandboxObjects() throws StripeException {
        stripe.cleanUp();
    }

    @Test(groups = {"checkout", "critical"})
    public void Should_MarkTheOrderPaid_When_TheCardSucceeds() throws StripeException {
        PaymentDto payment = checkoutClient.pay(order.id(), TestCards.VISA, UUID.randomUUID(), HttpStatus.SC_OK);
        stripe.track(payment.paymentIntentId());

        CheckoutOrderDto paidOrder = checkoutClient.getOrder(order.id(), HttpStatus.SC_OK);
        PaymentIntent intent = stripe.paymentIntent(payment.paymentIntentId());
        long charged = intent.getAmount();
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(paidOrder.status(), "Paid", "order status");
        softly.assertEquals(intent.getStatus(), "succeeded", "PaymentIntent status");
        softly.assertEquals(charged, 6800L, "amount charged, in cents");
        softly.assertAll();
    }

    @DataProvider
    public Object[][] declines() {
        return new Object[][] {
                {TestCards.GENERIC_DECLINE, "generic_decline"},
                {TestCards.INSUFFICIENT_FUNDS, "insufficient_funds"},
                {TestCards.LOST_CARD, "lost_card"},
        };
    }

    @Test(dataProvider = "declines", groups = {"checkout", "critical"})
    public void Should_LeaveTheOrderUnpaid_When_TheCardIsDeclined(String card, String expectedDeclineCode) throws StripeException {
        Response refusal = checkoutClient.pay(order.id(), card, UUID.randomUUID());

        PaymentProblemDto problem = checkoutClient.readPaymentProblem(refusal, HttpStatus.SC_PAYMENT_REQUIRED);
        stripe.track(problem.paymentIntentId());
        CheckoutOrderDto unpaidOrder = checkoutClient.getOrder(order.id(), HttpStatus.SC_OK);
        PaymentIntent intent = stripe.paymentIntent(problem.paymentIntentId());
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(problem.declineCode(), expectedDeclineCode, "decline code in the response");
        softly.assertEquals(unpaidOrder.status(), "PaymentFailed", "order status");
        softly.assertEquals(intent.getStatus(), "requires_payment_method", "PaymentIntent status");
        softly.assertEquals(intent.getLastPaymentError().getDeclineCode(), expectedDeclineCode, "decline code at Stripe");
        softly.assertAll();
    }

    @Test(groups = {"checkout", "critical"})
    public void Should_HoldTheOrder_When_TheCardRequiresAuthentication() throws StripeException {
        PaymentDto payment = checkoutClient.pay(order.id(), TestCards.AUTHENTICATION_ALWAYS, UUID.randomUUID(), HttpStatus.SC_OK);
        stripe.track(payment.paymentIntentId());

        CheckoutOrderDto heldOrder = checkoutClient.getOrder(order.id(), HttpStatus.SC_OK);
        PaymentIntent intent = stripe.paymentIntent(payment.paymentIntentId());
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(heldOrder.status(), "AwaitingAuthentication", "order status");
        softly.assertEquals(intent.getStatus(), "requires_action", "PaymentIntent status");
        softly.assertAll();
    }
}
```

Every payment sends an idempotency key of its own. The amount is the literal the catalog gives, not the order's own total: a
total computed wrong would match itself. `getAmount()` is a `Long`; TestNG has no `assertEquals(Long, long)`, so it is unboxed first. The 3DS test stops at `requires_action`: answering the challenge needs a
browser (`checkout-ui.md`), and teardown cancels the open intent.

## 5. Minor units, idempotency, refunds

Further methods of `PayOrderTest`.

```java
@DataProvider
public Object[][] currencies() {
    return new Object[][] {
            {"EUR", 6800L, "eur"},
            {"JPY", 1000L, "jpy"},
    };
}

@Test(dataProvider = "currencies", groups = {"checkout", "critical"})
public void Should_ChargeTheTotalInMinorUnits_When_TheOrderIsPaid(String currency, long expectedAmount, String expectedCurrency)
        throws StripeException {
    CheckoutOrderDto currencyOrder = checkoutClient.createOrder(CheckoutOrders.twoMugsIn(currency), HttpStatus.SC_CREATED);

    PaymentDto payment = checkoutClient.pay(currencyOrder.id(), TestCards.VISA, UUID.randomUUID(), HttpStatus.SC_OK);
    stripe.track(payment.paymentIntentId());

    PaymentIntent intent = stripe.paymentIntent(payment.paymentIntentId());
    long charged = intent.getAmount();
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(charged, expectedAmount, "amount in the currency's minor unit");
    softly.assertEquals(intent.getCurrency(), expectedCurrency, "currency");
    softly.assertAll();
}

@Test(groups = {"checkout", "critical"})
public void Should_ReuseOnePayment_When_PayIsRetriedWithTheSameKey() {
    UUID idempotencyKey = UUID.randomUUID();
    PaymentDto first = checkoutClient.pay(order.id(), TestCards.VISA, idempotencyKey, HttpStatus.SC_OK);
    stripe.track(first.paymentIntentId());

    PaymentDto retried = checkoutClient.pay(order.id(), TestCards.VISA, idempotencyKey, HttpStatus.SC_OK);

    Assert.assertEquals(retried.paymentIntentId(), first.paymentIntentId(), "PaymentIntent of the retried payment");
}

@DataProvider
public Object[][] refunds() {
    return new Object[][] {
            {6800L, "Refunded"},
            {1500L, "PartiallyRefunded"},
    };
}

@Test(dataProvider = "refunds", groups = {"checkout", "critical"})
public void Should_RefundTheRequestedAmount_When_ARefundIsIssued(long refundMinor, String expectedOrderStatus) throws StripeException {
    PaymentDto payment = checkoutClient.pay(order.id(), TestCards.VISA, UUID.randomUUID(), HttpStatus.SC_OK);
    stripe.track(payment.paymentIntentId());

    CheckoutOrderDto refundedOrder = checkoutClient.refund(order.id(), refundMinor, HttpStatus.SC_CREATED);

    Refund refund = stripe.onlyRefundOf(payment.paymentIntentId());
    long refunded = refund.getAmount();
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(refundedOrder.status(), expectedOrderStatus, "order status");
    softly.assertEquals(refunded, refundMinor, "amount refunded at Stripe");
    softly.assertEquals(refund.getStatus(), "succeeded", "refund status");
    softly.assertAll();
}
```

- Zero-decimal currencies (JPY, KRW) take the whole amount; three-decimal ones (KWD, BHD) take three decimals and
  must end in `0`. Check Stripe's currency page before adding a row.
- The idempotency test proves the SUT forwards a stable key to Stripe (`RequestOptions.builder().setIdempotencyKey`)
  or dedupes itself. Two different ids mean a retried click can charge twice.
- Async refund outcomes (`pm_card_refundFail`, `pm_card_pendingRefund`) end through a webhook: assert them in the
  webhook suite.

## 6. Subscriptions with a test clock

The SUT must accept an existing Stripe customer in its test environment (a documented seam), and `stripe listen`
must forward `invoice.*` events to it (`webhooks.md` §3). The class is shaped like `PayOrderTest`, with a
`SubscriptionClient` in `@BeforeClass`.

```java
@Test(groups = {"checkout", "critical"})
public void Should_StayActive_When_TheMonthlyRenewalIsPaid() throws StripeException {
    TestClock clock = stripe.startClock(Instant.parse("2026-01-01T09:00:00Z"), "monthly renewal");
    Customer customer = stripe.customerOnClock(clock.getId(), TestCards.VISA);
    SubscriptionDto subscription = subscriptionClient.subscribe(customer.getId(), Plans.MONTHLY_PRICE_ID, HttpStatus.SC_CREATED);

    stripe.advanceClock(clock.getId(), Instant.parse("2026-02-01T11:00:00Z"));

    SubscriptionDto renewed = await("second paid invoice of " + subscription.id())
            .atMost(Duration.ofSeconds(60))
            .pollInterval(Duration.ofSeconds(2))
            .until(() -> subscriptionClient.get(subscription.id(), HttpStatus.SC_OK), current -> current.paidInvoices() > 1);
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(renewed.paidInvoices(), 2, "paid invoices after one month");
    softly.assertEquals(renewed.status(), "Active", "subscription status");
    softly.assertAll();
}
```

- The poll ends at any second paid invoice and the assertion says how many: two charges for one month fail with the count.
- A clock can only move forward, at most two billing intervals per advance; a renewal invoice stays `draft` for
  about an hour, so advance past that window.
- Up to three customers per clock. A clock is deleted automatically after 30 days; `cleanUp()` deletes it now.
- Objects a clock generates are left out of unfiltered list calls: filter by customer or clock.

## Anti-patterns

- A `sk_live_` key in a CI variable "because the sandbox was down" — the guard throws; keep it that way.
- Accepting either of two statuses in one assertion — pin the one status the card produces.
- Asserting the SUT's success message and never retrieving the PaymentIntent.
- Raw card numbers in API calls — use the `pm_card_*` token.
- `Thread.sleep` while a clock advances or a webhook lands — Awaitility with a deadline.
- One test card shared by parallel scenarios that save it to a customer — card state carries over; give each its own.
