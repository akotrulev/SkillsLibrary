# Stripe sandbox at the API layer (NUnit + RestSharp + Stripe.net)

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
on 2026-11-14. SDK surface checked in the `Stripe.net` 53.1.0 source (`StripeClient.V1.*`, `EventUtility`).

## Versions

| Package | Version | Note |
|---|---|---|
| `Stripe.net` | **53.1.0** | Each major pins one Stripe API version (`StripeConfiguration.ApiVersion`); match the SUT's major, never up-level it as a side effect |
| `RestSharp` | 114.1.0 | The lane's pin (`api-project-setup`); clients come from `api-client-writer` |
| Stripe CLI | 1.55.11 | `stripe listen` / `stripe trigger` — see `webhooks.md` |

## 1. The guard and the sandbox client

`ApiTests/Support/StripeSandbox.cs`. The only place that holds the key, refuses a live one, reads provider state
and owns cleanup.

```csharp
using NUnit.Framework;
using Stripe;
using Stripe.TestHelpers;

namespace Example.ApiTests.Support;

public sealed class StripeSandbox
{
    private static readonly string[] TestModePrefixes = ["sk_test_", "rk_test_"];
    private static readonly string[] CancellableStatuses =
        ["requires_payment_method", "requires_confirmation", "requires_action", "requires_capture"];

    private readonly StripeClient _client;
    private readonly List<string> _paymentIntentIds = [];
    private readonly List<string> _clockIds = [];

    private StripeSandbox(StripeClient client) => _client = client;

    public static StripeSandbox FromEnvironment()
    {
        string? key = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("STRIPE_SECRET_KEY is not set");
        }

        if (!TestModePrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"Refusing to run payment tests: STRIPE_SECRET_KEY starts with '{key[..Math.Min(8, key.Length)]}', not a test-mode prefix");
        }

        return new StripeSandbox(new StripeClient(key));
    }

    public void Track(string paymentIntentId) => _paymentIntentIds.Add(paymentIntentId);

    public async Task<PaymentIntent> PaymentIntentAsync(string id)
    {
        PaymentIntent intent = await _client.V1.PaymentIntents.GetAsync(id);
        if (intent.Livemode)
        {
            throw new InvalidOperationException($"PaymentIntent {id} is live-mode: the SUT is not on a sandbox key");
        }

        return intent;
    }

    public async Task<Refund> OnlyRefundOfAsync(string paymentIntentId)
    {
        StripeList<Refund> refunds = await _client.V1.Refunds.ListAsync(new RefundListOptions { PaymentIntent = paymentIntentId });
        if (refunds.Data.Count != 1)
        {
            throw new InvalidOperationException($"PaymentIntent {paymentIntentId} has {refunds.Data.Count} refunds, expected one");
        }

        return refunds.Data[0];
    }

    public async Task<TestClock> StartClockAsync(DateTime frozenTime)
    {
        TestClock clock = await _client.V1.TestHelpers.TestClocks.CreateAsync(
            new TestClockCreateOptions { FrozenTime = frozenTime, Name = TestContext.CurrentContext.Test.Name });
        _clockIds.Add(clock.Id);
        return clock;
    }

    public async Task<Customer> CustomerOnClockAsync(string clockId, string paymentMethodToken)
    {
        Customer customer = await _client.V1.Customers.CreateAsync(new CustomerCreateOptions
        {
            TestClock = clockId,
            Email = $"qa.{Guid.NewGuid():N}@example.test",
        });
        PaymentMethod method = await _client.V1.PaymentMethods.AttachAsync(
            paymentMethodToken, new PaymentMethodAttachOptions { Customer = customer.Id });
        return await _client.V1.Customers.UpdateAsync(customer.Id, new CustomerUpdateOptions
        {
            InvoiceSettings = new CustomerInvoiceSettingsOptions { DefaultPaymentMethod = method.Id },
        });
    }

    public async Task AdvanceClockAsync(string clockId, DateTime frozenTime)
    {
        await _client.V1.TestHelpers.TestClocks.AdvanceAsync(clockId, new TestClockAdvanceOptions { FrozenTime = frozenTime });
        TestClock settled = await WaitFor.Async<TestClock>(
            async ct => await _client.V1.TestHelpers.TestClocks.GetAsync(clockId, cancellationToken: ct),
            clock => clock.Status != "advancing",
            timeout: TimeSpan.FromSeconds(90),
            interval: TimeSpan.FromSeconds(1));
        if (settled.Status != "ready")
        {
            throw new InvalidOperationException($"Test clock {clockId} ended in status {settled.Status}");
        }
    }

    public async Task CleanUpAsync()
    {
        foreach (string id in _paymentIntentIds)
        {
            PaymentIntent intent = await _client.V1.PaymentIntents.GetAsync(id);
            if (CancellableStatuses.Contains(intent.Status))
            {
                await _client.V1.PaymentIntents.CancelAsync(id);
            }
        }

        foreach (string clockId in _clockIds)
        {
            await _client.V1.TestHelpers.TestClocks.DeleteAsync(clockId);
        }

        _paymentIntentIds.Clear();
        _clockIds.Clear();
    }
}
```

