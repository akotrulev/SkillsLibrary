# Messaging Testing — RabbitMQ / AMQP (.NET 8 / NUnit) — **canonical stack**

**Contents:**

- The RabbitMQ model — exchange → binding → queue, manual ack, DLX (read this first)
- Stack
- Local broker for tests — RabbitMQ via Testcontainers
- The test-side reader — RabbitProbe (the "drain" analogue)
- Core pattern 1 — producer-assert (the SUT produced message X)
- Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)
- Manual ack / nack / reject — message settlement
- Dead-letter-exchange assertions
- Exchanges, routing keys & bindings
- Receiving a batch / draining
- Anti-patterns
- Examples
- Rules (hard constraints)
- Cross-references

This is the **canonical** stack of the `qa/dotnet/skills/messaging-testing/` node, the **fourth and final
`messaging-testing` sibling** (service-bus → SQS → Kafka → **RabbitMQ**) — building it
**closes the family**. RabbitMQ's clients are **first-class across all three stacks** (there is no single
"native" runtime the way Kafka is JVM-native), so the canonical choice was a judgment call: **.NET leads
here** to keep the `messaging-testing` family **.NET-led for three of its four siblings** (`service-bus`/`sqs` also lead
in .NET), and because `RabbitMQ.Client` v7's fully **async** surface (`CreateChannelAsync` /
`BasicPublishAsync` / `BasicAckAsync` / `AsyncEventingBasicConsumer`) maps cleanly onto the global
**async-all-the-way** rule. The `java` (`com.rabbitmq:amqp-client`, with **Spring AMQP** noted for the
listener/DLX convention) and `typescript` (`amqplib`) siblings are **ported** from this file — all three
clients follow the same connection → channel → declare exchange/queue → publish / consume(ack) model, so
this is a true translate-the-concepts port, not a redesign.

