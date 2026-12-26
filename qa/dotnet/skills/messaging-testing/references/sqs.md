# Messaging Testing — AWS SQS / SNS (.NET 8 / NUnit)

**Contents:**

- Stack
- The SQS model — visibility timeout, redrive → DLQ, FIFO, SNS fan-out
- Local broker for tests — LocalStack
- Core pattern 1 — producer-assert (the SUT produced message X)
- Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)
- Visibility timeout — received-but-not-deleted → redelivery (the peek-lock analogue)
- Redrive-policy DLQ assertions
- Standard vs FIFO queues
- SNS→SQS fan-out
- Receiving a batch / draining
- Anti-patterns
- Examples
- Rules (hard constraints)
- Cross-references

Ported from the **canonical** Azure Service Bus stack of the `qa/dotnet/skills/messaging-testing/` family (`service-bus`, where .NET
also led), and **.NET leads this `sqs` node too — by the user's choice** (the house default would have been
TypeScript; .NET was picked for this node, the same kind of judgment call Service Bus and WireMock
stated explicitly). This file is the **canonical** `sqs` stack; the `java` (`software.amazon.awssdk:sqs`/`sns`)
and `typescript` (`@aws-sdk/client-sqs`/`client-sns`) siblings are **ported** from it — all three AWS SDKs
mirror the same send / receive / delete model, so this is a true translate-the-concepts port, not a redesign.

This is the **second `messaging-testing` sibling** (service-bus → **SQS** → Kafka → RabbitMQ).
It keeps the **exact same two assertion patterns and the same eventual-consistency condition-wait discipline**
as `service-bus` — only the broker SDK and its settlement semantics change.

Messaging tests assert one of two things about an **async** flow:

- **Producer-assert** — the SUT, when exercised, **produced** message X onto a queue.
- **Consumer-assert** — the SUT **consumed** a message and produced an observable **side-effect Y** (a row
  written, an email sent, another message published).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has no
> synchronous return you can assert on the next line. The message is in flight; the consumer runs on its own
> schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the message
> (or its effect) to appear, with a bounded timeout — **never `Task.Delay` / `Thread.Sleep`**. This is the
> exact lineage of `qa-dotnet:db-connection`'s `WaitForAsync` poll and `references/service-bus.md`'s
> condition-wait. SQS gives you the **`WaitTimeSeconds` long-poll** as a better primitive than spin-polling for
> the receive side: `ReceiveMessageAsync` with `WaitTimeSeconds` blocks up to a bounded window (max **20s**)
> for a message to arrive, then returns it or no message. That bounded wait *is* the
> condition-wait; a fixed sleep is not.

## Stack

- .NET 8, C# (nullable reference types on), NUnit 4.x — **async all the way** (`SendMessageAsync`,
  `ReceiveMessageAsync`, `DeleteMessageAsync`; never `.Result` / `.Wait()`)
- `AWSSDK.SQS` (`AmazonSQSClient` — send / receive / delete / queue attributes) and
  `AWSSDK.SimpleNotificationService` (`AmazonSimpleNotificationServiceClient`) for SNS→SQS fan-out
- `Testcontainers.LocalStack` (`LocalStackBuilder`) — boots **LocalStack** (the local AWS emulator) and
  surfaces an endpoint URL the SDK clients point at via `ServiceURL`
- The SUT's typed publisher/consumer is **constructor-injected** with the `IAmazonSQS` client (or the
  resolved queue URL) — never a static client or an endpoint read inside a `[Test]`

```
IntegrationTests/
├── Fixtures/
│   └── SqsFixture.cs          ← boots LocalStack, creates the queues (+DLQ via redrive), exposes the SQS client + URLs
├── Messaging/
│   ├── SqsSeeder.cs           ← sends the input message of a consumer test
│   ├── SqsProbe.cs            ← test-side reader: bounded long-poll, typed messages, delete after read
│   └── WaitFor.cs             ← bounded condition-wait for consumer side-effects (reused from qa-db-testing)
└── OrderPublishingTests.cs
```

