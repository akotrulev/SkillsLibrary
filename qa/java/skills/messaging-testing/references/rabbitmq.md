# Messaging Testing — RabbitMQ / AMQP (Java 21 / TestNG)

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

This is the **Java** sibling of the `qa/java/skills/messaging-testing/` node, the **fourth and final
`messaging-testing` sibling** (service-bus → SQS → Kafka → **RabbitMQ**) — building it
**closes the family**. The **canonical stack is .NET** (`qa-dotnet:messaging-testing`): RabbitMQ's
clients are first-class across all three stacks, so .NET was chosen to keep the family .NET-led for three of
its four siblings. This file is a **direct port** — same section order, same concepts, re-expressed in Java
21 / TestNG idioms with `com.rabbitmq:amqp-client` (and **Spring AMQP** noted for the listener/DLX
convention). Java's RabbitMQ client is itself the canonical/reference client, so the API maps one-to-one.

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
> message (or its effect) to appear, with a bounded timeout — **never `Thread.sleep`**. This is the exact
> lineage of `qa-java:db-connection`'s Awaitility usage and `references/service-bus.md`'s
> condition-wait. RabbitMQ's pull primitive, `channel.basicGet(queue, autoAck)`, returns a `GetResponse`
> **or `null` immediately** — so the bounded **poll** around it (get until a message appears, or a
> deadline passes) *is* the condition-wait; a fixed sleep is not.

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
  **dropped** (unless published `mandatory=true`, which returns it). **This is the sharpest contrast with
  Kafka's retained log** — RabbitMQ does **not** keep a message for a queue that didn't exist when it was
  published. **Consequence for tests:** to producer-assert, the test queue **must be declared and bound to the
  exchange *before* the SUT publishes**. (See the `RabbitProbe` and producer-assert pattern below.)
- **Manual ack — the consume-and-settle contract.** Consume with **`autoAck=false`**: the broker delivers the
  message and waits for you to settle it.
  - `basicAck(deliveryTag, multiple)` — processed, remove it (the Service Bus `complete` / SQS `deleteMessage`
    analogue).
  - `basicNack(deliveryTag, multiple, requeue=true)` / `basicReject(deliveryTag, requeue=true)` — failed,
    **put it back** on the queue → redelivered (the peek-lock `abandon` / SQS visibility-timeout analogue).
  - `basicNack(deliveryTag, multiple, requeue=false)` / `basicReject(deliveryTag, requeue=false)` — failed,
    **don't requeue** → routed to the **dead-letter exchange** if one is configured, else discarded.
  - **Un-acked on channel/connection close → automatically requeued and redelivered** (the lock-expiry
    analogue). So an un-settled message is never silently lost — it comes back.
- **Dead-letter exchange (DLX) — broker-native, like `service-bus`/`sqs`'s DLQ, *unlike* Kafka's app-level DLT.** A queue
  declared with the argument **`x-dead-letter-exchange`** (and optionally `x-dead-letter-routing-key`) sends
  its dead-lettered messages — **rejected/nacked with `requeue=false`**, **TTL-expired**, or
  **max-length-dropped** — to that exchange, which routes them to a **dead-letter queue** you assert on. This
  is broker plumbing, not application code (the contrast to assert against Kafka's `<topic>.DLT`).
- **Prefetch / QoS.** `basicQos(prefetchCount)` caps how many un-acked messages the broker hands a consumer at
  once — back-pressure. Rarely the thing under assertion; declare it where the consumer's concurrency matters,
  and otherwise leave it.

## Stack

- Java 21 + TestNG (`org.testng:testng`, its own `Assert` and `SoftAssert`) + Awaitility
  (`org.awaitility:awaitility`) + Jackson (`com.fasterxml.jackson.core:jackson-databind`)
- `com.rabbitmq:amqp-client` (the AMQP client — `ConnectionFactory` / `Connection` / `Channel` /
  `DeliverCallback`). This is the canonical/reference RabbitMQ client; **Spring AMQP**
  (`org.springframework.amqp:spring-rabbit`) is noted **only** for the listener/DLX convention
  (`RabbitTemplate`, `@RabbitListener`, `QueueBuilder.deadLetterExchange(...)`) — the assertion code stays on
  plain `amqp-client`.
- `org.testcontainers:testcontainers-rabbitmq` (`org.testcontainers.rabbitmq.RabbitMQContainer`) — boots a **local
  RabbitMQ broker** and surfaces `getAmqpUrl()`. On Testcontainers 1.x the artifact is `org.testcontainers:rabbitmq` and
  the class is in `org.testcontainers.containers`
- The SUT's typed publisher/consumer is **constructor-injected** with the AMQP URL (or an injected
  `Connection`) — never a static URL read inside an `@Test`