This node **ports the service-bus structure** onto RabbitMQ: the **same two assertion patterns** and the
**same eventual-consistency condition-wait discipline**. Of the four siblings, RabbitMQ sits **closest to
`service-bus`/`sqs`** — it's a **queue broker with per-message manual ack** and a **broker-native dead-letter** path
(unlike Kafka's log + offsets + app-level DLT). What's distinctive is the **AMQP routing topology**:
producers publish to an **exchange** with a **routing key**, and **bindings** route the message to queues.

- **Producer-assert** — the SUT, when exercised, **produced** message X (published it to an exchange).
- **Consumer-assert** — the SUT **consumed** a message and produced an observable **side-effect Y** (a row
  written, an email sent, another message published).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has
> no synchronous return you can assert on the next line. The message is in flight; the consumer runs on its
> own schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the
> message (or its effect) to appear, with a bounded timeout — **never `Task.Delay` / `Thread.Sleep`**. This
> is the exact lineage of `qa-dotnet:db-connection`'s `WaitForAsync` wait condition and
> `references/service-bus.md`'s condition-wait. RabbitMQ's pull primitive,
> `BasicGetAsync(queue, autoAck)`, returns a message **or `null` immediately** — so the bounded **poll loop**
> around it (get until a message appears, or a deadline passes) *is* the condition-wait; a fixed sleep is not.

## The RabbitMQ model — exchange → binding → queue, manual ack, DLX (read this first)

RabbitMQ is an **AMQP 0-9-1 queue broker**. Its settlement model is close to Service Bus and SQS —
a queue you **consume-and-settle**, with a **broker-native dead-letter** path — but its **routing topology**
is unique and it's where most test mistakes happen:

- **Producers publish to an *exchange*, never directly to a queue.** A publish carries a **routing key**. The
  exchange uses its **bindings** to decide which queue(s) get a copy:
  - **direct** — deliver to queues whose binding key **equals** the routing key.
  - **topic** — binding keys are patterns (`order.*`, `order.#`); routing keys like `order.eu.placed` match.
  - **fanout** — every bound queue gets a copy; routing key ignored (the SNS-fan-out analogue).
  - **headers** — route on message headers instead of the routing key.
- **Routing happens at publish time.** A message published to an exchange with **no matching bound queue** is
  **dropped** (unless published `mandatory: true`, which returns it). **This is the sharpest contrast with
  Kafka's retained log** — RabbitMQ does **not** keep a message for a queue that didn't exist when it was
  published. **Consequence for tests:** to producer-assert, the test queue **must be declared and bound to the
  exchange *before* the SUT publishes**. (See the `RabbitProbe` and producer-assert pattern below.)
- **Manual ack — the consume-and-settle contract.** Consume with **`autoAck: false`**: the broker delivers the
  message and waits for you to settle it.
  - `BasicAckAsync(deliveryTag)` — processed, remove it (the Service Bus `Complete` / SQS `DeleteMessage`
    analogue).
  - `BasicNackAsync(deliveryTag, requeue: true)` / `BasicRejectAsync(deliveryTag, requeue: true)` — failed,
    **put it back** on the queue → redelivered (the peek-lock `Abandon` / SQS visibility-timeout analogue).
  - `BasicNackAsync(deliveryTag, requeue: false)` / `BasicRejectAsync(deliveryTag, requeue: false)` — failed,
    **don't requeue** → routed to the **dead-letter exchange** if one is configured, else discarded.
  - **Un-acked on channel/connection close → automatically requeued and redelivered** (the lock-expiry
    analogue). So an un-settled message is never silently lost — it comes back.
- **Dead-letter exchange (DLX) — broker-native, like `service-bus`/`sqs`'s DLQ, *unlike* Kafka's app-level DLT.** A queue
  declared with the argument **`x-dead-letter-exchange`** (and optionally `x-dead-letter-routing-key`) sends
  its dead-lettered messages — **rejected/nacked with `requeue: false`**, **TTL-expired**, or
  **max-length-dropped** — to that exchange, which routes them to a **dead-letter queue** you assert on. This
  is broker plumbing, not application code (the contrast to assert against Kafka's `<topic>.DLT`).
- **Prefetch / QoS.** `BasicQosAsync(prefetchCount: n)` caps how many un-acked messages the broker hands a
  consumer at once — back-pressure. Rarely the thing under assertion; declare it where the consumer's
  concurrency matters, and otherwise leave it.

## Stack

- .NET 8, C# (nullable reference types on), NUnit 4.x — **async all the way** (`CreateConnectionAsync`,
  `CreateChannelAsync`, `BasicPublishAsync`, `BasicGetAsync`, `BasicAckAsync`; never `.Result` / `.Wait()`)
- `RabbitMQ.Client` v7 (the AMQP client — `ConnectionFactory` / `IConnection` / `IChannel` /
  `AsyncEventingBasicConsumer`). v7 renamed `IModel` → `IChannel` and made the surface fully async; if you're
  on v6 the methods are the synchronous `IModel.BasicPublish` / `BasicAck` — prefer v7 for the async rule.
- `Testcontainers.RabbitMq` (`RabbitMqBuilder`) — boots a **local RabbitMQ broker** and surfaces an AMQP
  connection string
- The SUT's typed publisher/consumer is **constructor-injected** with the connection string (or an injected
  `IConnection`) — never a static connection string read inside a `[Test]`

```
IntegrationTests/
├── Fixtures/
│   └── RabbitMqFixture.cs          ← boots the broker, declares exchanges/queues/bindings, exposes the connection
├── Messaging/
│   ├── RabbitSeeder.cs             ← publishes the input message of a consumer test
│   ├── RabbitProbe.cs              ← test-side reader: bounded BasicGet poll over a bound test queue, typed messages (the "drain")
│   └── WaitFor.cs                  ← bounded condition-wait for consumer side-effects
└── OrderPublishingTests.cs
```

## Local broker for tests — RabbitMQ via Testcontainers

There is no in-memory RabbitMQ. For deterministic local + CI tests, run a **real broker in a container** and
point the client at its connection string. The `Testcontainers.RabbitMq` module wires it up, waits for
readiness, and hands you the AMQP URI (`amqp://user:password@host:port`) via `GetConnectionString()`. Reuse the fixture
discipline: boot once per fixture, pin the image tag (never `latest`), and **never `Task.Delay` for readiness**, because
the module owns the wait strategy.

**Declare the topology — exchanges, queues, bindings — up front in the fixture**: RabbitMQ auto-declares nothing, and
routing happens at publish time, so the bindings must pre-exist. The consumer's work queue `orders.q` dead-letters what
it rejects or lets expire to `orders.dlx`; `orders.dlq` is the queue you assert on. A fanout exchange ignores the
routing key, so its binding's key is empty.

