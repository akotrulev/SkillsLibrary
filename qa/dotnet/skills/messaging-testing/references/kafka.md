# Messaging Testing — Apache Kafka (.NET 8 / NUnit)

**Contents:**

- The Kafka model — a LOG, not a queue (read this first)
- Stack
- Local broker for tests — Kafka / Redpanda via Testcontainers
- The test-side reader — KafkaProbe (the "drain" analogue)
- Core pattern 1 — producer-assert (the SUT produced record X)
- Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)
- Offsets, consumer groups & commit semantics
- Keys → partition routing & per-key ordering
- App-level dead-letter topic (DLT) — a convention, not a broker feature
- Receiving a batch / draining
- Anti-patterns
- Examples
- Rules (hard constraints)
- Cross-references

Ported from the **canonical** `java` stack of the `qa/dotnet/skills/messaging-testing/` node (Java leads this node by
judgment — Kafka is JVM-native and `org.apache.kafka:kafka-clients` is its most first-class client; this file
re-expresses the same model in .NET idioms — `Confluent.Kafka`, NUnit, a bounded `Consume` poll loop,
Testcontainers). This is the **third `messaging-testing` sibling** (service-bus → SQS → **Kafka** →
RabbitMQ); it keeps the **same two assertion patterns and the same eventual-consistency condition-wait
discipline** as `service-bus` — only the broker model changes, and Kafka's is the **biggest departure in the family**, so
read the model section before the code. Translate-the-concepts, not redesign — `Confluent.Kafka` mirrors the
same produce / subscribe / poll model.

- **Producer-assert** — the SUT, when exercised, **produced** record X onto a topic.
- **Consumer-assert** — the SUT **consumed** a record and produced an observable **side-effect Y** (a row
  written, an email sent, another record produced).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has no
> synchronous return you can assert on the next line. The record is in flight; the consumer runs on its own
> schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the record
> (or its effect) to appear, with a bounded timeout — **never `Task.Delay` / `Thread.Sleep`**. This is the
> exact lineage of `qa-dotnet:db-connection`'s `WaitForAsync` poll and
> `references/service-bus.md`'s condition-wait. Kafka gives you **`consumer.Consume(TimeSpan)`**
> as the receive-side primitive: it blocks up to a bounded window for a record, then returns it or `null`. A
> **bounded poll loop** (consume until you have the records you expect, or a deadline passes) *is* the
> condition-wait; a fixed sleep is not.

## The Kafka model — a LOG, not a queue (read this first)

Kafka is **not a queue**. It's an append-only, partitioned **commit log**, and that changes every settlement
assumption SQS and Service Bus baked in:

- **Topics + partitions.** A topic is split into **partitions**; each partition is an ordered, immutable log.
  Ordering is guaranteed **only within a partition**, not across a topic.
- **You read from an offset; you do NOT ack/delete per record.** Consuming a record does **not** remove it —
  it stays in the log until the topic's **retention** window expires. There is no per-message ack, no
  visibility timeout, no "complete/abandon". Instead each **consumer group** tracks an **offset** per
  partition: "I've read up to here". `Commit()` persists that position. So the SQS "delete = ack" and Service
  Bus "complete = ack" have **no analogue** — the closest thing is *committing an offset*, and it marks a
  position, it doesn't consume-and-destroy.
- **Consumer groups.** Records are delivered to **each consumer group** independently. Two groups reading the
  same topic each get every record (fan-out is built in — no SNS/topic-subscription wiring needed). Within a
  group, partitions are divided among members (competing consumers, per partition).
- **`AutoOffsetReset.Earliest`** decides where a group with **no committed offset** starts: `Earliest` = the
  beginning of the log, `Latest` = only new records. **Test-side reads use a fresh group id + `Earliest`** so
  they read the whole topic from the start — that's the "drain the queue" analogue, except the log isn't
  drained, just re-read.
