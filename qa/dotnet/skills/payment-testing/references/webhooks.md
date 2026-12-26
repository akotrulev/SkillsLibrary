# Testing the SUT's Stripe webhook handler (.NET)

Signature scheme checked against the `Stripe.net` 53.1.0 source (`EventUtility.ComputeSignature`,
`EventUtility.ConstructEvent`, default tolerance 300 s) and the CLI against
[docs.stripe.com/cli/listen](https://docs.stripe.com/cli/listen) on 2026-11-14.

Two ways in, used for different questions:

| Question | Way in | Why |
|---|---|---|
| Does the handler verify signatures and apply an event once? | **Signed test events** posted straight to the SUT | Deterministic: the test owns the event id, the body and the timestamp |
| Does a real Stripe event reach the handler and move the order? | **`stripe listen --forward-to`** in the local run or CI job | The real delivery path, real event shape, real API version |

Stripe can deliver one event more than once and in any order. A handler that is not idempotent on the event id
ships a second parcel or books a second ledger row; that is the defect these tests exist for.

## 1. Signing an event

`StripeEventBuilder` builds the body; `WebhookSigner` builds the `Stripe-Signature` header (`t=<unix>,v1=<hex
HMAC-SHA256 of "<t>.<body>">`). The secret is the one the SUT is configured with (`STRIPE_WEBHOOK_SECRET`).

```csharp
using System.Globalization;
using System.Text.Json.Nodes;
using Stripe;

namespace Example.ApiTests.Support;

public sealed class StripeEventBuilder
{
    private string _id = $"evt_qa_{Guid.NewGuid():N}";
    private string _type = "payment_intent.succeeded";
    private string _apiVersion = StripeConfiguration.ApiVersion;
    private DateTimeOffset _created = DateTimeOffset.UtcNow;
    private JsonNode _dataObject = new JsonObject();

    public StripeEventBuilder WithId(string id) { _id = id; return this; }
    public StripeEventBuilder OfType(string type) { _type = type; return this; }
    public StripeEventBuilder WithApiVersion(string apiVersion) { _apiVersion = apiVersion; return this; }
    public StripeEventBuilder CreatedAt(DateTimeOffset created) { _created = created; return this; }
    public StripeEventBuilder About(StripeEntity entity) { _dataObject = JsonNode.Parse(entity.ToJson())!; return this; }

    public string Build() => new JsonObject
    {
        ["id"] = _id,
        ["object"] = "event",
        ["type"] = _type,
        ["api_version"] = _apiVersion,
        ["created"] = _created.ToUnixTimeSeconds(),
        ["livemode"] = false,
        ["pending_webhooks"] = 1,
        ["data"] = new JsonObject { ["object"] = _dataObject.DeepClone() },
    }.ToJsonString();
}

public sealed class WebhookSigner(string secret)
{
    public string HeaderFor(string payload) => HeaderFor(payload, DateTimeOffset.UtcNow);

    public string HeaderFor(string payload, DateTimeOffset signedAt)
    {
        string timestamp = signedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return $"t={timestamp},v1={EventUtility.ComputeSignature(secret, timestamp, payload)}";
    }
}
```

- The event's `data.object` is the **real** sandbox PaymentIntent the SUT created (retrieved through
  `StripeSandbox`), so a handler that re-reads the intent from Stripe finds it.
- `api_version` defaults to the SDK's pinned version: `EventUtility.ConstructEvent` in a .NET SUT rejects a
  mismatched version unless it opts out.
- The payload is sent byte for byte. `WebhookClient` is a `BaseApiClient` with an empty token;
  `DeliverAsync(payload, signature)` uses `AddStringBody(payload, ContentType.Json)` and the `Stripe-Signature` header — never `AddJsonBody`, which
  re-serialises and breaks the signature.

## 2. Idempotency and signature failure