- `WaitFor.Async` is the bounded poll of `qa/dotnet/skills/db-testing/connection`, kept once in `Support`.
- `OnlyRefundOfAsync` throws unless there is exactly one refund, so a refund sent twice fails the test.
- The guard covers the test's key. The SUT holds its own: a PaymentIntent the SUT created under another account or
  a live key cannot be read with the test key (`resource_missing`), and the `Livemode` check catches the rest.
- Deleting a clock deletes its customers and cancels their subscriptions. Succeeded payments stay in the sandbox;
  tag what the SUT creates with an order id in `metadata` so a leftover can be traced.

## 2. Test cards

`ApiTests/Support/TestCards.cs` — `const` so they can feed `[TestCase]`.

```csharp
namespace Example.ApiTests.Support;

public static class TestCards
{
    public const string Visa = "pm_card_visa";
    public const string GenericDecline = "pm_card_visa_chargeDeclined";
    public const string InsufficientFunds = "pm_card_visa_chargeDeclinedInsufficientFunds";
    public const string LostCard = "pm_card_visa_chargeDeclinedLostCard";
    public const string ExpiredCard = "pm_card_chargeDeclinedExpiredCard";
    public const string IncorrectCvc = "pm_card_chargeDeclinedIncorrectCvc";
    public const string AuthenticationAlways = "pm_card_authenticationRequired";
    public const string AuthenticationThenInsufficientFunds = "pm_card_authenticationRequiredChargeDeclinedInsufficientFunds";
    public const string Dispute = "pm_card_createDispute";
    public const string RefundFails = "pm_card_refundFail";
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
`code`, not `decline_code`: test them in their own `[TestCase]` set against `LastPaymentError.Code`.

## 3. The SUT contract used in the samples

The samples assume these routes. Take yours from the contract.

| Route | `CheckoutClient` method | Answers |
|---|---|---|
| `POST /api/checkout/orders` | `CreateOrderAsync` | `201` and the order |
| `GET /api/checkout/orders/{id}` | `GetOrderAsync` | `200` and the order |
| `POST /api/checkout/orders/{id}/payments`, header `Idempotency-Key` | `PayAsync(orderId, paymentMethodId, idempotencyKey)` | `200` and the payment, or a `402` problem with `declineCode` and `paymentIntentId` |
| `POST /api/checkout/orders/{id}/refunds` | `RefundAsync` | `201` and the order |
| `GET /api/checkout/orders/{id}/shipments` | `GetShipmentsAsync` | `200` and the shipments |

`CheckoutClient` is written by `api-client-writer` on the suite's `BaseApiClient`: the overload without a status is raw,
the one with it is typed. `ReadPaymentProblem` is `ReadProblem` for the `402`'s own DTO.
`CheckoutOrders.TwoMugsIn("EUR")` is an ObjectMother over a seeded catalog where a mug costs EUR 34.00 / JPY 500.

## 4. Payment outcomes

```csharp
using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;
using Stripe;

namespace Example.ApiTests.Tests;