```csharp
using IntegrationTests.Messaging;
using NUnit.Framework;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace IntegrationTests.Fixtures;

public abstract class RabbitMqFixture
{
    private RabbitMqContainer _broker = null!;

    protected IConnection Connection { get; private set; } = null!;
    protected RabbitSeeder Seeder { get; private set; } = null!;
    protected RabbitProbe Probe { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartBrokerAsync()
    {
        _broker = new RabbitMqBuilder("rabbitmq:3.13-management").Build();
        await _broker.StartAsync();

        ConnectionFactory factory = new() { Uri = new Uri(_broker.GetConnectionString()) };
        Connection = await factory.CreateConnectionAsync();
        Seeder = new RabbitSeeder(Connection);
        Probe = new RabbitProbe(Connection);

        await DeclareTopologyAsync();
    }

    [OneTimeTearDown]
    public async Task StopBrokerAsync()
    {
        await Connection.DisposeAsync();
        await _broker.DisposeAsync();
    }

    private async Task DeclareTopologyAsync()
    {
        await using IChannel channel = await Connection.CreateChannelAsync();

        await channel.ExchangeDeclareAsync("orders", ExchangeType.Topic, durable: false, autoDelete: false);
        await channel.ExchangeDeclareAsync("orders.dlx", ExchangeType.Fanout, durable: false, autoDelete: false);

        Dictionary<string, object?> deadLettering = new() { ["x-dead-letter-exchange"] = "orders.dlx" };
        await channel.QueueDeclareAsync("orders.q", durable: false, exclusive: false, autoDelete: false, arguments: deadLettering);
        await channel.QueueBindAsync("orders.q", "orders", routingKey: "order.#");

        await channel.QueueDeclareAsync("orders.dlq", durable: false, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync("orders.dlq", "orders.dlx", routingKey: "");

        await channel.QueueDeclareAsync("orders.eu.q", durable: false, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync("orders.eu.q", "orders", routingKey: "order.eu.*");
        await channel.QueueDeclareAsync("orders.us.q", durable: false, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync("orders.us.q", "orders", routingKey: "order.us.*");

        await channel.ExchangeDeclareAsync("shipments", ExchangeType.Fanout, durable: false, autoDelete: false);
        await channel.QueueDeclareAsync("shipments.q", durable: false, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync("shipments.q", "shipments", routingKey: "");
    }
}
```

The seeder publishes the input of a consumer test. It goes through the exchange, as production does:

```csharp
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;

namespace IntegrationTests.Messaging;

public sealed class RabbitSeeder(IConnection connection)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task PublishAsync<T>(string exchange, string routingKey, T message, string correlationId) =>
        PublishRawAsync(exchange, routingKey, JsonSerializer.Serialize(message, Json), correlationId);

    public async Task PublishRawAsync(string exchange, string routingKey, string body, string correlationId)
    {
        await using IChannel channel = await connection.CreateChannelAsync();
        BasicProperties properties = new() { ContentType = "application/json", CorrelationId = correlationId };
        await channel.BasicPublishAsync(
            exchange, routingKey, mandatory: false, basicProperties: properties, body: Encoding.UTF8.GetBytes(body));
    }
}
```

