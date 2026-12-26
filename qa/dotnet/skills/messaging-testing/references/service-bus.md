# Messaging Testing — Azure Service Bus (.NET 8 / NUnit) — **canonical stack**

**Contents:**

- Stack
- The Service Bus model — entities, settlement, sub-queues
- Local broker for tests — the Azure Service Bus emulator
- Core pattern 1 — producer-assert (the SUT produced message X)
- Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)
- Peek-lock vs receive-and-delete — message settlement
- Dead-letter-queue assertions
- Topics, subscriptions & filters
- Receiving a batch / draining
- Anti-patterns
- Examples
- Rules (hard constraints)
- Cross-references

This is the **canonical** stack of the `qa/dotnet/skills/messaging-testing/` node, and it **opens the
`messaging-testing` family** (service-bus → SQS → Kafka → RabbitMQ). **.NET leads here by
judgment** (the same "lead where the tool is most authentic" call WireMock and dependency-scan
made): Service Bus is **Azure-native** and the `Azure.Messaging.ServiceBus` SDK is its most first-class
client surface (sender/receiver/processor, sub-queue access, the richest settlement API). The `java`
(`com.azure:azure-messaging-servicebus`) and `typescript` (`@azure/service-bus`) siblings are **ported**
from this file — all three SDKs mirror the same client → sender/receiver model, so this is a true
translate-the-concepts port, not a redesign.

Messaging tests assert one of two things about an **async** flow:

- **Producer-assert** — the SUT, when exercised, **produced** message X onto a queue or topic.
- **Consumer-assert** — the SUT **consumed** a message and produced an observable **side-effect Y** (a row
  written, an email sent, another message published).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has
> no synchronous return you can assert on the next line. The message is in flight; the consumer runs on its
> own schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the
> message (or its effect) to appear, with a bounded timeout — **never `Task.Delay` / `Thread.Sleep`**. This
> is the exact lineage of `qa-dotnet:db-connection`'s `WaitForAsync` wait condition. Service Bus gives you a *better*
> primitive than polling for the receive side: `ReceiveMessageAsync(maxWaitTime)` **long-polls** — it
> blocks up to a bounded window for a message to arrive, then returns it or `null`. That bounded wait *is*
> the condition-wait; a fixed sleep is not.

## Stack

- .NET 8, C# (nullable reference types on), NUnit 4.x — **async all the way** (`ReceiveMessageAsync`,
  `SendMessageAsync`, `CompleteMessageAsync`; never `.Result` / `.Wait()`)
- `Azure.Messaging.ServiceBus` (the data-plane SDK — client / sender / receiver / processor)
- `Azure.Messaging.ServiceBus.Administration` (`ServiceBusAdministrationClient`) only when a test must
  **create/clear entities** the emulator config didn't pre-declare (most tests don't — entities are declared
  in the emulator `Config.json`)
- `Testcontainers.ServiceBus` (`ServiceBusBuilder`) — boots the **Azure Service Bus emulator** plus its
  required **SQL Edge** sidecar and surfaces a ready connection string
- The SUT's typed publisher/consumer is **constructor-injected** with the connection string (or an injected
  `ServiceBusClient`) — never a static connection string read inside a `[Test]`

```
IntegrationTests/
├── Fixtures/
│   └── ServiceBusFixture.cs        ← boots the emulator (+SQL Edge), exposes the connection string
├── Messaging/
│   ├── ServiceBusSeeder.cs         ← sends the input message of a consumer test
│   ├── ServiceBusProbe.cs          ← test-side reader: bounded receive, typed messages, DLQ
│   └── WaitFor.cs                  ← bounded condition-wait for consumer side-effects
├── Config.json                     ← declares the namespace + queues/topics the tests use
└── OrderPublishingTests.cs
```

## The Service Bus model — entities, settlement, sub-queues

- **Queue** — one log, competing consumers. Send with a **sender**, receive with a **receiver**.
- **Topic + subscription** — publish once to the topic; each **subscription** gets its own copy (filtered).
  You receive from a `CreateReceiver(topicName, subscriptionName)`.