[AllureFeature("Checkout")]
public sealed class PayOrderTests : BaseApiTest
{
    private CheckoutClient _checkoutClient = null!;
    private StripeSandbox _stripe = null!;
    private CheckoutOrderDto _order = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _checkoutClient = new CheckoutClient(await tokens.GetTokenAsync(TokenProvider.Ana));
    }

    [OneTimeTearDown]
    public void SignOut() => _checkoutClient.Dispose();

    [SetUp]
    public async Task ConnectToSandboxAndOrderTwoMugs()
    {
        _stripe = StripeSandbox.FromEnvironment();
        _order = await _checkoutClient.CreateOrderAsync(CheckoutOrders.TwoMugsIn("EUR"), HttpStatusCode.Created);
    }

    [TearDown]
    public Task ReleaseSandboxObjects() => _stripe.CleanUpAsync();

    [Test]
    [Category("critical")]
    public async Task Should_MarkTheOrderPaid_When_TheCardSucceeds()
    {
        PaymentDto payment = await _checkoutClient.PayAsync(_order.Id, TestCards.Visa, Guid.NewGuid(), HttpStatusCode.OK);
        _stripe.Track(payment.PaymentIntentId);

        CheckoutOrderDto paidOrder = await _checkoutClient.GetOrderAsync(_order.Id, HttpStatusCode.OK);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(payment.PaymentIntentId);
        Assert.Multiple(() =>
        {
            Assert.That(paidOrder.Status, Is.EqualTo("Paid"), "order status");
            Assert.That(intent.Status, Is.EqualTo("succeeded"), "PaymentIntent status");
            Assert.That(intent.Amount, Is.EqualTo(6800), "amount charged, in cents");
        });
    }

    [TestCase(TestCards.GenericDecline, "generic_decline")]
    [TestCase(TestCards.InsufficientFunds, "insufficient_funds")]
    [TestCase(TestCards.LostCard, "lost_card")]
    [Category("critical")]
    public async Task Should_LeaveTheOrderUnpaid_When_TheCardIsDeclined(string card, string expectedDeclineCode)
    {
        RestResponse refusal = await _checkoutClient.PayAsync(_order.Id, card, Guid.NewGuid());

        PaymentProblemDto problem = _checkoutClient.ReadPaymentProblem(refusal, HttpStatusCode.PaymentRequired);
        _stripe.Track(problem.PaymentIntentId);
        CheckoutOrderDto unpaidOrder = await _checkoutClient.GetOrderAsync(_order.Id, HttpStatusCode.OK);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(problem.PaymentIntentId);
        Assert.Multiple(() =>
        {
            Assert.That(problem.DeclineCode, Is.EqualTo(expectedDeclineCode), "decline code in the response");
            Assert.That(unpaidOrder.Status, Is.EqualTo("PaymentFailed"), "order status");
            Assert.That(intent.Status, Is.EqualTo("requires_payment_method"), "PaymentIntent status");
            Assert.That(intent.LastPaymentError.DeclineCode, Is.EqualTo(expectedDeclineCode), "decline code at Stripe");
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_HoldTheOrder_When_TheCardRequiresAuthentication()
    {
        PaymentDto payment = await _checkoutClient.PayAsync(_order.Id, TestCards.AuthenticationAlways, Guid.NewGuid(), HttpStatusCode.OK);
        _stripe.Track(payment.PaymentIntentId);

        CheckoutOrderDto heldOrder = await _checkoutClient.GetOrderAsync(_order.Id, HttpStatusCode.OK);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(payment.PaymentIntentId);
        Assert.Multiple(() =>
        {
            Assert.That(heldOrder.Status, Is.EqualTo("AwaitingAuthentication"), "order status");
            Assert.That(intent.Status, Is.EqualTo("requires_action"), "PaymentIntent status");
        });
    }
}
```

Every payment sends an idempotency key of its own. The amount is the literal the catalog gives, not the order's own total: a
total computed wrong would match itself. The 3DS test stops at `requires_action`: answering the challenge needs a
browser (`checkout-ui.md`), and teardown cancels the open intent.

## 5. Minor units, idempotency, refunds

Further methods of `PayOrderTests`.

```csharp
[TestCase("EUR", 6800L, "eur")]
[TestCase("JPY", 1000L, "jpy")]
[Category("critical")]
public async Task Should_ChargeTheTotalInMinorUnits_When_TheOrderIsPaid(string currency, long expectedAmount, string expectedCurrency)
{
    CheckoutOrderDto order = await _checkoutClient.CreateOrderAsync(CheckoutOrders.TwoMugsIn(currency), HttpStatusCode.Created);

    PaymentDto payment = await _checkoutClient.PayAsync(order.Id, TestCards.Visa, Guid.NewGuid(), HttpStatusCode.OK);
    _stripe.Track(payment.PaymentIntentId);

    PaymentIntent intent = await _stripe.PaymentIntentAsync(payment.PaymentIntentId);
    Assert.Multiple(() =>
    {
        Assert.That(intent.Amount, Is.EqualTo(expectedAmount), "amount in the currency's minor unit");
        Assert.That(intent.Currency, Is.EqualTo(expectedCurrency), "currency");
    });
}

[Test]
[Category("critical")]
public async Task Should_ReuseOnePayment_When_PayIsRetriedWithTheSameKey()
{
    Guid idempotencyKey = Guid.NewGuid();
    PaymentDto first = await _checkoutClient.PayAsync(_order.Id, TestCards.Visa, idempotencyKey, HttpStatusCode.OK);
    _stripe.Track(first.PaymentIntentId);

    PaymentDto retried = await _checkoutClient.PayAsync(_order.Id, TestCards.Visa, idempotencyKey, HttpStatusCode.OK);

    Assert.That(retried.PaymentIntentId, Is.EqualTo(first.PaymentIntentId), "PaymentIntent of the retried payment");
}

[TestCase(6800L, "Refunded")]
[TestCase(1500L, "PartiallyRefunded")]
[Category("critical")]
public async Task Should_RefundTheRequestedAmount_When_ARefundIsIssued(long refundMinor, string expectedOrderStatus)
{
    PaymentDto payment = await _checkoutClient.PayAsync(_order.Id, TestCards.Visa, Guid.NewGuid(), HttpStatusCode.OK);
    _stripe.Track(payment.PaymentIntentId);

    CheckoutOrderDto refundedOrder = await _checkoutClient.RefundAsync(_order.Id, refundMinor, HttpStatusCode.Created);

    Refund refund = await _stripe.OnlyRefundOfAsync(payment.PaymentIntentId);
    Assert.Multiple(() =>
    {
        Assert.That(refundedOrder.Status, Is.EqualTo(expectedOrderStatus), "order status");
        Assert.That(refund.Amount, Is.EqualTo(refundMinor), "amount refunded at Stripe");
        Assert.That(refund.Status, Is.EqualTo("succeeded"), "refund status");
    });
}
```

- Zero-decimal currencies (JPY, KRW) take the whole amount; three-decimal ones (KWD, BHD) take three decimals and
  must end in `0`. Check Stripe's currency page before adding a row.
- The idempotency test proves the SUT forwards a stable key to Stripe (`RequestOptions.IdempotencyKey`) or dedupes
  itself. Two different ids mean a retried click can charge twice.
- Async refund outcomes (`pm_card_refundFail`, `pm_card_pendingRefund`) end through a webhook: assert them in the
  webhook suite.

## 6. Subscriptions with a test clock

The SUT must accept an existing Stripe customer in its test environment (a documented seam), and `stripe listen`
must forward `invoice.*` events to it (`webhooks.md` §3). The class is shaped like `PayOrderTests`, with a
`SubscriptionClient` in `[OneTimeSetUp]`.

```csharp
[Test]
[Category("critical")]
public async Task Should_StayActive_When_TheMonthlyRenewalIsPaid()
{
    TestClock clock = await _stripe.StartClockAsync(new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc));
    Customer customer = await _stripe.CustomerOnClockAsync(clock.Id, TestCards.Visa);
    SubscriptionDto subscription = await _subscriptionClient.SubscribeAsync(customer.Id, Plans.MonthlyPriceId, HttpStatusCode.Created);

    await _stripe.AdvanceClockAsync(clock.Id, new DateTime(2026, 2, 1, 11, 0, 0, DateTimeKind.Utc));

    SubscriptionDto renewed = await WaitFor.Async<SubscriptionDto>(
        async _ => await _subscriptionClient.GetAsync(subscription.Id, HttpStatusCode.OK),
        current => current.PaidInvoices > 1,
        timeout: TimeSpan.FromSeconds(60),
        interval: TimeSpan.FromSeconds(2));
    Assert.Multiple(() =>
    {
        Assert.That(renewed.PaidInvoices, Is.EqualTo(2), "paid invoices after one month");
        Assert.That(renewed.Status, Is.EqualTo("Active"), "subscription status");
    });
}
```

- The poll ends at any second paid invoice and the assertion says how many: two charges for one month fail with the count.
- A clock can only move forward, at most two billing intervals per advance; a renewal invoice stays `draft` for
  about an hour, so advance past that window.
- Up to three customers per clock. A clock is deleted automatically after 30 days; `CleanUpAsync` deletes it now.
- Objects a clock generates are left out of unfiltered list calls: filter by customer or clock.

## Anti-patterns

- A `sk_live_` key in a CI variable "because the sandbox was down" — the guard throws; keep it that way.
- `Assert.That(status, Is.EqualTo(200).Or.EqualTo(402))` — pin the one status the card produces.
- Asserting the SUT's success message and never retrieving the PaymentIntent.
- Raw card numbers in API calls — use the `pm_card_*` token.
- `Task.Delay` while a clock advances or a webhook lands — poll the status with a deadline.
- One test card shared by parallel scenarios that save it to a customer — card state carries over; give each its own.