```
src/test/java/.../messaging/
├── RabbitMqTestBase.java   ← boots the broker, declares exchanges/queues/bindings, exposes the connection, seeder and probe
├── RabbitSeeder.java       ← publishes the input message of a consumer test
├── RabbitProbe.java        ← test-side reader: bounded basicGet poll over a bound test queue, typed messages (the "drain")
└── OrderPublishingTest.java
```

## Local broker for tests — RabbitMQ via Testcontainers

There is no in-memory RabbitMQ. For deterministic local + CI tests, run a **real broker in a container** and
point the client at `getAmqpUrl()`. The `testcontainers-rabbitmq` module wires it up, waits for readiness,
and exposes the AMQP URL (`amqp://user:password@host:port`). Reuse the standard Testcontainers fixture discipline: boot
once per class, pin the image tag (never `latest`), and **never `Thread.sleep` for readiness**, because the container owns
the wait strategy.

**Declare the topology — exchanges, queues, bindings — up front** (RabbitMQ auto-declares nothing, and routing happens at
publish time, so the bindings must pre-exist). The consumer's work queue `orders.q` dead-letters what it rejects or lets
expire to `orders.dlx`; `orders.dlq` is the queue you assert on. A fanout exchange ignores the routing key, so its
binding's key is empty.

```java
import com.rabbitmq.client.BuiltinExchangeType;
import com.rabbitmq.client.Channel;
import com.rabbitmq.client.Connection;
import com.rabbitmq.client.ConnectionFactory;
import org.testcontainers.rabbitmq.RabbitMQContainer;
import org.testcontainers.utility.DockerImageName;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;

import java.io.IOException;
import java.util.Map;
import java.util.concurrent.TimeoutException;

public abstract class RabbitMqTestBase {
    private final RabbitMQContainer broker =
            new RabbitMQContainer(DockerImageName.parse("rabbitmq:3.13-management"));

    protected Connection connection;
    protected RabbitSeeder seeder;
    protected RabbitProbe probe;

    @BeforeClass(alwaysRun = true)
    public void startBroker() throws Exception {
        broker.start();
        ConnectionFactory factory = new ConnectionFactory();
        factory.setUri(broker.getAmqpUrl());
        connection = factory.newConnection();
        seeder = new RabbitSeeder(connection);
        probe = new RabbitProbe(connection);
        declareTopology();
    }

    @AfterClass(alwaysRun = true)
    public void stopBroker() throws IOException {
        if (connection != null) {
            connection.close();
        }
        broker.stop();
    }

    private void declareTopology() throws IOException, TimeoutException {
        try (Channel channel = connection.createChannel()) {
            channel.exchangeDeclare("orders", BuiltinExchangeType.TOPIC, false);
            channel.exchangeDeclare("orders.dlx", BuiltinExchangeType.FANOUT, false);
            channel.exchangeDeclare("shipments", BuiltinExchangeType.FANOUT, false);

            Map<String, Object> deadLettering = Map.of("x-dead-letter-exchange", "orders.dlx");
            channel.queueDeclare("orders.q", false, false, false, deadLettering);
            channel.queueBind("orders.q", "orders", "order.#");
            channel.queueDeclare("orders.dlq", false, false, false, null);
            channel.queueBind("orders.dlq", "orders.dlx", "");

            channel.queueDeclare("orders.eu.q", false, false, false, null);
            channel.queueBind("orders.eu.q", "orders", "order.eu.*");
            channel.queueDeclare("orders.us.q", false, false, false, null);
            channel.queueBind("orders.us.q", "orders", "order.us.*");

            channel.queueDeclare("shipments.q", false, false, false, null);
            channel.queueBind("shipments.q", "shipments", "");
        }
    }
}
```

