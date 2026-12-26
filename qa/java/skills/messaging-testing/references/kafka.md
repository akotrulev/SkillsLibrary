# Messaging Testing — Apache Kafka (Java 21 / TestNG) — **canonical stack**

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

This is the **canonical** stack of the `qa/java/skills/messaging-testing/` node, the **third `messaging-testing`
sibling** (service-bus → SQS → **Kafka** → RabbitMQ). **Java leads here by judgment** (the same
"lead where the tool is most authentic" call WireMock and Service Bus made): Kafka is **JVM-native**
and `org.apache.kafka:kafka-clients` is its most first-class, authoritative client — the reference producer/
consumer surface every other client mirrors. The `dotnet` (`Confluent.Kafka`) and `typescript` (`kafkajs`)
siblings are **ported** from this file. All three clients produce / subscribe / poll, so it's a true
translate-the-concepts port — but Kafka's broker model is the **biggest departure in the family**, so read
the model section before the code.

This node **ports the service-bus structure** onto Kafka: the **same two assertion patterns** and the
**same eventual-consistency condition-wait discipline** — only the broker model changes, and it changes a lot.

- **Producer-assert** — the SUT, when exercised, **produced** record X onto a topic.
- **Consumer-assert** — the SUT **consumed** a record and produced an observable **side-effect Y** (a row
  written, an email sent, another record produced).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has no
> synchronous return you can assert on the next line. The record is in flight; the consumer runs on its own
> schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the record
> (or its effect) to appear, with a bounded timeout — **never `Thread.sleep`**. This is the exact lineage of
> `qa-java:db-connection`'s Awaitility usage and `references/service-bus.md`'s condition-wait.
> Kafka gives you **`consumer.poll(Duration)`** as the receive-side primitive: it long-polls up to a bounded
> window for records, then returns them or an empty batch. A **bounded poll loop** (poll until you have the
> records you expect, or a deadline passes) *is* the condition-wait; a fixed sleep is not.

## The Kafka model — a LOG, not a queue (read this first)

Kafka is **not a queue**. It's an append-only, partitioned **commit log**, and that changes every settlement
assumption SQS and Service Bus baked in:

- **Topics + partitions.** A topic is split into **partitions**; each partition is an ordered, immutable log.
  Ordering is guaranteed **only within a partition**, not across a topic.
- **You read from an offset; you do NOT ack/delete per record.** Consuming a record does **not** remove it —
  it stays in the log until the topic's **retention** window expires. There is no per-message ack, no
  visibility timeout, no "complete/abandon". Instead each **consumer group** tracks an **offset** per
  partition: "I've read up to here". `commitSync()` / `commitAsync()` persist that position. So the SQS
  "delete = ack" and Service Bus "complete = ack" have **no analogue** — the closest thing is *committing an
  offset*, and it marks a position, it doesn't consume-and-destroy.
- **Consumer groups.** Records are delivered to **each consumer group** independently. Two groups reading the
  same topic each get every record (fan-out is built in — no SNS/topic-subscription wiring needed). Within a
  group, partitions are divided among members (competing consumers, per partition).
- **`auto.offset.reset=earliest`** decides where a group with **no committed offset** starts: `earliest` =
  the beginning of the log, `latest` = only new records. **Test-side reads use a fresh group id + `earliest`**
  so they read the whole topic from the start — that's the "drain the queue" analogue, except the log isn't
  drained, just re-read.