- **Keys → partition routing.** A record's **key** is hashed to pick a partition, so all records with the same
  key land on the same partition and keep their relative order. This is the ordering primitive (the rough
  analogue of SQS FIFO's `MessageGroupId`).
- **No broker-native DLQ.** Kafka has **no dead-letter queue**. A "DLT" (dead-letter topic) is an
  **application-level convention**: on a processing failure the consumer's error handler **produces the record
  to a separate `<topic>.DLT` topic**. A `Confluent.Kafka` consumer does this in a `catch` block (the .NET
  analogue of Spring Kafka's `DeadLetterPublishingRecoverer`). This is the sharpest contrast with `service-bus` (broker
  DLQ *sub-queue*) and `sqs` (redrive-policy DLQ *queue*) — same job, **app code** instead of a broker feature.
- **Log compaction** (mention): a compacted topic keeps only the **latest** value per key. Rarely what a test
  asserts on directly; just don't expect every historical record on a compacted topic.

## Stack

- .NET 8, C# (nullable reference types on), NUnit 4.x — **async all the way** for produces and side-effect
  waits (`ProduceAsync`; never `.Result` / `.Wait()`). Note `Consume(TimeSpan)` is **synchronous by design** in
  `Confluent.Kafka` (it wraps the native librdkafka poll) — that's the one place a blocking call is correct,
  bounded by the `TimeSpan` you pass.
- `Confluent.Kafka` (`ProducerBuilder` / `ConsumerBuilder` / `Message<,>` / `ConsumeResult<,>` / `AdminClient`)
- `Testcontainers.Kafka` (`KafkaBuilder` → `KafkaContainer`) — boots a **local broker** and surfaces
  `GetBootstrapAddress()`. A Redpanda image (Kafka-API-compatible,
  ~2× faster start) is a drop-in alternative when you boot a fresh broker per suite.
- The SUT's typed producer/consumer is **constructor-injected** with the bootstrap servers (or an injected
  `IProducer`/`IConsumer`) — never a static client or a bootstrap string read inside a `[Test]`

```
IntegrationTests/
├── Fixtures/
│   └── KafkaFixture.cs       ← boots the Kafka container, creates topics, exposes bootstrap servers, seeder and probe
├── Messaging/
│   ├── KafkaSeeder.cs        ← puts input records on a topic, confirmed by the broker
│   ├── KafkaProbe.cs         ← test-side reader: fresh consumer group at Earliest, bounded read by key, typed results (the "drain" analogue)
│   └── WaitFor.cs            ← bounded condition-wait for consumer side-effects (reused from qa-db-testing)
└── OrderPublishingTests.cs
```

## Local broker for tests — Kafka / Redpanda via Testcontainers

There is no in-memory Kafka. For deterministic local + CI tests, run a **real broker in a container** and point
the clients at `GetBootstrapAddress()`. The cleanest path in .NET is the **`Testcontainers.Kafka`** module
(`confluentinc/cp-kafka`); a Redpanda image is the lighter, faster-starting Kafka-API-compatible alternative.
Reuse the standard Testcontainers fixture discipline: boot once per fixture, pin the image tag (never `latest`), and
**never `Task.Delay` for readiness**, because the module owns the wait strategy. **Create topics up front** with a
known partition count (via `AdminClient`) so partition assertions are deterministic.