## The SQS model — visibility timeout, redrive → DLQ, FIFO, SNS fan-out

SQS has **no peek-lock and no per-message ack**. The whole settlement model is:

- **Queue** — competing consumers; one `ReceiveMessage` returns up to 10 messages and **hides** each one for
  its **visibility timeout** instead of removing it. You then call **`DeleteMessage`** (with the message's
  **`ReceiptHandle`**) to remove it — that delete *is* the "I processed it" ack. If you don't delete before
  the visibility timeout elapses, the message becomes visible again and is **redelivered**. There is no
  "receive-and-delete" mode — every receive is followed by an explicit delete when you're done.
- **Visibility timeout** — the SQS analogue of Service Bus's peek-lock: a received message is *invisible*, not
  gone, until you delete it (or the timeout expires → redelivery). `ChangeMessageVisibilityAsync` lets a test
  shorten it to force fast redelivery.
- **Redrive policy → dead-letter queue (DLQ)** — a queue's `RedrivePolicy` attribute names a separate DLQ and
  a `maxReceiveCount`. After a message has been **received** `maxReceiveCount` times **without being deleted**,
  SQS moves it to the DLQ. The DLQ is just another SQS queue — you receive from it to assert. *(This is the
  redrive-policy analogue of Service Bus's `MaxDeliveryCount` → DLQ sub-queue.)*
- **Standard vs FIFO** — a **FIFO** queue's name ends `.fifo` (`FifoQueue=true`); every send needs a
  **`MessageGroupId`** (ordering scope) and a **`MessageDeduplicationId`** (or `ContentBasedDeduplication=true`
  to derive it from the body). Standard queues are best-effort-ordered and at-least-once; FIFO is
  exactly-once-per-dedup-window and ordered within a group.
- **SNS→SQS fan-out** — the topics/subscriptions analogue. Publish once to an **SNS topic**; each **SQS queue
  subscribed** to it gets a copy. Set `RawMessageDelivery=true` on the subscription or the SNS envelope wraps
  your payload in JSON. The subscribed queue also needs an access policy allowing the topic to send to it
  (LocalStack sets this for you when SNS creates the subscription).

## Local broker for tests — LocalStack

There is no in-memory SQS. For deterministic local + CI tests, run **LocalStack** (`localstack/localstack`),
which emulates SQS + SNS on a single endpoint (default `:4566`). Point every SDK client at that endpoint via
`ServiceURL`; LocalStack accepts any credentials (`test`/`test` by convention) and the account id is
`000000000000`. The cleanest path in .NET is the **`Testcontainers.LocalStack`** module — it boots the
container, owns the readiness wait, and surfaces the endpoint (`http://127.0.0.1:<mapped port>`). Reuse the fixture
discipline: boot once per fixture, pin the image tag (never `latest`), and **never `Task.Delay` for readiness**.

**Create the queues in fixture setup** (there is no `Config.json` equivalent — you declare them through the SDK): the
DLQ first, then the source queue wired to it by a redrive policy. `VisibilityTimeout` is one second in place of the
default 30, so a redelivery is fast in tests.

```csharp
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using IntegrationTests.Messaging;
using NUnit.Framework;
using Testcontainers.LocalStack;

namespace IntegrationTests.Fixtures;

public abstract class SqsFixture
{
    private LocalStackContainer _localstack = null!;

    protected string Endpoint { get; private set; } = null!;
    protected IAmazonSQS Sqs { get; private set; } = null!;
    protected SqsSeeder Seeder { get; private set; } = null!;
    protected SqsProbe Probe { get; private set; } = null!;
    protected string OrdersUrl { get; private set; } = null!;
    protected string OrdersDlqUrl { get; private set; } = null!;
    protected string ShipmentsUrl { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartBrokerAsync()
    {
        _localstack = new LocalStackBuilder("localstack/localstack:3.5").Build();
        await _localstack.StartAsync();

        Endpoint = _localstack.GetConnectionString();
        Sqs = new AmazonSQSClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonSQSConfig { ServiceURL = Endpoint, AuthenticationRegion = "us-east-1" });
        Seeder = new SqsSeeder(Sqs);
        Probe = new SqsProbe(Sqs);

        ShipmentsUrl = await CreateQueueAsync("shipments", []);
        OrdersDlqUrl = await CreateQueueAsync("orders-dlq", []);
        GetQueueAttributesResponse dlq = await Sqs.GetQueueAttributesAsync(OrdersDlqUrl, ["QueueArn"]);
        OrdersUrl = await CreateQueueAsync("orders", new Dictionary<string, string>
        {
            ["VisibilityTimeout"] = "1",
            ["RedrivePolicy"] = $$"""{"deadLetterTargetArn":"{{dlq.QueueARN}}","maxReceiveCount":"3"}""",
        });
    }

    [OneTimeTearDown]
    public async Task StopBrokerAsync()
    {
        Sqs.Dispose();
        await _localstack.DisposeAsync();
    }

    protected async Task<string> CreateQueueAsync(string name, Dictionary<string, string> attributes)
    {
        CreateQueueResponse created = await Sqs.CreateQueueAsync(
            new CreateQueueRequest { QueueName = name, Attributes = attributes });
        return created.QueueUrl;
    }
}
```

> **Cloud test queue alternative.** If your org runs against a real **test** AWS account instead of LocalStack,
> drop the `ServiceURL` override and let the SDK resolve the real endpoint; read the region from env and the
> credentials from the **default AWS credential chain** (instance role / SSO / env vars) — never hard-code an
> access key, never log it (cross-link `qa-dotnet:test-login-tokens` for the secrets-from-env discipline).
> LocalStack is the default for CI determinism; a shared cloud queue makes tests order-dependent unless each
> uses a uniquely named queue.

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT sends; the test **receives with a bounded long-poll** and asserts the message body and attributes.
`ReceiveMessageAsync` with `WaitTimeSeconds` long-polls — it *is* the condition-wait; no message back means
"nothing arrived within the window", a failed produce.

The test-side reader wraps that call:

- **It deletes what it reads**, which is the SQS ack, so nothing leaks into the next test.
- **It returns typed messages.** Deserializing and attribute lookup live here, and a payload that does not fit names the
  queue, the field and the body. A test never sees a `ReceiveMessageResponse`.
- **`Receive` fails by itself when nothing arrives**, naming the queue and the window. `Count` returns what arrived, for
  "exactly N" and "none".
- **`Messages` and `MessageAttributes` may be `null`, not empty**, from version 4 of the AWS SDK for .NET. The probe is
  the one place that has to know.

```csharp
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;

namespace IntegrationTests.Messaging;

public sealed record ReceivedMessage<T>(T Body, string? EventType, string? CorrelationId);

public sealed class SqsProbe(IAmazonSQS sqs)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ReceivedMessage<T>> ReceiveAsync<T>(string queueUrl, TimeSpan timeout)
    {
        Message message = await TakeOneAsync(queueUrl, timeout);
        await sqs.DeleteMessageAsync(queueUrl, message.ReceiptHandle);
        return new ReceivedMessage<T>(
            Deserialize<T>(queueUrl, message.Body), AttributeOf(message, "eventType"), AttributeOf(message, "correlationId"));
    }

    public async Task<string> ReceiveRawAsync(string queueUrl, TimeSpan timeout)
    {
        Message message = await TakeOneAsync(queueUrl, timeout);
        await sqs.DeleteMessageAsync(queueUrl, message.ReceiptHandle);
        return message.Body;
    }

    public async Task AbandonAsync(string queueUrl, TimeSpan timeout)
    {
        Message message = await TakeOneAsync(queueUrl, timeout);
        await sqs.ChangeMessageVisibilityAsync(queueUrl, message.ReceiptHandle, 0);
    }

    public async Task<int> CountAsync(string queueUrl, TimeSpan quietFor)
    {
        int count = 0;
        List<Message> page = await PollAsync(queueUrl, max: 10, quietFor);
        while (page.Count > 0)
        {
            foreach (Message message in page) await sqs.DeleteMessageAsync(queueUrl, message.ReceiptHandle);
            count += page.Count;
            page = await PollAsync(queueUrl, max: 10, quietFor);
        }
        return count;
    }

    private async Task<Message> TakeOneAsync(string queueUrl, TimeSpan timeout) =>
        (await PollAsync(queueUrl, max: 1, timeout)).SingleOrDefault()
        ?? throw new TimeoutException($"No message reached '{queueUrl}' within {timeout}.");

    private async Task<List<Message>> PollAsync(string queueUrl, int max, TimeSpan timeout)
    {
        ReceiveMessageResponse response = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest
        {
            QueueUrl = queueUrl,
            WaitTimeSeconds = (int)timeout.TotalSeconds,
            MaxNumberOfMessages = max,
            MessageAttributeNames = ["All"],
        });
        return response.Messages ?? [];
    }

    private static string? AttributeOf(Message message, string name) =>
        message.MessageAttributes?.GetValueOrDefault(name)?.StringValue;

    private static T Deserialize<T>(string queueUrl, string body)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"'{queueUrl}': {e.Path} does not fit {typeof(T).Name}. Body: {body}", e);
        }
    }
}
```

`OrderPublisher` is production code, constructor-injected with the SQS client and the queue URL, and the order comes from
the builder of `qa-dotnet:test-data-builder`:

```csharp
public class OrderPublishingTests : SqsFixture
{
    private OrderPublisher _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        await Sqs.PurgeQueueAsync(OrdersUrl);
        _sut = new OrderPublisher(Sqs, OrdersUrl);
    }

    [Test]
    public async Task Should_SendOrderPlaced_When_AnOrderIsSubmitted()
    {
        Order order = Orders.Pending().WithTotal(1999).Build();

        await _sut.SubmitAsync(order);

        ReceivedMessage<OrderPlaced> placed = await Probe.ReceiveAsync<OrderPlaced>(OrdersUrl, TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(placed.EventType, Is.EqualTo("OrderPlaced"), "eventType attribute");
            Assert.That(placed.CorrelationId, Is.EqualTo(order.Id.ToString()), "correlationId attribute");
            Assert.That(placed.Body.TotalMinor, Is.EqualTo(1999), "total of the placed order");
        });
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** that polls the queue, already running when the test starts. The test **seeds a message**
and waits for the observable side-effect — eventually consistent, so poll on a condition, never on a clock. The seeder
sends the input:

```csharp
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;

namespace IntegrationTests.Messaging;

public sealed class SqsSeeder(IAmazonSQS sqs)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task SendRawAsync(string queueUrl, string body) => sqs.SendMessageAsync(queueUrl, body);

    public Task SendAsync<T>(string queueUrl, T message, string correlationId) =>
        sqs.SendMessageAsync(new SendMessageRequest
        {
            QueueUrl = queueUrl,
            MessageBody = JsonSerializer.Serialize(message, Json),
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["eventType"] = new() { DataType = "String", StringValue = typeof(T).Name },
                ["correlationId"] = new() { DataType = "String", StringValue = correlationId },
            },
        });
}
```

Read the effect through the API that shows it (`_shipments` is a `ShipmentClient`); a database probe goes in its place
only for a fact no API shows, when the project's rule file names the case.

```csharp
[Test]
public async Task Should_PrepareTheShipment_When_TheOrderIsPaid()
{
    Guid orderId = Guid.NewGuid();

    await Seeder.SendAsync(OrdersUrl, new OrderPaid(orderId), correlationId: orderId.ToString());

    ShipmentDto shipment = await WaitFor.Async(
        probe:     ct => _shipments.FindByOrderIdAsync(orderId, ct),
        predicate: s  => s.Status != "Pending",
        timeout:   TimeSpan.FromSeconds(10),
        interval:  TimeSpan.FromMilliseconds(200));
    Assert.That(shipment.Status, Is.EqualTo("Ready"), $"shipment of order {orderId}");
}
```

The condition is "no longer pending", not "ready": a shipment that ends as `Failed` then fails the assertion at once,
with its status, in place of a timeout.

The `WaitFor.Async` wait condition is the same bounded poll as `qa-dotnet:db-connection` and the Service Bus page —
included so the node is self-contained:

```csharp
public static class WaitFor
{
    public static async Task<T> Async<T>(
        Func<CancellationToken, Task<T?>> probe,
        Func<T, bool>                     predicate,
        TimeSpan                          timeout,
        TimeSpan                          interval,
        CancellationToken                 ct = default) where T : class
    {
        T? last = null;
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            last = await probe(ct);
            if (last is not null && predicate(last)) return last;
            await Task.Delay(interval, ct);
        }
        throw new TimeoutException($"No {typeof(T).Name} met the condition within {timeout}. Last seen: {last}");
    }
}
```

> `Task.Delay` appears **only** as the poll cadence *inside* the bounded wait condition — never as a bare
> `await Task.Delay(5000)` standing in for "the message probably arrived by now". The difference: the wait condition
> returns the instant the condition holds and *fails* if it never does; a bare sleep races the broker.

## Visibility timeout — received-but-not-deleted → redelivery (the peek-lock analogue)

A received message is **invisible**, not gone, for its visibility timeout. If the consumer doesn't
`DeleteMessage` before that window elapses, the message becomes visible again and is **redelivered**. This is
SQS's settlement primitive — there's no `Complete`/`Abandon`. The rule it serves: work is not lost when a worker dies
half way.

The test plays the dead worker. `Probe.AbandonAsync` receives the message and never deletes it, then calls
`ChangeMessageVisibilityAsync(..., 0)`, which makes it visible at once: no sleeping through the timeout. Only then does
the test start the real worker (`_worker`, stopped in `[TearDown]`):

```csharp
[Test]
public async Task Should_PrepareTheShipment_When_AnEarlierWorkerDied()
{
    Guid orderId = Guid.NewGuid();
    await Seeder.SendAsync(OrdersUrl, new OrderPaid(orderId), correlationId: orderId.ToString());
    await Probe.AbandonAsync(OrdersUrl, TimeSpan.FromSeconds(10));

    await _worker.StartAsync(CancellationToken.None);

    ShipmentDto shipment = await WaitFor.Async(
        probe:     ct => _shipments.FindByOrderIdAsync(orderId, ct),
        predicate: s  => s.Status != "Pending",
        timeout:   TimeSpan.FromSeconds(10),
        interval:  TimeSpan.FromMilliseconds(200));
    Assert.That(shipment.Status, Is.EqualTo("Ready"), $"shipment of order {orderId}");
}
```

To see a redelivery from the queue's side, ask for the system attribute `ApproximateReceiveCount`: it is 2 or more on a
redelivered copy.

## Redrive-policy DLQ assertions

The high-value assertion: **a message that kept failing landed in the DLQ**. With `maxReceiveCount=3` (set in
the fixture's redrive policy), a message received 3 times without a delete is moved to the DLQ on the **next**
receive attempt (a documented SQS/LocalStack behaviour — the move is triggered by a receive). The running consumer does
those receives; the test seeds the poison message and long-polls the **DLQ**, for long enough to cover three visibility
timeouts. The payload is not JSON, so the probe's raw read is used:

```csharp
[Test]
public async Task Should_ParkTheMessage_When_ThePayloadIsInvalid()
{
    await Seeder.SendRawAsync(OrdersUrl, "{ not valid order json }");

    string parked = await Probe.ReceiveRawAsync(OrdersDlqUrl, TimeSpan.FromSeconds(20));
    Assert.That(parked, Is.EqualTo("{ not valid order json }"), "payload on the dead-letter queue");
}
```

> With **no consumer in the test**, `Probe.AbandonAsync` called `maxReceiveCount` times and one more receive cause the
> same move. That proves the redrive policy, which is configuration: use it to find out why a DLQ stays empty, not as a
> test of the suite.

## Standard vs FIFO queues

A **FIFO** queue (`.fifo` suffix, `FifoQueue=true`) guarantees ordering within a `MessageGroupId` and
deduplicates within a 5-minute window. Each send must carry a `MessageGroupId`, and a
`MessageDeduplicationId` unless the queue has `ContentBasedDeduplication=true`, which derives it from the body. The rule
that rests on it: a submit that is retried does not announce the order twice.

```csharp
public class OrderRetryTests : SqsFixture
{
    private string _fifoUrl = null!;
    private OrderPublisher _sut = null!;