The seeder publishes the input of a consumer test. It goes through the exchange, as production does:

```java
import com.fasterxml.jackson.databind.ObjectMapper;
import com.rabbitmq.client.AMQP;
import com.rabbitmq.client.Channel;
import com.rabbitmq.client.Connection;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.TimeoutException;

public final class RabbitSeeder {
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final Connection connection;

    public RabbitSeeder(Connection connection) {
        this.connection = connection;
    }

    public void publish(String exchange, String routingKey, Object message, String correlationId)
            throws IOException, TimeoutException {
        publishRaw(exchange, routingKey, MAPPER.writeValueAsString(message), correlationId);
    }

    public void publishRaw(String exchange, String routingKey, String body, String correlationId)
            throws IOException, TimeoutException {
        AMQP.BasicProperties properties = new AMQP.BasicProperties.Builder()
                .contentType("application/json")
                .correlationId(correlationId)
                .build();
        try (Channel channel = connection.createChannel()) {
            channel.basicPublish(exchange, routingKey, properties, body.getBytes(StandardCharsets.UTF_8));
        }
    }
}
```

> **Cloud / shared test broker alternative.** If your org runs against a real **test** RabbitMQ broker instead
> of a container, read the AMQP URI (and credentials) **from env, lazily** — never hard-code it, never log it
> (cross-link `qa-java:test-login-tokens` for the secrets-from-env discipline). A container is the default for
> CI determinism; a shared broker makes tests order-dependent unless each uses a **uniquely named queue**
> (since a queue retains messages until they're consumed).

## The test-side reader — `RabbitProbe` (the "drain" analogue)

The test reads a queue by **polling `basicGet`** until a message appears or a deadline passes — that poll *is* the
condition-wait. `basicGet` is a single synchronous pull (returns a `GetResponse` or `null` immediately), so **Awaitility**
supplies the wait and its cadence.

- **It acks what it reads** (`basicGet` with `autoAck=true`), so the queue empties cleanly: a probe drains, it does not
  requeue.
- **It returns typed messages.** Deserializing lives here, and a payload that does not fit names the queue, the field and
  the body. A test never sees a `GetResponse`.
- **`receive` fails by itself when nothing arrives:** Awaitility's `ConditionTimeoutException` names the queue and the
  window. `messageCount` reads how many messages wait on a queue without taking them, for "exactly N" and "none".

```java
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.rabbitmq.client.Channel;
import com.rabbitmq.client.Connection;
import com.rabbitmq.client.GetResponse;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.Objects;
import java.util.concurrent.TimeoutException;

import static org.awaitility.Awaitility.await;

public final class RabbitProbe {
    private static final Duration POLL_INTERVAL = Duration.ofMillis(100);
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final Connection connection;

    public RabbitProbe(Connection connection) {
        this.connection = connection;
    }

    public <T> ReceivedMessage<T> receive(String queue, Class<T> type, Duration timeout)
            throws IOException, TimeoutException {
        GetResponse message = take(queue, timeout);
        return new ReceivedMessage<>(
                deserialize(queue, bodyOf(message), type), message.getProps().getType(), message.getProps().getCorrelationId());
    }

    public String receiveRaw(String queue, Duration timeout) throws IOException, TimeoutException {
        return bodyOf(take(queue, timeout));
    }

    public long messageCount(String queue) throws IOException, TimeoutException {
        try (Channel channel = connection.createChannel()) {
            return channel.messageCount(queue);
        }
    }

    public void purge(String queue) throws IOException, TimeoutException {
        try (Channel channel = connection.createChannel()) {
            channel.queuePurge(queue);
        }
    }

    private GetResponse take(String queue, Duration timeout) throws IOException, TimeoutException {
        try (Channel channel = connection.createChannel()) {
            return await("a message on '" + queue + "'")
                    .atMost(timeout)
                    .pollDelay(Duration.ZERO)
                    .pollInterval(POLL_INTERVAL)
                    .until(() -> channel.basicGet(queue, true), Objects::nonNull);
        }
    }

    private static String bodyOf(GetResponse message) {
        return new String(message.getBody(), StandardCharsets.UTF_8);
    }

    private static <T> T deserialize(String queue, String body, Class<T> type) {
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new AssertionError("Message on '" + queue + "' does not match " + type.getSimpleName() + ": "
                    + e.getMessage() + "\nBody: " + body, e);
        }
    }
}
```

```java
public record ReceivedMessage<T>(T body, String type, String correlationId) {
}
```

> The poll returns the instant a message is there, and *fails the test* if the window passes empty. A bare
> `Thread.sleep(5000)` standing in for "the message probably arrived by now" races the broker.

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT publishes to the **exchange**; the test reads the **bound queue** and asserts the body and properties.
Because RabbitMQ routes at publish time, the queue must be **declared and bound before the SUT publishes** —
the base class's `declareTopology` did that. An empty queue means "nothing routed here within the window" — a
failed produce, reported by the probe. `OrderPublisher` is production code, constructor-injected with the connection, and
the order comes from the builder of `qa-java:test-data-builder`.

```java
public class OrderPublishingTest extends RabbitMqTestBase {
    private OrderPublisher sut;

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() throws Exception {
        probe.purge("orders.q");
        probe.purge("orders.eu.q");
        probe.purge("orders.us.q");
        sut = new OrderPublisher(connection);
    }

    @Test
    public void Should_PublishOrderPlaced_When_AnOrderIsSubmitted() throws Exception {
        Order order = Orders.pending().withTotal(1999).build();

        sut.submit(order);

        ReceivedMessage<OrderPlaced> placed = probe.receive("orders.q", OrderPlaced.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(placed.type(), "OrderPlaced", "message type");
        softly.assertEquals(placed.correlationId(), order.id().toString(), "correlation id");
        softly.assertEquals(placed.body().totalMinor(), 1999, "total of the placed order");
        softly.assertAll();
    }
}
```

> **Producer-assert with a dedicated probe queue.** If the SUT publishes to an exchange whose only bound queue
> is the *real* consumer's (so reading it would steal the consumer's work), declare an **exclusive,
> auto-delete test queue** bound to the same exchange + routing key in `@BeforeMethod`, and read *that* — a
> topic/direct exchange delivers a copy to every matching binding, so your probe queue and the real queue each
> get one. (This is the fanout-style "give me my own copy" trick; it only works because the binding pre-exists
> the publish.) An exclusive queue belongs to the connection that declared it, so declare it on the probe's `connection`.

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** (a `DeliverCallback` loop or a Spring `@RabbitListener`), already running when the test
starts. The test **publishes an input message** to the exchange the consumer's queue is bound to, and waits for the
observable side-effect — eventually consistent, so use **Awaitility** to poll on a condition, never on a clock. Read the
effect through the API that shows it (`shipmentClient` is a `ShipmentClient`); a database probe goes in its place only for
a fact no API shows, when the project's rule file names the case.