- **Keys → partition routing.** A record's **key** is hashed to pick a partition, so all records with the same
  key land on the same partition and keep their relative order. This is the ordering primitive (the rough
  analogue of SQS FIFO's `MessageGroupId`).
- **No broker-native DLQ.** Kafka has **no dead-letter queue**. A "DLT" (dead-letter topic) is an
  **application-level convention**: on a processing failure the consumer's error handler **produces the record
  to a separate `<topic>.DLT` topic**. Spring Kafka automates this with `DeadLetterPublishingRecoverer` /
  `@RetryableTopic`; a plain `kafka-clients` consumer does it in a `catch` block. This is the sharpest
  contrast with `service-bus` (broker DLQ *sub-queue*) and `sqs` (redrive-policy DLQ *queue*) — same job, **app code**
  instead of a broker feature.
- **Log compaction** (mention): a compacted topic keeps only the **latest** value per key. Rarely what a test
  asserts on directly; just don't expect every historical record on a compacted topic.

## Stack

- Java 21 + TestNG (`org.testng:testng`, its own `Assert` and `SoftAssert`) + Awaitility
  (`org.awaitility:awaitility`) + Jackson (`com.fasterxml.jackson.core:jackson-databind`)
- `org.apache.kafka:kafka-clients` (`KafkaProducer` / `KafkaConsumer` / `ProducerRecord` / `ConsumerRecords`).
  **Spring Kafka** (`org.springframework.kafka:spring-kafka`) is noted **only** for the DLT/retry convention
  (`DeadLetterPublishingRecoverer` / `@RetryableTopic`) — the assertion code stays on plain `kafka-clients`.
- `org.testcontainers:testcontainers-kafka` (`ConfluentKafkaContainer`) **or** `:testcontainers-redpanda`
  (`RedpandaContainer`) — boots a **local broker** and surfaces `getBootstrapServers()`. On Testcontainers 1.x the
  artifacts are `org.testcontainers:kafka` and `:redpanda`, with the same classes
- The SUT's typed producer/consumer is **constructor-injected** with the bootstrap servers (or an injected
  `KafkaProducer`/`KafkaConsumer`) — never a static client or a bootstrap string read inside an `@Test`

```
src/test/java/.../messaging/
├── KafkaTestBase.java     ← boots the Kafka/Redpanda container, creates topics, exposes bootstrap servers, seeder and probe
├── KafkaSeeder.java       ← puts input records on a topic, confirmed by the broker
├── KafkaProbe.java        ← test-side reader: fresh consumer group at `earliest`, bounded read by key, typed results (the "drain" analogue)
└── OrderPublishingTest.java
```

## Local broker for tests — Kafka / Redpanda via Testcontainers

There is no in-memory Kafka. For deterministic local + CI tests, run a **real broker in a container** and
point the clients at `getBootstrapServers()`. Two good options:

- **`ConfluentKafkaContainer`** (`confluentinc/cp-kafka`) — the mainstream choice,
  a real Kafka broker. (The older `KafkaContainer` class is deprecated in favour of `ConfluentKafkaContainer`
  / the Apache KRaft-native image.)
- **`RedpandaContainer`** — a **Kafka-API-compatible** single binary that
  **starts ~2× faster**; ideal when you boot a fresh broker per suite for isolation. Same `getBootstrapServers()`.

Reuse the standard Testcontainers fixture discipline: boot once per class, pin the image tag (never `latest`), and
**never `Thread.sleep` for readiness**, because the container owns the wait strategy. **Create topics up front**
(auto-create is off in a real broker config) via an `Admin` client, with a known partition count, so partition and
ordering assertions are deterministic. For Redpanda, the field is a
`new RedpandaContainer(DockerImageName.parse("redpandadata/redpanda:v24.1.7"))` and nothing else changes.

```java
import org.apache.kafka.clients.admin.Admin;
import org.apache.kafka.clients.admin.AdminClientConfig;
import org.apache.kafka.clients.admin.NewTopic;
import org.testcontainers.kafka.ConfluentKafkaContainer;
import org.testcontainers.utility.DockerImageName;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;

import java.util.List;
import java.util.Map;
import java.util.concurrent.ExecutionException;

public abstract class KafkaTestBase {
    private final ConfluentKafkaContainer broker =
            new ConfluentKafkaContainer(DockerImageName.parse("confluentinc/cp-kafka:7.6.1"));

    protected String bootstrapServers;
    protected KafkaSeeder seeder;
    protected KafkaProbe probe;

    @BeforeClass(alwaysRun = true)
    public void startBroker() throws Exception {
        broker.start();
        bootstrapServers = broker.getBootstrapServers();
        seeder = new KafkaSeeder(bootstrapServers);
        probe = new KafkaProbe(bootstrapServers);
        createTopics();
    }

    @AfterClass(alwaysRun = true)
    public void stopBroker() {
        broker.stop();
    }

    private void createTopics() throws ExecutionException, InterruptedException {
        try (Admin admin = Admin.create(Map.of(AdminClientConfig.BOOTSTRAP_SERVERS_CONFIG, bootstrapServers))) {
            admin.createTopics(List.of(
                    new NewTopic("orders", 3, (short) 1),
                    new NewTopic("orders.DLT", 1, (short) 1),
                    new NewTopic("shipments", 1, (short) 1))).all().get();
        }
    }
}
```