- **Dead-letter queue (DLQ)** — every queue and subscription has a system **sub-queue** where messages that
  can't be processed (explicit dead-letter, max-delivery-count exceeded, TTL expiry) land. Reach it with
  `SubQueue.DeadLetter`.
- **Receive modes** (the settlement contract):
  - **Peek-lock** (`ServiceBusReceiveMode.PeekLock`, the **default**) — the broker hands you the message
    under an **exclusive lock** and waits for you to **settle** it: `CompleteMessageAsync` (done, remove),
    `AbandonMessageAsync` (release the lock, redeliver), `DeadLetterMessageAsync` (move to DLQ),
    `DeferMessageAsync` (set aside). If you do nothing, the lock expires and it redelivers. This is what
    production code uses and what DLQ assertions depend on.
  - **Receive-and-delete** (`ServiceBusReceiveMode.ReceiveAndDelete`) — the broker deletes on delivery; no
    settlement, no redelivery, no DLQ. **Convenient for test-side draining/assertion** (you just want to
    read what's there), but never for code that must not lose a message on a crash.

## Local broker for tests — the Azure Service Bus emulator

There is no in-memory Service Bus. For deterministic local + CI tests, run the **Azure Service Bus
emulator** (`mcr.microsoft.com/azure-messaging/servicebus-emulator`), which **depends on a SQL Edge**
container (`mcr.microsoft.com/azure-sql-edge`) for its store. The emulator reads a **`Config.json`** that
declares the namespace, queues, topics and subscriptions up front (limits: **1 namespace, 50
queues/topics**). The connection string carries `UseDevelopmentEmulator=true`.

The cleanest path in .NET is the **`Testcontainers.ServiceBus`** module — it wires the emulator + SQL Edge
sidecar together, waits for readiness, and hands you a connection string. Reuse the fixture-base discipline: boot once
per fixture, pin the image tag (never `latest`), and **never `Task.Delay` for readiness**, because the
module owns the wait strategy. `WithAcceptLicenseAgreement(true)` sets `ACCEPT_EULA=Y`, which the emulator requires.
The connection string is surfaced to the tests, never logged.

```csharp
using NUnit.Framework;
using Testcontainers.ServiceBus;

namespace IntegrationTests.Fixtures;

public abstract class ServiceBusFixture
{
    private ServiceBusContainer _broker = null!;

    protected string ConnectionString { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartBrokerAsync()
    {
        _broker = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:1.1.2")
            .WithAcceptLicenseAgreement(true)
            .Build();

        await _broker.StartAsync();
        ConnectionString = _broker.GetConnectionString();
    }

    [OneTimeTearDown]
    public async Task StopBrokerAsync() => await _broker.DisposeAsync();
}
```

`Config.json` (mounted by the module / `WithResourceMapping`) declares the entities the tests use:

```json
{
  "UserConfig": {
    "Namespaces": [{
      "Name": "sbemulatorns",
      "Queues": [
        { "Name": "orders", "Properties": { "MaxDeliveryCount": 5, "DeadLetteringOnMessageExpiration": true } },
        { "Name": "shipments", "Properties": { "MaxDeliveryCount": 5 } }
      ],
      "Topics": [{
        "Name": "order-events",
        "Subscriptions": [
          { "Name": "fulfilment", "Properties": { "MaxDeliveryCount": 5 } },
          { "Name": "audit",      "Properties": { "MaxDeliveryCount": 5 } }
        ]
      }]
    }]
  }
}
```

> **Cloud test namespace alternative.** If your org runs against a real **test** Service Bus namespace
> instead of the emulator, read the connection string (or an Azure AD token via
> `DefaultAzureCredential` + the namespace FQDN) **from env, lazily** — never hard-code it, never log it
> (cross-link `qa-dotnet:test-login-tokens` for the token-acquisition discipline). The emulator is the
> default for CI determinism; a shared cloud namespace makes tests order-dependent unless each uses a
> unique queue/subscription.

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT publishes; the test **reads the queue with a bounded receive** and asserts the message body and
properties. `ReceiveMessageAsync(maxWaitTime)` long-polls — it *is* the condition-wait; a `null` return
means "nothing arrived within the window", a failed produce.

The test-side reader wraps that call:

- **Receive-and-delete.** The test only wants to see what was produced, so there is nothing to settle.
- **It returns typed messages.** Deserializing lives here, and a payload that does not fit names the entity, the field
  and the body. A test never sees a `ServiceBusReceivedMessage`.
- **`Receive` fails by itself when nothing arrives**, naming the entity and the window. `Count` returns what arrived,
  for "exactly N" and "none".

```csharp
using System.Text.Json;
using Azure.Messaging.ServiceBus;

namespace IntegrationTests.Messaging;

public sealed record ReceivedMessage<T>(T Body, string? Subject, string? CorrelationId);

public sealed class ServiceBusProbe(ServiceBusClient client)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly ServiceBusReceiverOptions ReadAndDelete = new()
    {
        ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete,
    };

    private static readonly ServiceBusReceiverOptions ReadAndDeleteDeadLetters = new()
    {
        ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete,
        SubQueue = SubQueue.DeadLetter,
    };

    public async Task<ReceivedMessage<T>> ReceiveAsync<T>(string queue, TimeSpan timeout)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(queue, ReadAndDelete);
        return await ReadAsync<T>(receiver, timeout);
    }

    public async Task<ReceivedMessage<T>> ReceiveAsync<T>(string topic, string subscription, TimeSpan timeout)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(topic, subscription, ReadAndDelete);
        return await ReadAsync<T>(receiver, timeout);
    }

    public async Task<string> ReceiveDeadLetterReasonAsync(string queue, TimeSpan timeout)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(queue, ReadAndDeleteDeadLetters);
        return (await ReadOneAsync(receiver, timeout)).DeadLetterReason;
    }

    public async Task<int> CountAsync(string queue, TimeSpan quietFor)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(queue, ReadAndDelete);
        int count = 0;
        while (await receiver.ReceiveMessageAsync(quietFor) is not null) count++;
        return count;
    }

    public Task DrainAsync(string queue) => CountAsync(queue, TimeSpan.FromMilliseconds(500));

    private static async Task<ReceivedMessage<T>> ReadAsync<T>(ServiceBusReceiver receiver, TimeSpan timeout)
    {
        ServiceBusReceivedMessage message = await ReadOneAsync(receiver, timeout);
        return new ReceivedMessage<T>(Deserialize<T>(receiver.EntityPath, message), message.Subject, message.CorrelationId);
    }

    private static async Task<ServiceBusReceivedMessage> ReadOneAsync(ServiceBusReceiver receiver, TimeSpan timeout) =>
        await receiver.ReceiveMessageAsync(timeout)
        ?? throw new TimeoutException($"No message reached '{receiver.EntityPath}' within {timeout}.");

    private static T Deserialize<T>(string entity, ServiceBusReceivedMessage message)
    {
        string body = message.Body.ToString();
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"'{entity}': {e.Path} does not fit {typeof(T).Name}. Body: {body}", e);
        }
    }
}
```

`OrderPublisher` is production code, constructor-injected with the client, and the order comes from the builder of
`qa-dotnet:test-data-builder`:

```csharp
public class OrderPublishingTests : ServiceBusFixture
{
    private ServiceBusClient _client = null!;
    private ServiceBusProbe _probe = null!;
    private OrderPublisher _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        _client = new ServiceBusClient(ConnectionString);
        _probe = new ServiceBusProbe(_client);
        _sut = new OrderPublisher(_client);
        await _probe.DrainAsync("orders");
    }

    [TearDown]
    public async Task TearDown() => await _client.DisposeAsync();

    [Test]
    public async Task Should_PublishOrderPlaced_When_AnOrderIsSubmitted()
    {
        Order order = Orders.Pending().WithTotal(1999).Build();

        await _sut.SubmitAsync(order);

        ReceivedMessage<OrderPlaced> placed = await _probe.ReceiveAsync<OrderPlaced>("orders", TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(placed.Subject, Is.EqualTo("OrderPlaced"), "subject");
            Assert.That(placed.CorrelationId, Is.EqualTo(order.Id.ToString()), "correlation id");
            Assert.That(placed.Body.TotalMinor, Is.EqualTo(1999), "total of the placed order");
        });
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** (built on `ServiceBusProcessor`), already running when the test starts. The test **seeds
a message** onto the queue the consumer listens to and waits for the observable side-effect — eventually consistent, so
poll on a condition, never on a clock. The seeder sends the input:

```csharp
using System.Text.Json;
using Azure.Messaging.ServiceBus;

namespace IntegrationTests.Messaging;

public sealed class ServiceBusSeeder(ServiceBusClient client)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task SendAsync<T>(string queue, T message, string correlationId) =>
        SendRawAsync(queue, typeof(T).Name, JsonSerializer.Serialize(message, Json), correlationId);

    public async Task SendRawAsync(string queue, string subject, string body, string correlationId)
    {
        await using ServiceBusSender sender = client.CreateSender(queue);
        await sender.SendMessageAsync(new ServiceBusMessage(body)
        {
            Subject = subject,
            ContentType = "application/json",
            CorrelationId = correlationId,
        });
    }
}
```

Read the effect through the API that shows it (`_shipments` is a `ShipmentClient`); a database probe goes in its place
only for a fact no API shows, when the project's rule file names the case.

```csharp
[Test]
public async Task Should_PrepareTheShipment_When_TheOrderIsPaid()
{
    Guid orderId = Guid.NewGuid();

    await _seeder.SendAsync("orders", new OrderPaid(orderId), correlationId: orderId.ToString());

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

The `WaitFor.Async` wait condition is the same bounded poll as `qa-dotnet:db-connection` — included here so the
node is self-contained:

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

## Peek-lock vs receive-and-delete — message settlement

When the **SUT is the consumer** and you're testing its settlement behaviour, the consumer runs in
**peek-lock** (production default) and explicitly settles. When the **test** drains a queue just to assert
what's there, **receive-and-delete** is simpler (no lock to manage). Pick by role:

| Side | Mode | Why |
|------|------|-----|
| Test asserting *what was produced* (drain + read) | `ReceiveAndDelete` | No settlement bookkeeping; you only want to see the message |
| Test exercising the *consumer's* settlement logic | `PeekLock` | Lets you assert Complete vs Abandon vs DeadLetter and redelivery |

A consumer's explicit settlement. A receiver with no options is in peek-lock; completing removes the message, and
dead-lettering moves it to the DLQ with a reason:

```csharp
await using ServiceBusReceiver receiver = client.CreateReceiver("orders");
ServiceBusReceivedMessage message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(10));

if (CanProcess(message))
    await receiver.CompleteMessageAsync(message);
else
    await receiver.DeadLetterMessageAsync(message,
        deadLetterReason: "ValidationFailed",
        deadLetterErrorDescription: "missing customerId");
```

## Dead-letter-queue assertions

A common, high-value assertion: **a message that failed processing landed in the DLQ** (either the consumer
explicitly dead-lettered it, or it exceeded `MaxDeliveryCount`). The probe receives from the **DLQ sub-queue**
(`SubQueue.DeadLetter`) with the same bounded long-poll. The reason the consumer documented is the expected value:

```csharp
[Test]
public async Task Should_ParkTheMessageAsInvalid_When_ThePayloadIsNotAnOrder()
{
    await _seeder.SendRawAsync("orders", "OrderPaid", "{ not valid order json }", correlationId: Guid.NewGuid().ToString());

    string reason = await _probe.ReceiveDeadLetterReasonAsync("orders", TimeSpan.FromSeconds(10));
    Assert.That(reason, Is.EqualTo("ValidationFailed"), "dead-letter reason");
}
```

For a **topic subscription's** DLQ, the sub-queue hangs off the subscription:
`client.CreateReceiver("order-events", "fulfilment", new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter })`.

## Topics, subscriptions & filters

Publish to a **topic**; assert each **subscription** received its own copy. Subscription **filters**
(SQL filters on properties, or correlation filters) mean not every subscription gets every message — assert
the routing, not just the publish. A SQL filter such as `region = 'EU'` matches `ApplicationProperties["region"]`, which
the publisher stamps. `_events` is production code that publishes to `order-events`.

```csharp
[Test]
public async Task Should_ReachEverySubscriber_When_AnOrderIsPlaced()
{
    Order order = Orders.Pending().Build();

    await _events.PublishPlacedAsync(order);

    ReceivedMessage<OrderPlaced> toFulfilment = await _probe.ReceiveAsync<OrderPlaced>("order-events", "fulfilment", TimeSpan.FromSeconds(10));
    ReceivedMessage<OrderPlaced> toAudit = await _probe.ReceiveAsync<OrderPlaced>("order-events", "audit", TimeSpan.FromSeconds(10));
    Assert.Multiple(() =>
    {
        Assert.That(toFulfilment.Body.OrderId, Is.EqualTo(order.Id), "order sent to fulfilment");
        Assert.That(toAudit.Body.OrderId, Is.EqualTo(order.Id), "order sent to audit");
    });
}
```

## Receiving a batch / draining

To assert "exactly N messages were produced", read until the queue has been quiet for a bounded time, then compare the
count. Do not count one `ReceiveMessagesAsync(maxMessages, maxWaitTime)` call: it may return fewer messages than the
queue holds.

```csharp
int produced = await _probe.CountAsync("orders", quietFor: TimeSpan.FromSeconds(2));
Assert.That(produced, Is.EqualTo(3), "messages on 'orders'");
```

## Anti-patterns

- **`await Task.Delay(5000)` before receiving / before asserting the side-effect.** Races the broker and
  the consumer; slow and flaky. *Fix:* `ReceiveMessageAsync(maxWaitTime)` for the receive side (it long-polls),
  and the `WaitFor.Async` bounded poll for consumer side-effects. The wait returns the instant the condition
  holds and *fails* if it never does.
- **Asserting on a peek-locked message but never settling it.** The lock expires, the message redelivers,
  and the next test sees a "phantom" message. *Fix:* `CompleteMessageAsync` (or dead-letter) every message
  you peek-lock, or drain with `ReceiveAndDelete` when you only need to read.
- **Sharing one queue across parallel test classes.** Competing receivers steal each other's messages;
  asserts go non-deterministic. *Fix:* a unique queue/subscription per fixture (or
  `[Parallelizable(ParallelScope.None)]` on the messaging fixtures), and drain leftovers in `[SetUp]`.
- **Not draining residual messages between tests.** A message left from a prior test makes the next
  `ReceiveMessageAsync` return the wrong one. *Fix:* drain-to-empty in `[SetUp]` (receive-and-delete in a
  loop until `null`), or use a fresh queue per test.
- **Reading the connection string inside a `[Test]` / hard-coding it.** *Fix:* surface it from the fixture
  (emulator) or env (cloud test namespace), inject it; never log it.
- **Treating `ReceiveMessageAsync` returning `null` as success.** `null` means nothing arrived in the
  window — that's a failed produce, not a pass. *Fix:* the probe's `Receive` throws, naming the entity and the
  window; use `CountAsync` only where a number is the expectation.
- **Using `ReceiveAndDelete` to test the consumer's settlement logic.** You can't assert Complete vs
  Abandon vs DeadLetter if the broker already deleted it. *Fix:* peek-lock when settlement is under test.

## Examples

**End-to-end: a consume → process → republish flow, asserted on the side-message.** The poison case of the same
consumer is the DLQ test above.

```csharp
public class FulfilmentConsumerTests : ServiceBusFixture
{
    private ServiceBusClient _client = null!;
    private ServiceBusSeeder _seeder = null!;
    private ServiceBusProbe _probe = null!;

    [SetUp]
    public async Task SetUp()
    {
        _client = new ServiceBusClient(ConnectionString);
        _seeder = new ServiceBusSeeder(_client);
        _probe = new ServiceBusProbe(_client);
        await _probe.DrainAsync("orders");
        await _probe.DrainAsync("shipments");
    }

    [TearDown]
    public async Task TearDown() => await _client.DisposeAsync();

    [Test]
    public async Task Should_AnnounceTheShipment_When_TheOrderIsPaid()
    {
        Guid orderId = Guid.NewGuid();

        await _seeder.SendAsync("orders", new OrderPaid(orderId), correlationId: orderId.ToString());

        ReceivedMessage<ShipmentReady> ready = await _probe.ReceiveAsync<ShipmentReady>("shipments", TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(ready.Body.OrderId, Is.EqualTo(orderId), "order the shipment belongs to");
            Assert.That(ready.CorrelationId, Is.EqualTo(orderId.ToString()), "correlation id");
        });
    }
}
```

Lifecycle for this test:
1. `[OneTimeSetUp]` (in `ServiceBusFixture`) boots the emulator + SQL Edge once; the connection string is
   surfaced. Entities come from `Config.json`.
2. `[SetUp]` drains the queues so the test starts from empty — tests stay independent and order-free.
3. The test seeds an input message; the running SUT consumer processes `orders` and republishes onto `shipments`; the
   probe **long-polls** the output queue (the condition-wait) and the test asserts correlation was preserved.
4. `[TearDown]` disposes the client; `[OneTimeTearDown]` disposes the broker.

**Test-data builder for message payloads (4+ fields → builder, per the global rules).** `OrderBuilder` carries
`WithTotal(...)`, `WithCustomer(...)` and `Build()`: see `qa-dotnet:test-data-builder`.

```csharp
public static class Orders
{
    public static OrderBuilder Pending() => new OrderBuilder().WithStatus("Pending");
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** `ReceiveMessageAsync(maxWaitTime)` for the
  receive side (bounded long-poll); `WaitFor.Async` for consumer side-effects. **No bare `Task.Delay` /
  `Thread.Sleep`** as an assertion wait — `Task.Delay` only as the poll cadence inside the bounded wait condition.
- The SUT's publisher/consumer is **constructor-injected** with the `ServiceBusClient` / connection string —
  never a static client or a connection string read inside a `[Test]`.
- **Settle every peek-locked message** (`Complete` / `Abandon` / `DeadLetter`), or use `ReceiveAndDelete`
  when the test only reads. Never leave a lock to expire and redeliver into the next test.
- **Independent tests:** unique queue/subscription per fixture **or** drain-to-empty in `[SetUp]`; integration
  fixtures `[Parallelizable(ParallelScope.None)]` unless verified isolated.
- Assert the **fact**, not the absence: `ReceiveMessageAsync` returning `null` is a *failed* produce, and the
  probe's `Receive` throws on it.
- **Async all the way** — `await` every Service Bus call; `await using` clients/senders/receivers; never
  `.Result` / `.Wait()`.
- Local broker = the **emulator via Testcontainers** (pinned image + SQL Edge sidecar + `Config.json`); a
  cloud test namespace's connection string/token comes from **env, read lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `qa-java:messaging-testing` — same skill, Java 21 / TestNG (`com.azure:azure-messaging-servicebus`:
  `new ServiceBusClientBuilder().connectionString(...)`, `.receiver().queueName(...).receiveMode(PEEK_LOCK)`,
  `receiveMessages(maxMessages, maxWaitTime)`, `SubQueue.DEAD_LETTER`, Awaitility for side-effects,
  `Testcontainers` Service Bus emulator module). Structure ported, not code.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`@azure/service-bus`:
  `new ServiceBusClient(connStr)`, `createReceiver(queue, { receiveMode, subQueueType: "deadLetter" })`,
  `receiveMessages(maxCount, { maxWaitTimeInMs })`, `expect.poll` for side-effects, Testcontainers emulator).
- `references/sqs.md` (`sqs`, next in family) — AWS SQS/SNS on LocalStack; visibility timeout +
  redrive-policy DLQ — same condition-wait discipline, different broker. Then Kafka (`kafka`, offset-based) and
  RabbitMQ (`rabbitmq`, AMQP exchanges) close the family.
- `qa-dotnet:db-connection` — the `WaitFor.Async` wait condition and the seeder/probe split reused for
  the consumer side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-dotnet:test-login-tokens` — when authing to a cloud test namespace with an Azure AD token
  (`DefaultAzureCredential`) instead of the emulator connection string; secrets-from-env discipline.
- `qa-dotnet:test-reports` — attach the received message body / DLQ reason to the Allure result.
- `qa-dotnet:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