> **Cloud / shared test broker alternative.** If your org runs against a real **test** RabbitMQ broker
> instead of a container, read the AMQP URI (and credentials) **from env, lazily** — never hard-code it,
> never log it (cross-link `qa-dotnet:test-login-tokens` for the secrets-from-env discipline). A container is
> the default for CI determinism; a shared broker makes tests order-dependent unless each uses a
> **uniquely named queue** (since a queue retains messages until they're consumed).

## The test-side reader — `RabbitProbe` (the "drain" analogue)

The test reads a queue by **polling `BasicGetAsync` in a bounded loop** until a message appears or a deadline
passes — that loop *is* the condition-wait. `BasicGetAsync` is a single pull (returns a message or
`null` immediately), so the loop, not the call, supplies the wait.

- **It acks what it reads**, so the queue empties cleanly: a probe drains, it does not requeue.
- **It returns typed messages.** Deserializing lives here, and a payload that does not fit names the queue, the field
  and the body. A test never sees a `BasicGetResult`.
- **`Receive` fails by itself when nothing arrives**, naming the queue and the window. `Count` returns what arrived,
  for "exactly N" and "none".

```csharp
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;

namespace IntegrationTests.Messaging;

public sealed record ReceivedMessage<T>(T Body, string? Type, string? CorrelationId);

public sealed class RabbitProbe(IConnection connection)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ReceivedMessage<T>> ReceiveAsync<T>(string queue, TimeSpan timeout)
    {
        BasicGetResult message = await PullOneAsync(queue, timeout);
        return new ReceivedMessage<T>(
            Deserialize<T>(queue, message), message.BasicProperties.Type, message.BasicProperties.CorrelationId);
    }

    public async Task<string> ReceiveRawAsync(string queue, TimeSpan timeout)
    {
        BasicGetResult message = await PullOneAsync(queue, timeout);
        return Encoding.UTF8.GetString(message.Body.Span);
    }

    public async Task<int> CountAsync(string queue, int max, TimeSpan timeout) =>
        (await PullAsync(queue, max, timeout)).Count;

    public async Task PurgeAsync(string queue)
    {
        await using IChannel channel = await connection.CreateChannelAsync();
        await channel.QueuePurgeAsync(queue);
    }

    private async Task<BasicGetResult> PullOneAsync(string queue, TimeSpan timeout) =>
        (await PullAsync(queue, max: 1, timeout)).SingleOrDefault()
        ?? throw new TimeoutException($"No message reached '{queue}' within {timeout}.");

    private async Task<List<BasicGetResult>> PullAsync(string queue, int max, TimeSpan timeout)
    {
        await using IChannel channel = await connection.CreateChannelAsync();
        List<BasicGetResult> pulled = [];
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && pulled.Count < max)
        {
            BasicGetResult? message = await channel.BasicGetAsync(queue, autoAck: false);
            if (message is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100));
                continue;
            }
            await channel.BasicAckAsync(message.DeliveryTag, multiple: false);
            pulled.Add(message);
        }
        return pulled;
    }

    private static T Deserialize<T>(string queue, BasicGetResult message)
    {
        string body = Encoding.UTF8.GetString(message.Body.Span);
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"'{queue}': {e.Path} does not fit {typeof(T).Name}. Body: {body}", e);
        }
    }
}
```

> `Task.Delay` appears **only** as the poll cadence *inside* the bounded loop, between `BasicGet` pulls — never
> as a bare `await Task.Delay(5000)` standing in for "the message probably arrived by now". The loop returns
> the instant a message is there, and `Receive` *fails the test* if the window passes empty; a bare
> sleep races the broker.

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT publishes to the **exchange**; the test reads the **bound queue** and asserts the body and properties.
Because RabbitMQ routes at publish time, the queue must be **declared and bound before the SUT publishes** —
the fixture's `DeclareTopologyAsync` did that. An empty queue means "nothing routed here within the window" —
a failed produce, reported by the probe. `OrderPublisher` is production code, constructor-injected with the connection,
and the order comes from the builder of `qa-dotnet:test-data-builder`.

```csharp
public class OrderPublishingTests : RabbitMqFixture
{
    private OrderPublisher _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        await Probe.PurgeAsync("orders.q");
        _sut = new OrderPublisher(Connection);
    }

    [Test]
    public async Task Should_PublishOrderPlaced_When_AnOrderIsSubmitted()
    {
        Order order = Orders.Pending().WithTotal(1999).Build();

        await _sut.SubmitAsync(order);

        ReceivedMessage<OrderPlaced> placed = await Probe.ReceiveAsync<OrderPlaced>("orders.q", TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(placed.Type, Is.EqualTo("OrderPlaced"), "message type");
            Assert.That(placed.CorrelationId, Is.EqualTo(order.Id.ToString()), "correlation id");
            Assert.That(placed.Body.TotalMinor, Is.EqualTo(1999), "total of the placed order");
        });
    }
}
```

> **Producer-assert with a dedicated probe queue.** If the SUT publishes to an exchange whose only bound queue
> is the *real* consumer's (so reading it would steal the consumer's work), declare an **exclusive,
> auto-delete test queue** bound to the same exchange + routing key in `[SetUp]`, and read *that* — a topic/
> direct exchange delivers a copy to every matching binding, so your probe queue and the real queue each get
> one. (This is the fanout-style "give me my own copy" trick; it only works because the binding pre-exists the
> publish.) An exclusive queue belongs to the connection that declared it, so declare it on the probe's `Connection`.

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** (built on `AsyncEventingBasicConsumer`), already running when the test starts. The test
**publishes an input message** to the exchange the consumer's queue is bound to, and waits for
the observable side-effect — eventually consistent, so poll on a condition, never on a clock. Read the effect through
the API that shows it (`_shipments` is a `ShipmentClient`); a database probe goes in its place only for a fact no API
shows, when the project's rule file names the case.