The seeder puts input records on a topic. With `acks=all` it blocks on the send future, so the broker has the record before
the test moves on, and a refused send fails the test: that is a confirm, not a sleep.

```java
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.producer.KafkaProducer;
import org.apache.kafka.clients.producer.ProducerConfig;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.common.serialization.StringSerializer;

import java.util.Map;
import java.util.concurrent.ExecutionException;

public final class KafkaSeeder {
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final Map<String, Object> config;

    public KafkaSeeder(String bootstrapServers) {
        this.config = Map.of(
                ProducerConfig.BOOTSTRAP_SERVERS_CONFIG, bootstrapServers,
                ProducerConfig.KEY_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
                ProducerConfig.VALUE_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
                ProducerConfig.ACKS_CONFIG, "all");
    }

    public void send(String topic, String key, Object message)
            throws JsonProcessingException, ExecutionException, InterruptedException {
        sendRaw(topic, key, MAPPER.writeValueAsString(message));
    }

    public void sendRaw(String topic, String key, String value) throws ExecutionException, InterruptedException {
        try (KafkaProducer<String, String> producer = new KafkaProducer<>(config)) {
            producer.send(new ProducerRecord<>(topic, key, value)).get();
        }
    }
}
```

> **Cloud / shared test cluster alternative.** If your org runs against a real **test** Kafka cluster instead
> of a container, read `bootstrap.servers` and the SASL/SSL credentials **from env, lazily** — never hard-code
> them, never log them (cross-link `qa-java:test-login-tokens` for the secrets-from-env discipline). A
> container is the default for CI determinism; a shared cluster makes tests order-dependent unless each uses a
> **uniquely named topic** and a **fresh consumer group** (because the log isn't drained between tests).

## The test-side reader — `KafkaProbe` (the "drain" analogue)

Because consuming doesn't remove records, the test-side reader subscribes a **fresh consumer group** at
`earliest` and **polls until it has the records it expects or a deadline passes**. The bounded poll loop is the
condition-wait — `consumer.poll(Duration)` long-polls each iteration; no `Thread.sleep` anywhere.

- **It reads by key.** The log keeps every earlier test's records, so a test asks for the key it created, never for
  "the first record on the topic".
- **It returns typed values.** Deserializing and header decoding live here, and a payload that does not fit names the
  topic, the field and the body. A test never sees a `ConsumerRecord`.
- **`receive` fails by itself when nothing arrives**, naming the topic, the key and the window. `count` returns what
  arrived, for "exactly N" and "none".
- **It leaves no trace:** `enable.auto.commit=false`, and closing the consumer makes it leave its group.

```java
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.common.header.Header;
import org.apache.kafka.common.serialization.StringDeserializer;

import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.UUID;

public final class KafkaProbe {
    private static final Duration POLL = Duration.ofMillis(500);
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final String bootstrapServers;

    public KafkaProbe(String bootstrapServers) {
        this.bootstrapServers = bootstrapServers;
    }

    public <T> ReceivedRecord<T> receive(String topic, String key, Class<T> type, Duration timeout) {
        ConsumerRecord<String, String> record = readOne(topic, key, timeout);
        return new ReceivedRecord<>(eventTypeOf(record), deserialize(record, type));
    }

    public String receiveRaw(String topic, String key, Duration timeout) {
        return readOne(topic, key, timeout).value();
    }

    public int count(String topic, String key, int max, Duration timeout) {
        return read(topic, key, max, timeout).size();
    }

    public KeyHistory history(String topic, String key, int count, Duration timeout) {
        List<ConsumerRecord<String, String>> records = read(topic, key, count, timeout);
        return new KeyHistory(
                records.stream().map(KafkaProbe::eventTypeOf).toList(),
                records.stream().map(ConsumerRecord::partition).distinct().count());
    }

    private ConsumerRecord<String, String> readOne(String topic, String key, Duration timeout) {
        return read(topic, key, 1, timeout).stream().findFirst().orElseThrow(() -> new AssertionError(
                "No record with key '" + key + "' reached '" + topic + "' within " + timeout));
    }

    private List<ConsumerRecord<String, String>> read(String topic, String key, int count, Duration timeout) {
        Map<String, Object> config = Map.of(
                ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, bootstrapServers,
                ConsumerConfig.GROUP_ID_CONFIG, "probe-" + UUID.randomUUID(),
                ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest",
                ConsumerConfig.ENABLE_AUTO_COMMIT_CONFIG, false,
                ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
                ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class);

        List<ConsumerRecord<String, String>> found = new ArrayList<>();
        try (KafkaConsumer<String, String> consumer = new KafkaConsumer<>(config)) {
            consumer.subscribe(List.of(topic));
            Instant deadline = Instant.now().plus(timeout);
            while (Instant.now().isBefore(deadline) && found.size() < count) {
                for (ConsumerRecord<String, String> record : consumer.poll(POLL)) {
                    if (key.equals(record.key())) {
                        found.add(record);
                    }
                }
            }
        }
        return found;
    }

    private static String eventTypeOf(ConsumerRecord<String, String> record) {
        Header header = record.headers().lastHeader("eventType");
        return header == null ? null : new String(header.value(), StandardCharsets.UTF_8);
    }

    private static <T> T deserialize(ConsumerRecord<String, String> record, Class<T> type) {
        try {
            return MAPPER.readValue(record.value(), type);
        } catch (JsonProcessingException e) {
            throw new AssertionError("Record on '" + record.topic() + "' does not match " + type.getSimpleName() + ": "
                    + e.getMessage() + "\nBody: " + record.value(), e);
        }
    }
}
```

```java
public record ReceivedRecord<T>(String eventType, T value) {
}
```

```java
public record KeyHistory(List<String> eventTypes, long partitionCount) {
}
```

> `poll(Duration)` blocks up to that window for records and returns the instant they arrive — it does **not**
> sleep the full duration when records are present. The loop ends as soon as `count` records are in, or when the
> deadline passes. That is the condition-wait; a bare `Thread.sleep(5000)` "until the record probably arrived"
> races the broker and is banned.

## Core pattern 1 — producer-assert (the SUT produced record X)

The SUT produces; the test reads with the probe and asserts the record's value and headers. The key is what the probe
looks for: it drives partition routing, so a record under another key is a failed produce, as is no record at all.
`OrderPublisher` is production code, constructor-injected with the bootstrap servers, and the order comes from the
builder of `qa-java:test-data-builder`.

```java
public class OrderPublishingTest extends KafkaTestBase {
    private OrderPublisher sut;

    @BeforeMethod(alwaysRun = true)
    public void createPublisher() {
        sut = new OrderPublisher(bootstrapServers, "orders");
    }

    @Test
    public void Should_PublishOrderPlaced_When_AnOrderIsSubmitted() {
        Order order = Orders.pending().withTotal(1999).build();

        sut.submit(order);

        ReceivedRecord<OrderPlaced> placed =
                probe.receive("orders", order.id().toString(), OrderPlaced.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(placed.eventType(), "OrderPlaced", "eventType header");
        softly.assertEquals(placed.value().totalMinor(), 1999, "total of the placed order");
        softly.assertAll();
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** (a `@KafkaListener` or a poll loop), already running when the test starts. The test
**produces an input record** and waits for the observable side-effect — eventually consistent, so use **Awaitility** to
poll on a condition, never on a clock. Read the effect through the API that shows it (`shipmentClient` is a
`ShipmentClient`); a database probe goes in its place only for a fact no API shows, when the project's rule file names the
case.

```java
@Test
public void Should_PrepareTheShipment_When_TheOrderIsPaid() throws Exception {
    UUID orderId = UUID.randomUUID();

    seeder.send("orders", orderId.toString(), new OrderPaid(orderId));

    await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200)).untilAsserted(() ->
            Assert.assertEquals(shipmentClient.statusOf(orderId), "Ready", "shipment of order " + orderId));
}
```

> `await()` is `org.awaitility.Awaitility.await`. It returns the instant the assertion holds and fails with the last
> status it saw if it never does, so a shipment that ended as `Failed` says so. A bare `Thread.sleep(5000)` standing in
> for "the record probably arrived by now" races the broker.

## Offsets, consumer groups & commit semantics

The defining Kafka behaviour: **consuming doesn't remove the record; committing an offset only marks your
group's position.** Two things follow for a test:

- A *different* group, or the same group reset to `earliest`, re-reads the whole log. The probe always uses a
  **fresh group**, so it sees every record regardless of what the SUT's group has committed.
- A consumer that stops after its work but before its commit gets the same record again. Delivery is **at least
  once**, and the rule worth a test is that the business effect still happens once.

```java
@Test
public void Should_PrepareOneShipment_When_OrderPaidArrivesTwice() throws Exception {
    UUID orderId = UUID.randomUUID();

    seeder.send("orders", orderId.toString(), new OrderPaid(orderId));
    seeder.send("orders", orderId.toString(), new OrderPaid(orderId));

    int shipments = probe.count("shipments", orderId.toString(), 2, Duration.ofSeconds(5));
    Assert.assertEquals(shipments, 1, "shipments of order " + orderId);
}
```

"No second record" can only be seen by waiting the whole window out, so a passing run takes the full timeout: keep it
as short as the consumer's normal delay allows.

When the **SUT consumer** commits manually (`enable.auto.commit=false` + `commitSync()` after processing), the
behaviour you assert is the *side-effect* (pattern 2), not the offset — offsets are the consumer's
bookkeeping, the row/record is the contract.

## Keys → partition routing & per-key ordering

A record's **key** is hashed to a partition, so same-key records share a partition and keep their order. The rule it
serves: whoever reads the events of one order sees them in the order they happened.

```java
@Test
public void Should_KeepTheSequence_When_OneOrderChangesStatus() {
    Order order = Orders.pending().build();

    sut.submit(order);
    sut.pay(order);
    sut.cancel(order);

    KeyHistory history = probe.history("orders", order.id().toString(), 3, Duration.ofSeconds(10));
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(history.eventTypes(), List.of("OrderPlaced", "OrderPaid", "OrderCancelled"),
            "events of the order: " + history.eventTypes());
    softly.assertEquals(history.partitionCount(), 1, "partitions holding the order's events");
    softly.assertAll();
}
```

The partition count is asserted beside the sequence because events spread over several partitions can still arrive in
the right order by luck.

> Records with **different** keys may land on different partitions and arrive **interleaved** — never assert a
> total order across a multi-partition topic. Order is a *per-partition* (per-key) guarantee only.

## App-level dead-letter topic (DLT) — a convention, not a broker feature

Kafka has **no broker DLQ**. When the SUT consumer can't process a record, its **error handler produces the
record to a separate `<topic>.DLT` topic**: Spring Kafka's `DeadLetterPublishingRecoverer` / `@RetryableTopic`, or a manual
`catch` → `producer.send`. The test seeds a poison record and asserts that its original payload lands on the DLT —
exactly the same shape as `service-bus`/`sqs`'s DLQ assertion, but the dead-lettering is **app code**, not the broker.
The payload is not JSON, so the probe's raw read is used.

```java
@Test
public void Should_ParkTheRecord_When_ThePayloadIsInvalid() throws Exception {
    String key = UUID.randomUUID().toString();

    seeder.sendRaw("orders", key, "{ not valid order json }");

    String parked = probe.receiveRaw("orders.DLT", key, Duration.ofSeconds(10));
    Assert.assertEquals(parked, "{ not valid order json }", "payload on the DLT");
}
```

> **DLT naming.** Since Spring Kafka 3.3 the default is **`<topic>-dlt`** for `DeadLetterPublishingRecoverer` and
> `@RetryableTopic` alike, with retry topics `<topic>-retry-0/1/...`; before 3.3 the recoverer used `<topic>.DLT`.
> Assert on whichever name your app's convention produces — the topic is just another topic you read.

## Receiving a batch / draining

To assert "exactly N records were produced", ask the probe for **one more than you expect**. A read that stops at N
cannot see the N+1th:

```java
int produced = probe.count("orders", customerId, 4, Duration.ofSeconds(5));
Assert.assertEquals(produced, 3, "records of customer " + customerId);
```

(There's no delete step — the records stay in the log; a fresh group re-reads them. Isolation comes from a key the test
created and a **unique topic per fixture**, not from draining.)

## Anti-patterns

- **`Thread.sleep(5000)` before reading / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* the `KafkaProbe` bounded poll loop (`consumer.poll(Duration)`) for the
  receive side, and **Awaitility** for consumer side-effects.
- **A test-side consumer with `auto.offset.reset=latest` (or a reused group id).** It starts **after** the
  records the SUT already produced and reads **nothing**, so the assert flakes or fails for the wrong reason.
  *Fix:* a **fresh group id** + **`earliest`** for every probe read (the `KafkaProbe` does this).
- **Treating an empty poll result as success.** Empty means nothing arrived in the window — a failed produce,
  not a pass. *Fix:* the probe's `receive` fails, naming the topic, the key and the window; use `count` only where a
  number is the expectation.
- **Reading "the first record on the topic".** An earlier test's record is still in the log and answers for yours.
  *Fix:* read by the key the test created.
- **Asserting a total order across a multi-partition topic.** Different keys → different partitions → records
  interleave. *Fix:* assert order **within a key/partition** only; pin records to one partition with a shared
  key when order is under test.
- **Expecting a broker DLQ.** Kafka has none — an un-handled poison record just sits in the log and the
  consumer may spin on it. *Fix:* assert the **app-level DLT** topic the consumer's error handler produces to.
- **Sharing one topic across parallel test classes.** Because the log isn't drained, leftovers from another
  class show up in your fresh-group read. *Fix:* a **uniquely named topic per class** (or per test), and keep
  messaging classes out of the same parallel group unless verified isolated.
- **Forgetting to flush the producer.** A fire-and-forget `send(...)` may not have reached the broker before
  the assert. *Fix:* block on the send future (`.get()`) or `producer.flush()` — a confirm, not a sleep.
- **Hard-coding `bootstrap.servers` / SASL creds in an `@Test`.** *Fix:* surface bootstrap servers from the
  base class (container) or env (shared cluster); never log secrets.

## Examples

**End-to-end: a consume → process → produce flow, asserted on the output topic.** The poison case of the same consumer
is the DLT test above.

```java
public class FulfilmentConsumerTest extends KafkaTestBase {