```java
@Test
public void Should_PrepareTheShipment_When_TheOrderIsPaid() throws Exception {
    UUID orderId = UUID.randomUUID();

    seeder.publish("orders", "order.paid", new OrderPaid(orderId), orderId.toString());

    await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200)).untilAsserted(() ->
            Assert.assertEquals(shipmentClient.statusOf(orderId), "Ready", "shipment of order " + orderId));
}
```

> `await()` is `org.awaitility.Awaitility.await`. It returns the instant the assertion holds and fails with the last
> status it saw if it never does, so a shipment that ended as `Failed` says so. A bare `Thread.sleep(5000)` standing in
> for "the message probably arrived by now" races the broker.

## Manual ack / nack / reject — message settlement

When the **SUT is the consumer** and you're testing its settlement behaviour, the consumer runs with
**`autoAck=false`** and explicitly settles each message. The settlement choice is what later DLX assertions
depend on, so model it the way production does:

| Outcome | Call | Effect |
|---------|------|--------|
| Processed OK | `basicAck(tag, false)` | Remove the message (the `complete` / `deleteMessage` analogue) |
| Transient failure, retry | `basicNack(tag, false, true)` | Put it back → redelivered (the `abandon` / visibility-timeout analogue) |
| Permanent failure, dead-letter | `basicNack(tag, false, false)` | Don't requeue → routed to the DLX (or discarded if none) |
| Single-message reject | `basicReject(tag, false)` | Like nack, but exactly one message |