```csharp
[Test]
public async Task Should_PrepareTheShipment_When_TheOrderIsPaid()
{
    Guid orderId = Guid.NewGuid();

    await Seeder.PublishAsync("orders", "order.paid", new OrderPaid(orderId), correlationId: orderId.ToString());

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

## Manual ack / nack / reject — message settlement

When the **SUT is the consumer** and you're testing its settlement behaviour, the consumer runs with
**`autoAck: false`** and explicitly settles each message. The settlement choice is what later DLX assertions
depend on, so model it the way production does:

| Outcome | Call | Effect |
|---------|------|--------|
| Processed OK | `BasicAckAsync(tag)` | Remove the message (the `Complete` / `DeleteMessage` analogue) |
| Transient failure, retry | `BasicNackAsync(tag, requeue: true)` | Put it back → redelivered (the `Abandon` / visibility-timeout analogue) |
| Permanent failure, dead-letter | `BasicNackAsync(tag, requeue: false)` | Don't requeue → routed to the DLX (or discarded if none) |
| Single-message reject | `BasicRejectAsync(tag, requeue: false)` | Like nack, but exactly one message |

A consumer that acks what it processed and dead-letters what it cannot; `BasicQosAsync` is optional back-pressure:

```csharp
await using IChannel channel = await connection.CreateChannelAsync();
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false);