The SUT in the samples fulfils on `payment_intent.succeeded` only (Stripe's recommendation), creating one shipment
per order; the pay endpoint itself creates none. Use the side effect your handler owns.

```csharp
using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Configuration;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;
using Stripe;

namespace Example.ApiTests.Tests;

[AllureFeature("Checkout")]
public sealed class StripeWebhookTests : BaseApiTest
{
    private CheckoutClient _checkoutClient = null!;
    private WebhookClient _webhookClient = null!;
    private WebhookSigner _signer = null!;
    private StripeSandbox _stripe = null!;
    private CheckoutOrderDto _order = null!;
    private string _paymentSucceeded = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _checkoutClient = new CheckoutClient(await tokens.GetTokenAsync(TokenProvider.Ana));
        _webhookClient = new WebhookClient();
        _signer = new WebhookSigner(Env.StripeWebhookSecret);
    }

    [OneTimeTearDown]
    public void SignOut()
    {
        _checkoutClient.Dispose();
        _webhookClient.Dispose();
    }

    [SetUp]
    public async Task PayAnOrder()
    {
        _stripe = StripeSandbox.FromEnvironment();
        _order = await _checkoutClient.CreateOrderAsync(CheckoutOrders.TwoMugsIn("EUR"), HttpStatusCode.Created);
        PaymentDto payment = await _checkoutClient.PayAsync(_order.Id, TestCards.Visa, Guid.NewGuid(), HttpStatusCode.OK);
        _stripe.Track(payment.PaymentIntentId);
        PaymentIntent intent = await _stripe.PaymentIntentAsync(payment.PaymentIntentId);
        _paymentSucceeded = new StripeEventBuilder().OfType("payment_intent.succeeded").About(intent).Build();
    }

    [TearDown]
    public Task ReleaseSandboxObjects() => _stripe.CleanUpAsync();

    [Test]
    [Category("critical")]
    public async Task Should_ShipOnce_When_TheSameEventIsDeliveredTwice()
    {
        RestResponse first = await _webhookClient.DeliverAsync(_paymentSucceeded, _signer.HeaderFor(_paymentSucceeded));

        RestResponse duplicate = await _webhookClient.DeliverAsync(_paymentSucceeded, _signer.HeaderFor(_paymentSucceeded));

        IReadOnlyList<ShipmentDto> shipments = await _checkoutClient.GetShipmentsAsync(_order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), first.Content);
            Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.OK), duplicate.Content);
            Assert.That(shipments, Has.Count.EqualTo(1), "shipments of the order");
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_ShipNothing_When_TheEventIsForged()
    {
        WebhookSigner forger = new("whsec_not_the_endpoint_secret");

        RestResponse refusal = await _webhookClient.DeliverAsync(_paymentSucceeded, forger.HeaderFor(_paymentSucceeded));

        IReadOnlyList<ShipmentDto> shipments = await _checkoutClient.GetShipmentsAsync(_order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), refusal.Content);
            Assert.That(shipments, Is.Empty, "shipments of the order");
        });
    }

    [Test]
    [Category("regression")]
    public async Task Should_ShipNothing_When_TheSignatureIsTooOld()
    {
        string staleSignature = _signer.HeaderFor(_paymentSucceeded, DateTimeOffset.UtcNow.AddMinutes(-10));

        RestResponse refusal = await _webhookClient.DeliverAsync(_paymentSucceeded, staleSignature);

        IReadOnlyList<ShipmentDto> shipments = await _checkoutClient.GetShipmentsAsync(_order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), refusal.Content);
            Assert.That(shipments, Is.Empty, "shipments of the order");
        });
    }
}
```

- Run this fixture **without** `stripe listen` forwarding to the same SUT, or the real `payment_intent.succeeded`
  arrives too and the shipment count is no longer the test's to control. Give it its own job or environment.
- The status your handler returns for a bad signature is the contract's: pin that one value.
- Also worth a case: an event for a PaymentIntent the SUT never created returns `200` and ships nothing.

## 3. The real delivery path: `stripe listen` and `stripe trigger`

```bash
export STRIPE_API_KEY="$STRIPE_SECRET_KEY"
export STRIPE_WEBHOOK_SECRET="$(stripe listen --print-secret)"
stripe listen \
  --events payment_intent.succeeded,payment_intent.payment_failed,charge.refunded,charge.dispute.created,invoice.paid,invoice.payment_failed \
  --forward-to http://localhost:8080/webhooks/stripe > stripe-listen.log 2>&1 &
```

- `--forward-to` needs `--events` (or `--all-snapshot`); without one the CLI exits with an error.
- The listener's signing secret is stable across restarts of `stripe listen`, so the SUT can be started with it
  before the listener; export it **before** the SUT starts.
- The CLI never gets `--live`. It reads `STRIPE_API_KEY` from the test-mode secret; the CI step runs the same
  prefix check as `StripeSandbox` before starting it.
- Keep `stripe-listen.log` as a CI artifact: it lists every forwarded event id and the SUT's response code.

End-to-end tests on this path drive the SUT's own flow and wait for the webhook-driven state. They sit in a class of their
own, because the fixture of §2 runs without the listener:

```csharp
[Test]
[Category("critical")]
public async Task Should_ShipTheOrder_When_StripeReportsThePayment()
{
    CheckoutOrderDto order = await _checkoutClient.CreateOrderAsync(CheckoutOrders.TwoMugsIn("EUR"), HttpStatusCode.Created);

    PaymentDto payment = await _checkoutClient.PayAsync(order.Id, TestCards.Visa, Guid.NewGuid(), HttpStatusCode.OK);
    _stripe.Track(payment.PaymentIntentId);

    IReadOnlyList<ShipmentDto> shipments = await WaitFor.Async<IReadOnlyList<ShipmentDto>>(
        async _ => await _checkoutClient.GetShipmentsAsync(order.Id, HttpStatusCode.OK),
        found => found.Count > 0,
        timeout: TimeSpan.FromSeconds(30),
        interval: TimeSpan.FromMilliseconds(500));
    Assert.That(shipments, Has.Count.EqualTo(1), "shipments of the paid order");
}
```

The poll ends at the first shipment and the assertion counts them, so an order shipped twice fails.

`stripe trigger payment_intent.succeeded` creates a fresh PaymentIntent the SUT never saw: use it as a smoke check
that the endpoint answers `200` to an unknown intent (read `stripe-listen.log`), not as an order test.

| Async outcome | Card / action | Event the handler must apply |
|---|---|---|
| Refund fails after succeeding | `pm_card_refundFail`, then refund | `refund.failed` (and `charge.refund.updated`) |
| Refund settles later | `pm_card_pendingRefund`, then refund | `refund.updated` to `succeeded` |
| Dispute opened | `pm_card_createDispute` | `charge.dispute.created` |
| Renewal paid / failed | test clock advance (`stripe-api.md` §6) | `invoice.paid` / `invoice.payment_failed` |

Confirm the event names your SUT subscribes to against its endpoint configuration; the list above is the minimum
a card shop handles.