    @Test
    public void Should_AnnounceTheShipment_When_TheOrderIsPaid() throws Exception {
        UUID orderId = UUID.randomUUID();

        seeder.send("orders", orderId.toString(), new OrderPaid(orderId));

        ReceivedRecord<ShipmentReady> ready =
                probe.receive("shipments", orderId.toString(), ShipmentReady.class, Duration.ofSeconds(10));
        Assert.assertEquals(ready.value().orderId(), orderId, "order the shipment belongs to");
    }
}
```

Lifecycle for this test:
1. `@BeforeClass` (in `KafkaTestBase`) boots the Kafka/Redpanda container once and creates the topics with a
   known partition count; bootstrap servers, the `KafkaSeeder` and the `KafkaProbe` are surfaced.
2. The test produces an input record (blocking on the send → flushed); the running SUT consumer subscribes to `orders`
   and produces onto `shipments`.
3. The test reads the output topic with a **fresh-group** probe (the condition-wait), by the order's key: a consumer
   that drops the correlation key fails here.
4. `@AfterClass` stops the container. (No per-test drain — isolation is by unique topic and key, since the log isn't
   consumed-and-destroyed.)

**Test-data builder for record payloads (4+ fields → builder, per the global rules).** `Order.Builder` carries
`withTotal(...)`, `withCustomer(...)` and `build()`: see `qa-java:test-data-builder`.

```java
public final class Orders {
    public static Order.Builder pending() {
        return new Order.Builder().status("Pending");
    }
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** The `KafkaProbe` bounded poll loop
  (`consumer.poll(Duration)`) for the receive side; **Awaitility** for consumer side-effects. **No
  `Thread.sleep`** as an assertion wait.
- **Every test-side read uses a fresh consumer group + `auto.offset.reset=earliest`** so it reads the topic
  from the start (the log isn't drained — `latest` or a reused group would miss already-produced records).
- The SUT's producer/consumer is **constructor-injected** with the bootstrap servers / client — never a static
  client or a bootstrap string read inside an `@Test`.
- Assert the **fact**, not the absence: an empty poll result is a *failed* produce, and the probe's `receive` fails on
  it.
- **Order is a per-partition (per-key) guarantee** — never assert a total order across a multi-partition topic.
- **No broker DLQ** — assert the **app-level DLT** topic (`<topic>.DLT` / `<topic>-dlt`) the consumer's error
  handler produces to.
- **Independent tests:** a **uniquely named topic per class** (the log isn't consumed-and-destroyed, so a
  shared topic leaks records); keep messaging classes out of the same parallel group unless verified isolated.
- **Flush/confirm produces** (`send(...).get()` or `flush()`); **close** every producer/consumer.
- Local broker = **Kafka/Redpanda via Testcontainers** (pinned image; topics created in `@BeforeClass`); a
  shared test cluster reads `bootstrap.servers` + SASL creds from **env, lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one behaviour per test, asserted with TestNG's `Assert` or a
  `SoftAssert`; builders for 4+-field payloads; structured logging (SLF4J message templates); no secrets in code.

## Cross-references

- `qa-dotnet:messaging-testing` — same skill, .NET 8 / NUnit (`Confluent.Kafka`:
  `ProducerBuilder`/`ConsumerBuilder`, `consumer.Consume(TimeSpan)` poll, `AutoOffsetReset.Earliest`,
  `EnableAutoCommit=false` + `Commit()`, `WaitFor.Async` for side-effects, `Testcontainers.Kafka`
  `KafkaContainer`). Structure ported, not code.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`kafkajs`: `consumer.subscribe({
  fromBeginning: true })` + `consumer.run({ eachMessage })` collecting into a buffer, `expect.poll` for the
  buffer and for side-effects, `@testcontainers/kafka` `KafkaContainer`). Note: kafkajs has **no synchronous
  `poll()`** — the buffer + `expect.poll` is the port of this file's bounded poll loop.
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus; **the `kafka`-vs-`service-bus` boundary**: queue + peek-lock settlement + broker DLQ sub-queue vs Kafka log + offsets
  + app-level DLT.
- `references/sqs.md` (`sqs`, the immediately prior sibling) — AWS SQS; **the `kafka`-vs-`sqs` boundary**:
  delete-to-ack + visibility timeout + redrive-policy DLQ vs Kafka commit-offset + re-readable log + app-level
  DLT. Same condition-wait discipline, different broker model.
- `qa-java:db-connection` — the Awaitility poll and seeder/probe split reused for the consumer
  side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-java:test-login-tokens` — when running against a shared cloud cluster with SASL/OAuth creds; the
  secrets-from-env discipline.
- `qa-java:test-reports` — attach the consumed record value / DLT payload to the Allure result.
- `qa-java:test-data-builder` — builders/ObjectMother for record payloads with 4+ fields.