AsyncEventingBasicConsumer consumer = new(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    if (CanProcess(delivery.Body))
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
    else
        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
};
await channel.BasicConsumeAsync("orders.q", autoAck: false, consumer);
```

> **Un-acked messages come back.** If a consumer reads with `autoAck: false` and the channel closes before it
> acks, the broker **requeues** the message — so a crashed consumer never silently loses work. In tests this
> means: ack (or nack) every message you consume, or you'll see it **redelivered** into the next test. The
> redelivery is also visible: `delivery.Redelivered` is `true` on a second delivery.

## Dead-letter-exchange assertions

A common, high-value assertion: **a message that failed processing landed in the dead-letter queue.** The
work queue was declared with `x-dead-letter-exchange = orders.dlx` (fixture topology), so a
`BasicNackAsync(..., requeue: false)` / `BasicRejectAsync(..., requeue: false)` — or a TTL expiry, or a
max-length drop — routes the message through the DLX to `orders.dlq`. Read **that** queue. The original payload is not
JSON, so the probe's raw read is used:

```csharp
[Test]
public async Task Should_ParkTheMessage_When_ThePayloadIsInvalid()
{
    await Seeder.PublishRawAsync("orders", "order.paid", "{ not valid order json }", correlationId: Guid.NewGuid().ToString());

    string parked = await Probe.ReceiveRawAsync("orders.dlq", TimeSpan.FromSeconds(10));
    Assert.That(parked, Is.EqualTo("{ not valid order json }"), "payload on the dead-letter queue");
}
```

> RabbitMQ adds an `x-death` header (count, reason — `rejected` / `expired` / `maxlen` — original exchange and
> routing key) to a dead-lettered message. Return its reason from the probe and assert on it when you need to prove
> **why** the message was dead-lettered, not just that it landed.

## Exchanges, routing keys & bindings

The AMQP routing model is the distinctive part. Assert the **routing**, not just the publish — that a message
with routing key K reached the queues bound for K, and didn't reach the ones that weren't. Here the publisher derives
the key `order.eu.placed` from the order's region, and the fixture topology binds `orders.eu.q` with
`order.eu.*` and `orders.us.q` with `order.us.*`:

```csharp
[Test]
public async Task Should_ReachOnlyTheEuQueue_When_TheOrderIsFromTheEu()
{
    Order order = Orders.Pending().WithRegion("EU").Build();

    await _sut.SubmitAsync(order);

    ReceivedMessage<OrderPlaced> toEu = await Probe.ReceiveAsync<OrderPlaced>("orders.eu.q", TimeSpan.FromSeconds(10));
    int toUs = await Probe.CountAsync("orders.us.q", max: 1, timeout: TimeSpan.FromSeconds(2));
    Assert.Multiple(() =>
    {
        Assert.That(toEu.Body.OrderId, Is.EqualTo(order.Id), "order on the EU queue");
        Assert.That(toUs, Is.Zero, "messages on the US queue");
    });
}
```

"Nothing arrived" can only be seen by waiting the window out. The broker copies to every matching queue at publish time,
so once the EU copy is there, a short window on the US queue is enough.

A **fanout** exchange (routing key ignored) is the broadcast / SNS-fan-out analogue — every bound queue gets a
copy; assert each one received it. A **direct** exchange routes on an exact routing-key match.

## Receiving a batch / draining

To assert "exactly N messages were produced", ask the probe for **more than you expect**: a read that stops at N cannot
see the N+1th, and the timeout stops it hanging when fewer arrive.

```csharp
int produced = await Probe.CountAsync("orders.q", max: 10, timeout: TimeSpan.FromSeconds(5));
Assert.That(produced, Is.EqualTo(3), "messages on 'orders.q'");
```

## Anti-patterns

- **`await Task.Delay(5000)` before reading / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* the `RabbitProbe` bounded `BasicGetAsync` poll for the receive side, and the
  `WaitFor.Async` bounded poll for consumer side-effects — each returns the instant the condition holds and
  *fails* if it never does.
- **Publishing before the test queue is declared and bound.** RabbitMQ routes at publish time and **drops**
  a message with no matching bound queue — the probe then reads nothing and the assert flakes for the wrong
  reason. *Fix:* declare exchanges/queues/bindings in `[OneTimeSetUp]` (the fixture topology) **before** any
  publish; for a dedicated probe queue, bind it in `[SetUp]`.
- **Consuming with `autoAck: true` when testing settlement.** The broker removes the message on delivery, so
  you can't assert ack-vs-nack-vs-dead-letter or redelivery. *Fix:* `autoAck: false` and settle explicitly.
- **Leaving a consumed message un-acked across tests.** On channel close the broker **requeues** it, and the
  next test sees a "phantom" redelivery. *Fix:* ack (or nack) every message; the `RabbitProbe` acks what it
  drains.
- **Expecting an app-level DLT topic (the Kafka habit).** RabbitMQ dead-lettering is **broker-native** — a
  `x-dead-letter-exchange` queue argument, not application code. *Fix:* declare the DLX + DLQ in the topology
  and assert the **DLQ**; don't look for a `<topic>.DLT`.
- **Treating a `null` `BasicGet` result as success.** `null` means nothing was on the queue in the window —
  that's a failed produce, not a pass. *Fix:* the probe's `Receive` throws, naming the queue and the window; use
  `CountAsync` only where a number is the expectation.
- **Sharing one queue across parallel test classes.** Competing consumers steal each other's messages; asserts
  go non-deterministic. *Fix:* a **uniquely named queue per fixture** (or `[Parallelizable(ParallelScope.None)]`
  on the messaging fixtures), and purge leftovers in `[SetUp]`.
- **Reading the connection string inside a `[Test]` / hard-coding it.** *Fix:* surface it from the fixture
  (container) or env (shared broker), inject it; never log it.

## Examples

**End-to-end: a consume → process → publish flow, asserted on the output queue.** The poison case of the same consumer
is the dead-letter test above. The consumer publishes to the `shipments` exchange, which the fixture binds to `shipments.q`.

```csharp
public class FulfilmentConsumerTests : RabbitMqFixture
{
    [SetUp]
    public async Task SetUp()
    {
        await Probe.PurgeAsync("orders.q");
        await Probe.PurgeAsync("shipments.q");
    }