A consumer that acks what it processed and dead-letters what it cannot. It consumes with `autoAck=false`, the second
argument of `basicConsume`; `basicQos` is optional back-pressure:

```java
Channel channel = connection.createChannel();
channel.basicQos(10);

DeliverCallback onDeliver = (consumerTag, delivery) -> {
    long tag = delivery.getEnvelope().getDeliveryTag();
    if (canProcess(delivery.getBody())) {
        channel.basicAck(tag, false);
    } else {
        channel.basicNack(tag, false, false);
    }
};
channel.basicConsume("orders.q", false, onDeliver, consumerTag -> { });
```

> **Un-acked messages come back.** If a consumer reads with `autoAck=false` and the channel closes before it
> acks, the broker **requeues** the message — so a crashed consumer never silently loses work. In tests this
> means: ack (or nack) every message you consume, or you'll see it **redelivered** into the next test. The
> redelivery is also visible: `delivery.getEnvelope().isRedeliver()` is `true` on a second delivery.

## Dead-letter-exchange assertions

A common, high-value assertion: **a message that failed processing landed in the dead-letter queue.** The work
queue was declared with `x-dead-letter-exchange = orders.dlx` (base-class topology), so a
`basicNack(..., false)` / `basicReject(..., false)` — or a TTL expiry, or a max-length drop — routes the
message through the DLX to `orders.dlq`. Read **that** queue. The original payload is not JSON, so the probe's raw read
is used:

```java
@Test
public void Should_ParkTheMessage_When_ThePayloadIsInvalid() throws Exception {
    seeder.publishRaw("orders", "order.paid", "{ not valid order json }", UUID.randomUUID().toString());

    String parked = probe.receiveRaw("orders.dlq", Duration.ofSeconds(10));
    Assert.assertEquals(parked, "{ not valid order json }", "payload on the dead-letter queue");
}
```

> RabbitMQ adds an `x-death` header (count, reason — `rejected` / `expired` / `maxlen` — original exchange and
> routing key) to a dead-lettered message. Return its reason from the probe and assert on it when you need to prove
> **why** the message was dead-lettered, not just that it landed.

## Exchanges, routing keys & bindings

The AMQP routing model is the distinctive part. Assert the **routing**, not just the publish — that a message
with routing key K reached the queues bound for K, and didn't reach the ones that weren't. Here the publisher derives
the key `order.eu.placed` from the order's region, and the base-class topology binds `orders.eu.q` with `order.eu.*` and
`orders.us.q` with `order.us.*`:

```java
@Test
public void Should_ReachOnlyTheEuQueue_When_TheOrderIsFromTheEu() throws Exception {
    Order order = Orders.pending().withRegion("EU").build();

    sut.submit(order);

    ReceivedMessage<OrderPlaced> toEu = probe.receive("orders.eu.q", OrderPlaced.class, Duration.ofSeconds(10));
    Assert.assertEquals(toEu.body().orderId(), order.id(), "order on the EU queue");
    await().during(Duration.ofSeconds(1)).atMost(Duration.ofSeconds(3)).untilAsserted(() ->
            Assert.assertEquals(probe.messageCount("orders.us.q"), 0, "messages on the US queue"));
}
```

"Nothing arrived" can only be seen by watching for a while: `during` asks for the condition to hold that long. The broker
copies to every matching queue at publish time, so once the EU copy is there, a short watch on the US queue is enough.

A **fanout** exchange (routing key ignored) is the broadcast / SNS-fan-out analogue — every bound queue gets a
copy; assert each one received it. A **direct** exchange routes on an exact routing-key match.