```csharp
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using IntegrationTests.Messaging;
using NUnit.Framework;
using Testcontainers.Kafka;

namespace IntegrationTests.Fixtures;

public abstract class KafkaFixture
{
    private KafkaContainer _broker = null!;

    protected string BootstrapServers { get; private set; } = null!;
    protected KafkaSeeder Seeder { get; private set; } = null!;
    protected KafkaProbe Probe { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartBrokerAsync()
    {
        _broker = new KafkaBuilder("confluentinc/cp-kafka:7.6.1").Build();
        await _broker.StartAsync();
        BootstrapServers = _broker.GetBootstrapAddress();
        Seeder = new KafkaSeeder(BootstrapServers);
        Probe = new KafkaProbe(BootstrapServers);

        using IAdminClient admin = new AdminClientBuilder(
            new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        await admin.CreateTopicsAsync(
        [
            new TopicSpecification { Name = "orders",     NumPartitions = 3, ReplicationFactor = 1 },
            new TopicSpecification { Name = "orders.DLT", NumPartitions = 1, ReplicationFactor = 1 },
            new TopicSpecification { Name = "shipments",  NumPartitions = 1, ReplicationFactor = 1 },
        ]);
    }

    [OneTimeTearDown]
    public async Task StopBrokerAsync() => await _broker.DisposeAsync();
}
```

The seeder puts input records on a topic. It awaits `ProduceAsync` with `Acks.All`, so the broker has the record before
the test moves on: that is a confirm, not a sleep.

```csharp
using System.Text.Json;
using Confluent.Kafka;

namespace IntegrationTests.Messaging;

public sealed class KafkaSeeder(string bootstrapServers)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task SendAsync<T>(string topic, string key, T message) =>
        SendRawAsync(topic, key, JsonSerializer.Serialize(message, Json));

    public async Task SendRawAsync(string topic, string key, string value)
    {
        ProducerConfig config = new() { BootstrapServers = bootstrapServers, Acks = Acks.All };
        using IProducer<string, string> producer = new ProducerBuilder<string, string>(config).Build();
        await producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = value });
    }
}
```