    [Test]
    public async Task Should_AnnounceTheShipment_When_TheOrderIsPaid()
    {
        Guid orderId = Guid.NewGuid();

        await Seeder.PublishAsync("orders", "order.paid", new OrderPaid(orderId), correlationId: orderId.ToString());

        ReceivedMessage<ShipmentReady> ready = await Probe.ReceiveAsync<ShipmentReady>("shipments.q", TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(ready.Body.OrderId, Is.EqualTo(orderId), "order the shipment belongs to");
            Assert.That(ready.CorrelationId, Is.EqualTo(orderId.ToString()), "correlation id");
        });
    }
}
```

Lifecycle for this test:
1. `[OneTimeSetUp]` (in `RabbitMqFixture`) boots the broker once, opens the connection and declares the
   exchanges/queues/bindings.
2. `[SetUp]` purges the queues so the test starts from empty — tests stay independent
   and order-free.
3. The test publishes an input message; the running SUT consumer publishes onto the output exchange; the probe
   **polls** the output queue (the condition-wait) and the test asserts correlation was preserved.
4. `[OneTimeTearDown]` disposes the connection and the broker.

**Test-data builder for message payloads (4+ fields → builder, per the global rules).** `OrderBuilder` carries
`WithTotal(...)`, `WithRegion(...)`, `WithCustomer(...)` and `Build()`: see `qa-dotnet:test-data-builder`.

```csharp
public static class Orders
{
    public static OrderBuilder Pending() => new OrderBuilder().WithStatus("Pending");
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** The `RabbitProbe` bounded `BasicGetAsync`
  poll for the receive side; `WaitFor.Async` for consumer side-effects. **No bare `Task.Delay` /
  `Thread.Sleep`** as an assertion wait — `Task.Delay` only as the poll cadence inside the bounded wait condition.
- **Declare the topology before publishing.** Exchanges, queues, and bindings in `[OneTimeSetUp]` (or a probe
  queue in `[SetUp]`) — RabbitMQ routes at publish time and drops messages with no matching bound queue.
- The SUT's publisher/consumer is **constructor-injected** with the `IConnection` / connection string —
  never a static connection or a connection string read inside a `[Test]`.
- **Consume with `autoAck: false` and settle every message** (`BasicAck` / `BasicNack` / `BasicReject`).
  Never leave a message un-acked into the next test — it requeues and redelivers.
- **Dead-lettering is broker-native** — declare `x-dead-letter-exchange` + a DLX + a dead-letter queue and
  assert the **DLQ**; don't expect a Kafka-style app-level DLT.
- Assert the **fact**, not the absence: a `null` `BasicGet` result is a *failed* produce, and the probe's
  `Receive` throws on it.
- **Async all the way** — `await` every RabbitMQ call; `await using` connections/channels; never `.Result` /
  `.Wait()`.
- **Independent tests:** a uniquely named queue per fixture **or** a purge in `[SetUp]`; integration
  fixtures `[Parallelizable(ParallelScope.None)]` unless verified isolated.
- Local broker = **RabbitMQ via Testcontainers** (pinned image); a shared test broker's AMQP URI/credentials
  come from **env, read lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `qa-java:messaging-testing` — same skill, Java 21 / TestNG (`com.rabbitmq:amqp-client`:
  `ConnectionFactory().setUri(...)`, `conn.createChannel()`, `exchangeDeclare` / `queueDeclare(..., args)` /
  `queueBind`, `basicPublish`, `basicConsume(queue, false, callback)` + `basicAck`/`basicNack`/`basicReject`,
  `basicGet` polling, Awaitility for side-effects; **Spring AMQP** `RabbitTemplate` + `@RabbitListener` +
  `QueueBuilder.deadLetterExchange(...)` noted for the listener/DLX convention; `RabbitMQContainer`). Structure
  ported, not code.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`amqplib`: `amqp.connect(url)`,
  `conn.createChannel()`, `assertExchange` / `assertQueue(..., { arguments: { 'x-dead-letter-exchange' } })` /
  `bindQueue`, `channel.publish`, `channel.consume(q, cb, { noAck: false })` + `channel.ack`/`nack`/`reject`,
  `channel.get` polling, `expect.poll` for side-effects, `@testcontainers/rabbitmq` `RabbitMQContainer`).
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus; **the `rabbitmq`-vs-`service-bus` parallel**: RabbitMQ's manual ack + broker-native DLX is the **closest** of the three
  siblings to Service Bus's peek-lock + DLQ sub-queue — same consume-and-settle shape, different routing model.
- `references/sqs.md` — AWS SQS; same parallel (delete-to-ack + redrive-policy DLQ ≈
  RabbitMQ's ack + DLX). Same condition-wait discipline, different broker.
- `references/kafka.md` (`kafka`, the immediately prior sibling) — **the `rabbitmq`-vs-`kafka` boundary**:
  Kafka log + offsets + app-level DLT vs RabbitMQ queue + manual ack + broker-native DLX.
- `qa-dotnet:db-connection` — the `WaitFor.Async` wait condition and the seeder/probe split reused for
  the consumer side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-dotnet:test-login-tokens` — when authing to a shared cloud broker with credentials from env; the
  secrets-from-env discipline.
- `qa-dotnet:test-reports` — attach the received message body / DLQ `x-death` reason to the Allure result.
- `qa-dotnet:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