## Receiving a batch / draining

To assert "exactly N messages were produced", wait for the queue to reach N **and stay there**: a read that stops at N
cannot see the N+1th. `during` is how long the count must hold, and `atMost` bounds the whole wait:

```java
await().during(Duration.ofSeconds(2)).atMost(Duration.ofSeconds(10)).untilAsserted(() ->
        Assert.assertEquals(probe.messageCount("orders.q"), 3, "messages on 'orders.q'"));
```

`messageCount` sees what waits on the queue, so this needs a queue no consumer is reading: the test's own.

## Anti-patterns

- **`Thread.sleep(5000)` before reading / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* the `RabbitProbe` bounded `basicGet` poll for the receive side, and
  **Awaitility** for consumer side-effects — each returns the instant the condition holds and *fails* if it
  never does.
- **Publishing before the test queue is declared and bound.** RabbitMQ routes at publish time and **drops** a
  message with no matching bound queue — the probe then reads nothing and the assert flakes for the wrong
  reason. *Fix:* declare exchanges/queues/bindings in `@BeforeClass` (the base-class topology) **before** any
  publish; for a dedicated probe queue, bind it in `@BeforeMethod`.
- **Consuming with `autoAck=true` when testing settlement.** The broker removes the message on delivery, so
  you can't assert ack-vs-nack-vs-dead-letter or redelivery. *Fix:* `autoAck=false` and settle explicitly.
- **Leaving a consumed message un-acked across tests.** On channel close the broker **requeues** it, and the
  next test sees a "phantom" redelivery. *Fix:* ack (or nack) every message; the `RabbitProbe` acks what it
  drains.
- **Expecting an app-level DLT topic (the Kafka habit).** RabbitMQ dead-lettering is **broker-native** — a
  `x-dead-letter-exchange` queue argument, not application code. *Fix:* declare the DLX + DLQ in the topology
  and assert the **DLQ**; don't look for a `<topic>.DLT`.
- **Treating a `null` `basicGet` result as success.** `null` means nothing was on the queue in the window —
  that's a failed produce, not a pass. *Fix:* the probe's `receive` fails, naming the queue and the window; use
  `messageCount` only where a number is the expectation.
- **Sharing one queue across parallel test classes.** Competing consumers steal each other's messages; asserts
  go non-deterministic. *Fix:* a **uniquely named queue per class** (or keep messaging classes out of the same
  parallel group), and purge leftovers in `@BeforeMethod`.
- **Reading the AMQP URL inside an `@Test` / hard-coding it.** *Fix:* surface it from the base class
  (container) or env (shared broker), inject it; never log it.

## Examples

**End-to-end: a consume → process → publish flow, asserted on the output queue.** The poison case of the same consumer
is the dead-letter test above. The consumer publishes to the `shipments` exchange, which the base class binds to
`shipments.q`.

```java
public class FulfilmentConsumerTest extends RabbitMqTestBase {

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() throws Exception {
        probe.purge("orders.q");
        probe.purge("shipments.q");
    }

    @Test
    public void Should_AnnounceTheShipment_When_TheOrderIsPaid() throws Exception {
        UUID orderId = UUID.randomUUID();

        seeder.publish("orders", "order.paid", new OrderPaid(orderId), orderId.toString());

        ReceivedMessage<ShipmentReady> ready = probe.receive("shipments.q", ShipmentReady.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(ready.body().orderId(), orderId, "order the shipment belongs to");
        softly.assertEquals(ready.correlationId(), orderId.toString(), "correlation id");
        softly.assertAll();
    }
}
```

Lifecycle for this test:
1. `@BeforeClass` (in `RabbitMqTestBase`) boots the broker once, opens the connection and declares the
   exchanges/queues/bindings; the connection, the `RabbitSeeder` and the `RabbitProbe` are surfaced.
2. `@BeforeMethod` purges the queues so the test starts from empty — tests stay independent and order-free.
3. The test publishes an input message; the running SUT consumer processes `orders.q` and publishes onto the output
   exchange; the probe **polls** the output queue (the condition-wait) and the test asserts correlation was preserved.