    [OneTimeSetUp]
    public async Task CreateFifoQueueAsync()
    {
        _fifoUrl = await CreateQueueAsync("orders.fifo", new Dictionary<string, string>
        {
            ["FifoQueue"] = "true",
            ["ContentBasedDeduplication"] = "true",
        });
        _sut = new OrderPublisher(Sqs, _fifoUrl);
    }

    [Test]
    public async Task Should_AnnounceTheOrderOnce_When_TheSubmitIsRetried()
    {
        Order order = Orders.Pending().Build();

        await _sut.SubmitAsync(order);
        await _sut.SubmitAsync(order);

        int announced = await Probe.CountAsync(_fifoUrl, quietFor: TimeSpan.FromSeconds(2));
        Assert.That(announced, Is.EqualTo(1), $"messages for order {order.Id}");
    }
}
```

A publisher that puts a send time in the body fails here under content-based deduplication: the two bodies differ. It
needs a `MessageDeduplicationId` of its own, such as the order id.

## SNS→SQS fan-out

Publish once to an **SNS topic**; assert each **subscribed SQS queue** received its copy — the topics/
subscriptions analogue. Use `RawMessageDelivery=true` so the queue gets your raw payload, not the SNS JSON
envelope. `OrderEventPublisher` is production code, constructor-injected with the SNS client and the topic ARN.

```csharp
public class OrderFanOutTests : SqsFixture
{
    private IAmazonSimpleNotificationService _sns = null!;
    private OrderEventPublisher _sut = null!;
    private string _fulfilmentUrl = null!;
    private string _auditUrl = null!;