> **Cloud / shared test cluster alternative.** If your org runs against a real **test** Kafka cluster instead
> of a container, read `BootstrapServers` and the SASL/SSL credentials **from env, lazily** — never hard-code
> them, never log them (cross-link `qa-dotnet:test-login-tokens` for the secrets-from-env discipline). A
> container is the default for CI determinism; a shared cluster makes tests order-dependent unless each uses a
> **uniquely named topic** and a **fresh consumer group** (because the log isn't drained between tests).

## The test-side reader — `KafkaProbe` (the "drain" analogue)

Because consuming doesn't remove records, the test-side reader subscribes a **fresh consumer group** at
`Earliest` and **consumes until it has the records it expects or a deadline passes**. The bounded loop is the
condition-wait — `Consume(TimeSpan)` long-polls each iteration; no `Task.Delay` anywhere.

- **It reads by key.** The log keeps every earlier test's records, so a test asks for the key it created, never for
  "the first record on the topic".
- **It returns typed values.** Deserializing and header decoding live here, and a payload that does not fit names the
  topic, the field and the body. A test never sees a `ConsumeResult`.
- **`Receive` fails by itself when nothing arrives**, naming the topic, the key and the window. `Count` returns what
  arrived, for "exactly N" and "none".
- **It leaves no trace**: `EnableAutoCommit = false`, and `Close()` makes it leave its group cleanly.

```csharp
using System.Text;
using System.Text.Json;
using Confluent.Kafka;

namespace IntegrationTests.Messaging;

public sealed record ReceivedRecord<T>(string Key, string? EventType, T Value);

public sealed record KeyHistory(IReadOnlyList<string?> EventTypes, int PartitionCount);

public sealed class KafkaProbe(string bootstrapServers)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ReceivedRecord<T> Receive<T>(string topic, string key, TimeSpan timeout)
    {
        ConsumeResult<string, string> record = ReadOne(topic, key, timeout);
        return new ReceivedRecord<T>(record.Message.Key, EventTypeOf(record), Deserialize<T>(record));
    }

    public string ReceiveRaw(string topic, string key, TimeSpan timeout) => ReadOne(topic, key, timeout).Message.Value;

    public int Count(string topic, string key, int max, TimeSpan timeout) => Read(topic, key, max, timeout).Count;

    public KeyHistory History(string topic, string key, int count, TimeSpan timeout)
    {
        List<ConsumeResult<string, string>> records = Read(topic, key, count, timeout);
        return new KeyHistory(
            records.Select(EventTypeOf).ToList(),
            records.Select(record => record.Partition.Value).Distinct().Count());
    }

    private ConsumeResult<string, string> ReadOne(string topic, string key, TimeSpan timeout) =>
        Read(topic, key, count: 1, timeout).SingleOrDefault()
        ?? throw new TimeoutException($"No record with key '{key}' reached '{topic}' within {timeout}.");

    private List<ConsumeResult<string, string>> Read(string topic, string key, int count, TimeSpan timeout)
    {
        ConsumerConfig config = new()
        {
            BootstrapServers = bootstrapServers,
            GroupId = $"probe-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        };
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(topic);

        List<ConsumeResult<string, string>> found = [];
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && found.Count < count)
        {
            ConsumeResult<string, string>? record = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (record?.Message.Key == key) found.Add(record);
        }
        consumer.Close();
        return found;
    }

    private static string? EventTypeOf(ConsumeResult<string, string> record) =>
        record.Message.Headers.TryGetLastBytes("eventType", out byte[] value) ? Encoding.UTF8.GetString(value) : null;

    private static T Deserialize<T>(ConsumeResult<string, string> record)
    {
        string body = record.Message.Value;
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"'{record.Topic}': {e.Path} does not fit {typeof(T).Name}. Body: {body}", e);
        }
    }
}
```

> `Consume(TimeSpan)` blocks up to that window for a record and returns the instant one arrives — it does
> **not** sleep the full duration when records are present. The loop ends as soon as `count` records are in, or
> when the deadline passes. That is the condition-wait; a bare `Task.Delay(5000)` "until the record probably
> arrived" races the broker and is banned.

## Core pattern 1 — producer-assert (the SUT produced record X)

The SUT produces; the test reads with the probe and asserts the record's value and headers. The key is what the probe
looks for: it drives partition routing, so a record under another key is a failed produce, as is no record at all.
`OrderPublisher` is production code, constructor-injected with the bootstrap servers, and the order comes from the
builder of `qa-dotnet:test-data-builder`.

```csharp
public class OrderPublishingTests : KafkaFixture
{
    private OrderPublisher _sut = null!;

    [SetUp]
    public void SetUp() => _sut = new OrderPublisher(BootstrapServers, "orders");

    [Test]
    public async Task Should_PublishOrderPlaced_When_AnOrderIsSubmitted()
    {
        Order order = Orders.Pending().WithTotal(1999).Build();

        await _sut.SubmitAsync(order);

        ReceivedRecord<OrderPlaced> placed = Probe.Receive<OrderPlaced>("orders", order.Id.ToString(), TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(placed.EventType, Is.EqualTo("OrderPlaced"), "eventType header");
            Assert.That(placed.Value.TotalMinor, Is.EqualTo(1999), "total of the placed order");
        });
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer**, already running when the test starts. The test **produces an input record** and waits
for the observable side-effect — eventually consistent, so poll on a condition, never on a clock. Read the effect through
the API that shows it (`_shipments` is a `ShipmentClient`); a database probe goes in its place only for a fact no API
shows, when the project's rule file names the case.

```csharp
[Test]
public async Task Should_PrepareTheShipment_When_TheOrderIsPaid()
{
    Guid orderId = Guid.NewGuid();

    await Seeder.SendAsync("orders", orderId.ToString(), new OrderPaid(orderId));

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

`WaitFor.Async` is the same bounded poll as in `qa-dotnet:db-connection` and `service-bus`/`sqs`, included so the node is
self-contained:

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
> `await Task.Delay(5000)` standing in for "the record probably arrived by now". The difference: the wait condition
> returns the instant the condition holds and *fails* if it never does; a bare sleep races the broker.

## Offsets, consumer groups & commit semantics

The defining Kafka behaviour: **consuming doesn't remove the record; committing an offset only marks your
group's position.** Two things follow for a test:

- A *different* group, or the same group reset to `Earliest`, re-reads the whole log. The probe always uses a
  **fresh group**, so it sees every record regardless of what the SUT's group has committed.
- A consumer that stops after its work but before its commit gets the same record again. Delivery is **at least
  once**, and the rule worth a test is that the business effect still happens once.

```csharp
[Test]
public async Task Should_PrepareOneShipment_When_OrderPaidArrivesTwice()
{
    Guid orderId = Guid.NewGuid();

    await Seeder.SendAsync("orders", orderId.ToString(), new OrderPaid(orderId));
    await Seeder.SendAsync("orders", orderId.ToString(), new OrderPaid(orderId));

    int shipments = Probe.Count("shipments", orderId.ToString(), max: 2, timeout: TimeSpan.FromSeconds(5));
    Assert.That(shipments, Is.EqualTo(1), $"shipments of order {orderId}");
}
```

"No second record" can only be seen by waiting the whole window out, so a passing run takes the full `timeout`: keep it
as short as the consumer's normal delay allows.

When the **SUT consumer** commits manually (`EnableAutoCommit=false` + `Commit(result)` after processing), the
behaviour you assert is the *side-effect* (pattern 2), not the offset — offsets are the consumer's bookkeeping,
the row/record is the contract.

## Keys → partition routing & per-key ordering

A record's **key** is hashed to a partition, so same-key records share a partition and keep their order. The rule it
serves: whoever reads the events of one order sees them in the order they happened.

```csharp
[Test]
public async Task Should_KeepTheSequence_When_OneOrderChangesStatus()
{
    Order order = Orders.Pending().Build();

    await _sut.SubmitAsync(order);
    await _sut.PayAsync(order);
    await _sut.CancelAsync(order);

    KeyHistory history = Probe.History("orders", order.Id.ToString(), count: 3, timeout: TimeSpan.FromSeconds(10));
    Assert.Multiple(() =>
    {
        Assert.That(history.EventTypes, Is.EqualTo(new[] { "OrderPlaced", "OrderPaid", "OrderCancelled" }), "events of the order");
        Assert.That(history.PartitionCount, Is.EqualTo(1), "partitions holding the order's events");
    });
}
```

The partition count is asserted beside the sequence because events spread over several partitions can still arrive in
the right order by luck.

> Records with **different** keys may land on different partitions and arrive **interleaved** — never assert a
> total order across a multi-partition topic. Order is a *per-partition* (per-key) guarantee only.

## App-level dead-letter topic (DLT) — a convention, not a broker feature

Kafka has **no broker DLQ**. When the SUT consumer can't process a record, its **error handler produces the
record to a separate `<topic>.DLT` topic** (a `catch` → `ProduceAsync`, the .NET analogue of Spring Kafka's
`DeadLetterPublishingRecoverer`). The test seeds a poison record and asserts that its original payload lands on the
DLT — exactly the same shape as `service-bus`/`sqs`'s DLQ assertion, but the dead-lettering is **app code**, not the
broker. The payload is not JSON, so the probe's raw read is used.

```csharp
[Test]
public async Task Should_ParkTheRecord_When_ThePayloadIsInvalid()
{
    string key = Guid.NewGuid().ToString();

    await Seeder.SendRawAsync("orders", key, "{ not valid order json }");

    string parked = Probe.ReceiveRaw("orders.DLT", key, TimeSpan.FromSeconds(10));
    Assert.That(parked, Is.EqualTo("{ not valid order json }"), "payload on the DLT");
}
```

> **DLT naming.** The convention is `<topic>.DLT` (Spring Kafka's `DeadLetterPublishingRecoverer` default) or
> `<topic>-dlt` (Spring Kafka `@RetryableTopic` + retry topics). In .NET you pick the destination topic name in
> your error handler — assert on whatever your app produces to. The topic is just another topic you read.

## Receiving a batch / draining

To assert "exactly N records were produced", ask the probe for **one more than you expect**. A read that stops at N
cannot see the N+1th:

```csharp
int produced = Probe.Count("orders", customerId, max: 4, timeout: TimeSpan.FromSeconds(5));
Assert.That(produced, Is.EqualTo(3), $"records of customer {customerId}");
```

(There's no delete step — the records stay in the log; a fresh group re-reads them. Isolation comes from a key the test
created and a **unique topic per fixture**, not from draining.)

## Anti-patterns

- **`await Task.Delay(5000)` before reading / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* the `KafkaProbe` bounded consume loop (`Consume(TimeSpan)`) for the receive
  side, and the `WaitFor.Async` bounded poll for consumer side-effects.
- **A test-side consumer with `AutoOffsetReset.Latest` (or a reused group id).** It starts **after** the
  records the SUT already produced and reads **nothing**, so the assert flakes or fails for the wrong reason.
  *Fix:* a **fresh group id** + **`Earliest`** for every probe read (the `KafkaProbe` does this).
- **Treating an empty consume result as success.** Empty means nothing arrived in the window — a failed
  produce, not a pass. *Fix:* the probe's `Receive` throws, naming the topic, the key and the window; use `Count` only
  where a number is the expectation.
- **Reading "the first record on the topic".** An earlier test's record is still in the log and answers for yours.
  *Fix:* read by the key the test created.
- **Asserting a total order across a multi-partition topic.** Different keys → different partitions → records
  interleave. *Fix:* assert order **within a key/partition** only; pin records to one partition with a shared
  key when order is under test.
- **Expecting a broker DLQ.** Kafka has none — an un-handled poison record just sits in the log and the
  consumer may spin on it. *Fix:* assert the **app-level DLT** topic the consumer's error handler produces to.
- **Sharing one topic across parallel test classes.** Because the log isn't drained, leftovers from another
  class show up in your fresh-group read. *Fix:* a **uniquely named topic per fixture** (or per test), and
  `[Parallelizable(ParallelScope.None)]` on the messaging fixtures unless verified isolated.
- **Forgetting to flush the producer.** A fire-and-forget produce may not have reached the broker before the
  assert. *Fix:* `await ProduceAsync(...)` (or `producer.Flush(timeout)`) — a confirm, not a sleep.
- **Hard-coding `BootstrapServers` / SASL creds in a `[Test]`.** *Fix:* surface bootstrap servers from the
  fixture (container) or env (shared cluster); never log secrets.

## Examples

**End-to-end: a consume → process → produce flow, asserted on the output topic.** The poison case of the same consumer
is the DLT test above.

```csharp
public class FulfilmentConsumerTests : KafkaFixture
{
    [Test]
    public async Task Should_AnnounceTheShipment_When_TheOrderIsPaid()
    {
        Guid orderId = Guid.NewGuid();

        await Seeder.SendAsync("orders", orderId.ToString(), new OrderPaid(orderId));

        ReceivedRecord<ShipmentReady> ready = Probe.Receive<ShipmentReady>("shipments", orderId.ToString(), TimeSpan.FromSeconds(10));
        Assert.That(ready.Value.OrderId, Is.EqualTo(orderId), "order the shipment belongs to");
    }
}
```

Lifecycle for this test:
1. `[OneTimeSetUp]` (in `KafkaFixture`) boots the Kafka container once and creates the topics with a known
   partition count; bootstrap servers, the `KafkaSeeder` and the `KafkaProbe` are surfaced.
2. The test produces an input record (awaiting the produce → flushed); the running SUT consumer subscribes to `orders`
   and produces onto `shipments`.
3. The test reads the output topic with a **fresh-group** probe (the condition-wait), by the order's key: a consumer
   that drops the correlation key fails here.
4. `[OneTimeTearDown]` disposes the container. (No per-test drain — isolation is by unique topic and key, since the
   log isn't consumed-and-destroyed.)

**Test-data builder for record payloads (4+ fields → builder, per the global rules).** `OrderBuilder` carries
`WithTotal(...)`, `WithCustomer(...)` and `Build()`: see `qa-dotnet:test-data-builder`.

```csharp
public static class Orders
{
    public static OrderBuilder Pending() => new OrderBuilder().WithStatus("Pending");
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** The `KafkaProbe` bounded consume loop
  (`Consume(TimeSpan)`) for the receive side; `WaitFor.Async` for consumer side-effects. **No bare
  `Task.Delay` / `Thread.Sleep`** as an assertion wait — `Task.Delay` only as the poll cadence inside the
  bounded wait condition. (`Consume(TimeSpan)` is correctly blocking and bounded — that's the one allowed block.)
- **Every test-side read uses a fresh consumer group + `AutoOffsetReset.Earliest`** so it reads the topic from
  the start (the log isn't drained — `Latest` or a reused group would miss already-produced records).
- The SUT's producer/consumer is **constructor-injected** with the bootstrap servers / client — never a static
  client or a bootstrap string read inside a `[Test]`.
- Assert the **fact**, not the absence: an empty consume result is a *failed* produce, and the probe's `Receive`
  throws on it.
- **Order is a per-partition (per-key) guarantee** — never assert a total order across a multi-partition topic.
- **No broker DLQ** — assert the **app-level DLT** topic (`<topic>.DLT` / `<topic>-dlt`) the consumer's error
  handler produces to.
- **Independent tests:** a **uniquely named topic per fixture** (the log isn't consumed-and-destroyed, so a
  shared topic leaks records); `[Parallelizable(ParallelScope.None)]` on messaging fixtures unless isolated.
- **Flush/confirm produces** (`await ProduceAsync(...)` or `Flush`); **dispose** every producer/consumer
  (`Close()` the consumer to leave the group cleanly).
- Local broker = **Kafka/Redpanda via Testcontainers** (pinned image; topics created in `[OneTimeSetUp]`); a
  shared test cluster reads `BootstrapServers` + SASL creds from **env, lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `qa-java:messaging-testing` — the **canonical** stack, Java 21 / TestNG (`org.apache.kafka:kafka-clients`:
  `KafkaProducer`/`KafkaConsumer`, `consumer.poll(Duration)`, `auto.offset.reset=earliest`, `commitSync`,
  Awaitility for side-effects, `ConfluentKafkaContainer`/`RedpandaContainer`). This file is ported from it.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`kafkajs`: `consumer.subscribe({
  fromBeginning: true })` + `consumer.run({ eachMessage })` collecting into a buffer, `expect.poll`,
  `@testcontainers/kafka`). Note: kafkajs has **no synchronous poll** — a buffer + `expect.poll` is the port
  of this file's bounded consume loop.
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus; **the `kafka`-vs-`service-bus` boundary**: queue + peek-lock settlement + broker DLQ sub-queue vs Kafka log + offsets
  + app-level DLT.
- `references/sqs.md` (`sqs`, the immediately prior sibling) — AWS SQS; **the `kafka`-vs-`sqs` boundary**:
  delete-to-ack + visibility timeout + redrive-policy DLQ vs Kafka commit-offset + re-readable log + app-level
  DLT. Same condition-wait discipline, different broker model.
- `qa-dotnet:db-connection` — the `WaitFor.Async` wait condition and the seeder/probe split reused for
  the consumer side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-dotnet:test-login-tokens` — when running against a shared cloud cluster with SASL/OAuth creds; the
  secrets-from-env discipline.
- `qa-dotnet:test-reports` — attach the consumed record value / DLT payload to the Allure result.
- `qa-dotnet:test-data-builder` — builders/ObjectMother for record payloads with 4+ fields.