4. `@AfterClass` closes the connection and stops the broker.

**Test-data builder for message payloads (4+ fields → builder, per the global rules).** `Order.Builder` carries
`withTotal(...)`, `withRegion(...)`, `withCustomer(...)` and `build()`: see `qa-java:test-data-builder`.

```java
public final class Orders {
    public static Order.Builder pending() {
        return new Order.Builder().status("Pending");
    }
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** The `RabbitProbe` bounded `basicGet` poll for
  the receive side; **Awaitility** for consumer side-effects and as the cadence of the probe's own poll. **No
  `Thread.sleep`** anywhere.
- **Declare the topology before publishing.** Exchanges, queues, and bindings in `@BeforeClass` (or a probe
  queue in `@BeforeMethod`) — RabbitMQ routes at publish time and drops messages with no matching bound queue.
- The SUT's publisher/consumer is **constructor-injected** with the `Connection` / AMQP URL — never a static
  connection or a URL read inside an `@Test`.
- **A consumer under test runs with `autoAck=false` and settles every message** (`basicAck` / `basicNack` /
  `basicReject`). Never leave a message un-acked into the next test — it requeues and redelivers.
- **Dead-lettering is broker-native** — declare `x-dead-letter-exchange` + a DLX + a dead-letter queue and
  assert the **DLQ**; don't expect a Kafka-style app-level DLT.
- Assert the **fact**, not the absence: a `null` `basicGet` result is a *failed* produce, and the probe's `receive`
  fails on it.
- **Close** every connection and channel (channels in try-with-resources, inside the seeder and the probe); never leak
  them across tests.
- **Independent tests:** a uniquely named queue per class **or** a purge in `@BeforeMethod`; keep
  messaging classes out of the same parallel group unless verified isolated.
- Local broker = **RabbitMQ via Testcontainers** (pinned image); a shared test broker's AMQP URI/credentials
  come from **env, read lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one behaviour per test, asserted with TestNG's `Assert` or a
  `SoftAssert`; builders for 4+-field payloads; structured logging (SLF4J message templates); no secrets in code.

## Cross-references

- `qa-dotnet:messaging-testing` — the **canonical stack** (.NET 8 / NUnit, `RabbitMQ.Client` v7:
  `CreateChannelAsync`, `ExchangeDeclareAsync` / `QueueDeclareAsync(args)` / `QueueBindAsync`,
  `BasicPublishAsync`, `AsyncEventingBasicConsumer` + `BasicConsumeAsync(autoAck:false)`, `BasicAckAsync` /
  `BasicNackAsync` / `BasicRejectAsync`, `BasicGetAsync`, `Testcontainers.RabbitMq`). This file is its port.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`amqplib`: `amqp.connect(url)`,
  `assertExchange` / `assertQueue(..., { arguments })` / `bindQueue`, `channel.publish`,
  `channel.consume(q, cb, { noAck: false })` + `channel.ack`/`nack`/`reject`, `channel.get` polling,
  `expect.poll` for side-effects, `@testcontainers/rabbitmq` `RabbitMQContainer`).
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus; **the `rabbitmq`-vs-`service-bus` parallel**: RabbitMQ's manual ack + broker-native DLX is the **closest** of the three
  siblings to Service Bus's peek-lock + DLQ sub-queue — same consume-and-settle shape, different routing model.
- `references/sqs.md` — AWS SQS; same parallel (delete-to-ack + redrive-policy DLQ ≈
  RabbitMQ's ack + DLX). Same condition-wait discipline, different broker.
- `references/kafka.md` (`kafka`, the immediately prior sibling) — **the `rabbitmq`-vs-`kafka` boundary**:
  Kafka log + offsets + app-level DLT vs RabbitMQ queue + manual ack + broker-native DLX.
- `qa-java:db-connection` — the Awaitility poll and seeder/probe split reused for the consumer
  side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-java:test-login-tokens` — when authing to a shared cloud broker with credentials from env; the
  secrets-from-env discipline.
- `qa-java:test-reports` — attach the consumed message body / DLQ `x-death` reason to the Allure result.
- `qa-java:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