    [OneTimeSetUp]
    public async Task SubscribeQueuesAsync()
    {
        _sns = new AmazonSimpleNotificationServiceClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonSimpleNotificationServiceConfig { ServiceURL = Endpoint, AuthenticationRegion = "us-east-1" });
        _fulfilmentUrl = await CreateQueueAsync("fulfilment", []);
        _auditUrl = await CreateQueueAsync("audit", []);

        CreateTopicResponse topic = await _sns.CreateTopicAsync("order-events");
        TopicSubscriptions subscriptions = new(_sns, Sqs);
        await subscriptions.SubscribeRawAsync(topic.TopicArn, _fulfilmentUrl);
        await subscriptions.SubscribeRawAsync(topic.TopicArn, _auditUrl);
        _sut = new OrderEventPublisher(_sns, topic.TopicArn);
    }

    [OneTimeTearDown]
    public void DisposeTopicClient() => _sns.Dispose();

    [Test]
    public async Task Should_ReachEverySubscriber_When_AnOrderIsPlaced()
    {
        Order order = Orders.Pending().Build();

        await _sut.PublishPlacedAsync(order);

        ReceivedMessage<OrderPlaced> toFulfilment = await Probe.ReceiveAsync<OrderPlaced>(_fulfilmentUrl, TimeSpan.FromSeconds(10));
        ReceivedMessage<OrderPlaced> toAudit = await Probe.ReceiveAsync<OrderPlaced>(_auditUrl, TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(toFulfilment.Body.OrderId, Is.EqualTo(order.Id), "order sent to fulfilment");
            Assert.That(toAudit.Body.OrderId, Is.EqualTo(order.Id), "order sent to audit");
        });
    }
}
```

```csharp
public sealed class TopicSubscriptions(IAmazonSimpleNotificationService sns, IAmazonSQS sqs)
{
    public async Task SubscribeRawAsync(string topicArn, string queueUrl)
    {
        GetQueueAttributesResponse queue = await sqs.GetQueueAttributesAsync(queueUrl, ["QueueArn"]);
        await sns.SubscribeAsync(new SubscribeRequest
        {
            TopicArn = topicArn,
            Protocol = "sqs",
            Endpoint = queue.QueueARN,
            Attributes = new Dictionary<string, string> { ["RawMessageDelivery"] = "true" },
        });
    }
}
```

## Receiving a batch / draining

To assert "exactly N messages were produced", read until the queue has been quiet for a bounded time, then compare the
count. SQS returns **at most 10** messages per receive, and often fewer than the queue holds, so `SqsProbe.CountAsync`
loops until a long-poll comes back empty:

```csharp
int produced = await Probe.CountAsync(OrdersUrl, quietFor: TimeSpan.FromSeconds(2));
Assert.That(produced, Is.EqualTo(3), "messages on 'orders'");
```

## Anti-patterns

- **`await Task.Delay(5000)` before receiving / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* `ReceiveMessageAsync` with `WaitTimeSeconds` for the receive side (it
  long-polls, max 20s), and the `WaitFor.Async` bounded poll for consumer side-effects.
- **`WaitTimeSeconds = 0` (short-polling) in a test.** Short-poll returns immediately, usually empty even when
  a message is in flight, so it races the produce. *Fix:* always set `WaitTimeSeconds` (long-poll) — that *is*
  the condition-wait.
- **Receiving but never deleting.** The message stays invisible for the visibility timeout, then redelivers
  into the next test as a "phantom". *Fix:* `DeleteMessageAsync(url, ReceiptHandle)` every message you've
  finished with — that's the SQS ack — or `PurgeQueueAsync` in `[SetUp]`.
- **Treating a receive with no messages as success.** It means nothing arrived in the window — a failed
  produce, not a pass. *Fix:* the probe's `Receive` throws, naming the queue and the window; use `CountAsync` only
  where a number is the expectation.
- **Expecting the DLQ move after exactly `maxReceiveCount` receives.** SQS moves the message on the *next*
  receive after the count is exceeded. *Fix:* let the SUT consumer fail it, and give the DLQ long-poll a window that
  covers `maxReceiveCount` visibility timeouts.
- **Sharing one queue across parallel test classes.** Competing receivers steal each other's messages; asserts
  go non-deterministic. *Fix:* a uniquely named queue per fixture, `PurgeQueueAsync` in `[SetUp]`, and
  `[Parallelizable(ParallelScope.None)]` on the messaging fixtures.
- **FIFO send without a `MessageGroupId`.** The send is rejected. *Fix:* every FIFO send carries a
  `MessageGroupId`; supply a `MessageDeduplicationId` unless `ContentBasedDeduplication=true`.
- **Hard-coding the endpoint / an AWS access key in a `[Test]`.** *Fix:* surface the LocalStack endpoint from
  the fixture; for a cloud test account use the default credential chain + region from env; never log secrets.

## Examples

**End-to-end: a consume → process → republish flow, asserted on the side-message.** The poison case of the same
consumer is the DLQ test above.

```csharp
public class FulfilmentConsumerTests : SqsFixture
{
    [SetUp]
    public async Task SetUp()
    {
        await Sqs.PurgeQueueAsync(OrdersUrl);
        await Sqs.PurgeQueueAsync(ShipmentsUrl);
    }

    [Test]
    public async Task Should_AnnounceTheShipment_When_TheOrderIsPaid()
    {
        Guid orderId = Guid.NewGuid();

        await Seeder.SendAsync(OrdersUrl, new OrderPaid(orderId), correlationId: orderId.ToString());

        ReceivedMessage<ShipmentReady> ready = await Probe.ReceiveAsync<ShipmentReady>(ShipmentsUrl, TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(ready.Body.OrderId, Is.EqualTo(orderId), "order the shipment belongs to");
            Assert.That(ready.CorrelationId, Is.EqualTo(orderId.ToString()), "correlation id");
        });
    }
}
```

Lifecycle for this test:
1. `[OneTimeSetUp]` (in `SqsFixture`) boots LocalStack once and creates the queues (DLQ + source wired by a
   redrive policy); the SQS client, seeder, probe and URLs are surfaced.
2. `[SetUp]` purges the queues so the test starts from empty — tests stay independent and order-free.
3. The test seeds an input message; the running SUT consumer polls `orders` and republishes onto `shipments`; the probe
   **long-polls** the output queue (the condition-wait), deletes what it read, and the test asserts correlation was
   preserved.
4. `[OneTimeTearDown]` disposes the client and the container.

**Test-data builder for message payloads (4+ fields → builder, per the global rules).** `OrderBuilder` carries
`WithTotal(...)`, `WithCustomer(...)` and `Build()`: see `qa-dotnet:test-data-builder`.

```csharp
public static class Orders
{
    public static OrderBuilder Pending() => new OrderBuilder().WithStatus("Pending");
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** `ReceiveMessageAsync` with `WaitTimeSeconds`
  for the receive side (bounded long-poll, max 20s); `WaitFor.Async` for consumer side-effects. **No bare
  `Task.Delay` / `Thread.Sleep`** as an assertion wait — `Task.Delay` only as the poll cadence inside the
  bounded wait condition. Never short-poll (`WaitTimeSeconds = 0`) in a test.
- The SUT's publisher/consumer is **constructor-injected** with the `IAmazonSQS` client / queue URL — never a
  static client or an endpoint read inside a `[Test]`.
- **Delete (ack) every message you've finished processing** with its `ReceiptHandle`, or `PurgeQueueAsync` in
  `[SetUp]`. Never leave an un-deleted message to redeliver into the next test.
- **Independent tests:** uniquely named queue per fixture **or** `PurgeQueueAsync` in `[SetUp]`; integration
  fixtures `[Parallelizable(ParallelScope.None)]` unless verified isolated.
- Assert the **fact**, not the absence: a receive with no messages is a *failed* produce, and the probe's
  `Receive` throws on it.
- **DLQ via redrive policy:** let the SUT fail the message, then long-poll the DLQ with a window that covers
  `maxReceiveCount` visibility timeouts. The move happens on the receive after the last allowed one.
- **Async all the way** — `await` every SQS/SNS call; `Dispose` clients; never `.Result` / `.Wait()`.
- Local broker = **LocalStack via Testcontainers** (pinned image; queues created in fixture setup); a cloud
  test account uses the **default credential chain + region from env**, read lazily, never logged.
- Test names `Should_<Outcome>_When_<Condition>`; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `qa-java:messaging-testing` — same skill, Java 21 / TestNG (`software.amazon.awssdk:sqs`/`sns`:
  `SqsClient.builder().endpointOverride(...)`, `receiveMessage(b -> b.waitTimeSeconds(10)...)`,
  `RedrivePolicy` attribute, Awaitility for side-effects, `org.testcontainers:localstack`
  `LocalStackContainer`). Structure ported, not code.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`@aws-sdk/client-sqs`/`client-sns`:
  `new SQSClient({ endpoint })`, `ReceiveMessageCommand({ WaitTimeSeconds: 10 })`, `expect.poll` for
  side-effects, `@testcontainers/localstack`).
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus on the emulator; **the `service-bus`-vs-`sqs` boundary**: Service Bus peek-lock + DLQ *sub-queue* vs SQS
  visibility-timeout + redrive-policy *DLQ queue* — same condition-wait discipline, different settlement.
  Kafka (`kafka`, offset-based) and RabbitMQ (`rabbitmq`, AMQP exchanges) close the family.
- `qa-dotnet:db-connection` — the `WaitFor.Async` wait condition and the seeder/probe split reused for
  the consumer side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-dotnet:test-login-tokens` — when running against a cloud test account; the default-credential-chain
  + secrets-from-env discipline.
- `qa-dotnet:test-reports` — attach the received message body / DLQ payload to the Allure result.
- `qa-dotnet:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
