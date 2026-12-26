# Messaging Testing — Azure Service Bus (Java 21 / TestNG)

**Contents:**

- Stack
- The Service Bus model — entities, settlement, sub-queues
- Local broker for tests — the Azure Service Bus emulator
- The test-side reader and sender — ServiceBusProbe, ServiceBusSeeder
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

Ported from the **canonical** `.NET` stack of the `qa/java/skills/messaging-testing/` node (Service Bus is
Azure-native and `Azure.Messaging.ServiceBus` is its most first-class client, so .NET led; this file
re-expresses the same model in Java idioms — `com.azure:azure-messaging-servicebus`, TestNG,
Awaitility, Testcontainers). This node **opens the `messaging-testing` family** (service-bus → SQS →
Kafka → RabbitMQ). Translate-the-concepts, not redesign — the Java SDK mirrors the same client →
sender/receiver model.

Messaging tests assert one of two things about an **async** flow:

- **Producer-assert** — the SUT, when exercised, **produced** message X onto a queue or topic.
- **Consumer-assert** — the SUT **consumed** a message and produced an observable **side-effect Y** (a row
  written, an email sent, another message published).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has
> no synchronous return you can assert on the next line. The message is in flight; the consumer runs on its
> own schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the
> message (or its effect) to appear, with a bounded timeout — **never `Thread.sleep`**. This is the exact
> lineage of `qa-java:db-connection`'s Awaitility usage. Service Bus gives you a *better* primitive than polling for the receive side:
> `receiveMessages(maxMessages, maxWaitTime)` **long-polls** — it blocks up to a bounded window for messages,
> then returns what arrived (possibly empty). That bounded wait *is* the condition-wait; a fixed sleep is not.

## Stack

- Java 21 + TestNG (`org.testng:testng`, its own `Assert` and `SoftAssert`) + Awaitility
  (`org.awaitility:awaitility`) + Jackson (`com.fasterxml.jackson.core:jackson-databind`)
- `com.azure:azure-messaging-servicebus` (the data-plane SDK — client builder / sender / receiver / processor)
- `com.azure:azure-messaging-servicebus` administration client (`ServiceBusAdministrationClient`) only when a
  test must **create/clear entities** the emulator config didn't pre-declare (most tests don't)
- `org.testcontainers:testcontainers-azure` (`ServiceBusEmulatorContainer`) and
  `org.testcontainers:testcontainers-mssqlserver` — boot the **Azure Service Bus emulator** wired to its required
  **MS SQL** sidecar and surface a ready connection string. On Testcontainers 1.x the artifacts are
  `org.testcontainers:azure` and `:mssqlserver`, and the SQL class is the generic
  `org.testcontainers.containers.MSSQLServerContainer<?>`
- The SUT's typed publisher/consumer is **constructor-injected** with the connection string (or an injected
  client) — never a static connection string read inside an `@Test`

```
src/test/java/.../messaging/
├── ServiceBusTestBase.java     ← boots the emulator (+MS SQL), exposes the connection string, seeder and probe
├── ServiceBusProbe.java        ← test-side reader: bounded receive over queues, subscriptions and the DLQ, typed messages
├── ServiceBusSeeder.java       ← test-side sender (seeds input messages)
└── OrderPublishingTest.java
src/test/resources/
└── Config.json                 ← declares the namespace + queues/topics the tests use
```

## The Service Bus model — entities, settlement, sub-queues

- **Queue** — one log, competing consumers. Send with a **sender**, receive with a **receiver**.
- **Topic + subscription** — publish once to the topic; each **subscription** gets its own copy (filtered).
  You receive via `.receiver().topicName(...).subscriptionName(...)`.
- **Dead-letter queue (DLQ)** — every queue and subscription has a system **sub-queue** where messages that
  can't be processed (explicit dead-letter, max-delivery-count exceeded, TTL expiry) land. Reach it with
  `.subQueue(SubQueue.DEAD_LETTER_QUEUE)`.
- **Receive modes** (the settlement contract):
  - **Peek-lock** (`ServiceBusReceiveMode.PEEK_LOCK`, the **default**) — the broker hands you the message
    under an **exclusive lock** and waits for you to **settle** it: `complete(msg)` (done, remove),
    `abandon(msg)` (release the lock, redeliver), `deadLetter(msg, options)` (move to DLQ),
    `defer(msg)` (set aside). If you do nothing, the lock expires and it redelivers. This is what production
    code uses and what DLQ assertions depend on.
  - **Receive-and-delete** (`ServiceBusReceiveMode.RECEIVE_AND_DELETE`) — the broker deletes on delivery; no
    settlement, no redelivery, no DLQ. **Convenient for test-side draining/assertion**; never for code that
    must not lose a message on a crash.

## Local broker for tests — the Azure Service Bus emulator

There is no in-memory Service Bus. For deterministic local + CI tests, run the **Azure Service Bus
emulator**, which **depends on an MS SQL** container for its store. The emulator reads a **`Config.json`**
that declares the namespace, queues, topics and subscriptions up front (limits: **1 namespace, 50
queues/topics**). The connection string carries `UseDevelopmentEmulator=true`.

The cleanest path in Java is Testcontainers' **`ServiceBusEmulatorContainer`** — it wires the emulator to a
linked SQL container, waits for readiness, and hands you a connection string. Reuse the fixture-base discipline: boot
once per class, pin the image tag (never `latest`), and **never `Thread.sleep` for readiness**, because the container owns
the wait strategy. `acceptLicense()` sets `ACCEPT_EULA=Y`, which both images require. The two share a
network, because the emulator reaches SQL Server by its alias there; starting the emulator starts SQL Server first. The
connection string is surfaced to the tests, never logged.

```java
import org.testcontainers.azure.ServiceBusEmulatorContainer;
import org.testcontainers.containers.Network;
import org.testcontainers.mssqlserver.MSSQLServerContainer;
import org.testcontainers.utility.MountableFile;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;

public abstract class ServiceBusTestBase {
    private final Network network = Network.newNetwork();
    private final MSSQLServerContainer mssql =
            new MSSQLServerContainer("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
                    .acceptLicense()
                    .withNetwork(network);
    private final ServiceBusEmulatorContainer emulator =
            new ServiceBusEmulatorContainer("mcr.microsoft.com/azure-messaging/servicebus-emulator:1.1.2")
                    .acceptLicense()
                    .withConfig(MountableFile.forClasspathResource("Config.json"))
                    .withNetwork(network)
                    .withMsSqlServerContainer(mssql);

    protected String connectionString;
    protected ServiceBusSeeder seeder;
    protected ServiceBusProbe probe;

    @BeforeClass(alwaysRun = true)
    public void startBroker() {
        emulator.start();
        connectionString = emulator.getConnectionString();
        seeder = new ServiceBusSeeder(connectionString);
        probe = new ServiceBusProbe(connectionString);
    }

    @AfterClass(alwaysRun = true)
    public void stopBroker() {
        emulator.stop();
        mssql.stop();
        network.close();
    }
}
```

`Config.json` (`src/test/resources`) declares the entities the tests use:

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
> instead of the emulator, read the connection string (or an Azure AD token via `DefaultAzureCredential` +
> the namespace FQDN) **from env, lazily** — never hard-code it, never log it (cross-link
> `qa-java:test-login-tokens` for the token-acquisition discipline). The emulator is the default for CI
> determinism; a shared cloud namespace makes tests order-dependent unless each uses a unique
> queue/subscription.

## The test-side reader and sender — `ServiceBusProbe`, `ServiceBusSeeder`

Each opens its client per call in try-with-resources, so no test body holds a `try`. For the probe:

- **It reads with receive-and-delete.** A test only wants to see what is there, so there is nothing to settle.
- **It returns typed messages.** Deserializing lives here, and a payload that does not fit names the entity, the field and
  the body. A test never sees a `ServiceBusReceivedMessage`.
- **`receive` fails by itself when nothing arrives**, naming the entity and the window. `count` returns what arrived, for
  "exactly N" and "none".

```java
import com.azure.messaging.servicebus.ServiceBusClientBuilder;
import com.azure.messaging.servicebus.ServiceBusClientBuilder.ServiceBusReceiverClientBuilder;
import com.azure.messaging.servicebus.ServiceBusReceivedMessage;
import com.azure.messaging.servicebus.ServiceBusReceiverClient;
import com.azure.messaging.servicebus.models.ServiceBusReceiveMode;
import com.azure.messaging.servicebus.models.SubQueue;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.time.Duration;

public final class ServiceBusProbe {
    private static final int BATCH = 10;
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final ServiceBusClientBuilder builder;

    public ServiceBusProbe(String connectionString) {
        this.builder = new ServiceBusClientBuilder().connectionString(connectionString);
    }

    public <T> ReceivedMessage<T> receive(String queue, Class<T> type, Duration timeout) {
        try (ServiceBusReceiverClient receiver = readAndDelete().queueName(queue).buildClient()) {
            return read(receiver, type, timeout);
        }
    }

    public <T> ReceivedMessage<T> receiveFromSubscription(
            String topic, String subscription, Class<T> type, Duration timeout) {
        try (ServiceBusReceiverClient receiver = readAndDelete()
                .topicName(topic).subscriptionName(subscription).buildClient()) {
            return read(receiver, type, timeout);
        }
    }

    public String receiveDeadLetterReason(String queue, Duration timeout) {
        try (ServiceBusReceiverClient receiver = readAndDelete()
                .queueName(queue).subQueue(SubQueue.DEAD_LETTER_QUEUE).buildClient()) {
            return readOne(receiver, timeout).getDeadLetterReason();
        }
    }

    public int count(String queue, Duration quietFor) {
        try (ServiceBusReceiverClient receiver = readAndDelete().queueName(queue).buildClient()) {
            int total = 0;
            int received = receiveBatch(receiver, quietFor);
            while (received > 0) {
                total += received;
                received = receiveBatch(receiver, quietFor);
            }
            return total;
        }
    }

    public void drain(String queue) {
        count(queue, Duration.ofMillis(500));
    }

    private ServiceBusReceiverClientBuilder readAndDelete() {
        return builder.receiver().receiveMode(ServiceBusReceiveMode.RECEIVE_AND_DELETE);
    }

    private static int receiveBatch(ServiceBusReceiverClient receiver, Duration quietFor) {
        return receiver.receiveMessages(BATCH, quietFor).stream().toList().size();
    }

    private static ServiceBusReceivedMessage readOne(ServiceBusReceiverClient receiver, Duration timeout) {
        return receiver.receiveMessages(1, timeout).stream().findFirst().orElseThrow(() -> new AssertionError(
                "No message reached '" + receiver.getEntityPath() + "' within " + timeout));
    }

    private static <T> ReceivedMessage<T> read(ServiceBusReceiverClient receiver, Class<T> type, Duration timeout) {
        ServiceBusReceivedMessage message = readOne(receiver, timeout);
        T body = deserialize(receiver.getEntityPath(), message.getBody().toString(), type);
        return new ReceivedMessage<>(body, message.getSubject(), message.getCorrelationId());
    }

    private static <T> T deserialize(String entity, String body, Class<T> type) {
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new AssertionError("Message on '" + entity + "' does not match " + type.getSimpleName() + ": "
                    + e.getMessage() + "\nBody: " + body, e);
        }
    }
}
```

```java
public record ReceivedMessage<T>(T body, String subject, String correlationId) {
}
```

```java
import com.azure.messaging.servicebus.ServiceBusClientBuilder;
import com.azure.messaging.servicebus.ServiceBusMessage;
import com.azure.messaging.servicebus.ServiceBusSenderClient;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;

public final class ServiceBusSeeder {
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final ServiceBusClientBuilder builder;

    public ServiceBusSeeder(String connectionString) {
        this.builder = new ServiceBusClientBuilder().connectionString(connectionString);
    }

    public void send(String queue, Object message, String correlationId) throws JsonProcessingException {
        sendRaw(queue, message.getClass().getSimpleName(), MAPPER.writeValueAsString(message), correlationId);
    }

    public void sendRaw(String queue, String subject, String body, String correlationId) {
        try (ServiceBusSenderClient sender = builder.sender().queueName(queue).buildClient()) {
            sender.sendMessage(new ServiceBusMessage(body)
                    .setSubject(subject)
                    .setContentType("application/json")
                    .setCorrelationId(correlationId));
        }
    }
}
```

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT publishes; the test **reads the queue with a bounded receive** and asserts the message body and
properties. `receiveMessages(maxMessages, maxWaitTime)` long-polls — it *is* the condition-wait; an empty
result means "nothing arrived within the window", a failed produce, reported by the probe.

`OrderPublisher` is production code, constructor-injected with the sender client, and the order comes from the builder of
`qa-java:test-data-builder`:

```java
public class OrderPublishingTest extends ServiceBusTestBase {
    private ServiceBusSenderClient sender;
    private OrderPublisher sut;

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        probe.drain("orders");
        sender = new ServiceBusClientBuilder().connectionString(connectionString).sender().queueName("orders").buildClient();
        sut = new OrderPublisher(sender);
    }

    @AfterMethod(alwaysRun = true)
    public void closeSender() {
        sender.close();
    }

    @Test
    public void Should_PublishOrderPlaced_When_AnOrderIsSubmitted() {
        Order order = Orders.pending().withTotal(1999).build();

        sut.submit(order);

        ReceivedMessage<OrderPlaced> placed = probe.receive("orders", OrderPlaced.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(placed.subject(), "OrderPlaced", "subject");
        softly.assertEquals(placed.correlationId(), order.id().toString(), "correlation id");
        softly.assertEquals(placed.body().totalMinor(), 1999, "total of the placed order");
        softly.assertAll();
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** (built on `ServiceBusProcessorClient`), already running when the test starts. The test
**seeds a message** onto the queue the consumer listens to and waits for the observable side-effect — eventually
consistent, so use **Awaitility** to poll on a condition, never on a clock. Read the effect through the API that shows it
(`shipmentClient` is a `ShipmentClient`); a database probe goes in its place only for a fact no API shows, when the
project's rule file names the case.

```java
@Test
public void Should_PrepareTheShipment_When_TheOrderIsPaid() throws Exception {
    UUID orderId = UUID.randomUUID();

    seeder.send("orders", new OrderPaid(orderId), orderId.toString());

    await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200)).untilAsserted(() ->
            Assert.assertEquals(shipmentClient.statusOf(orderId), "Ready", "shipment of order " + orderId));
}
```

> `await()` is `org.awaitility.Awaitility.await`. It returns the instant the assertion holds and fails with the last
> status it saw if it never does, so a shipment that ended as `Failed` says so. A bare `Thread.sleep(5000)` standing in
> for "the message probably arrived by now" races the broker.

## Peek-lock vs receive-and-delete — message settlement

When the **SUT is the consumer** and you're testing its settlement behaviour, the consumer runs in
**peek-lock** (production default) and explicitly settles. When the **test** drains a queue just to assert
what's there, **receive-and-delete** is simpler (no lock to manage). Pick by role:

| Side | Mode | Why |
|------|------|-----|
| Test asserting *what was produced* (drain + read) | `RECEIVE_AND_DELETE` | No settlement bookkeeping; you only want to see the message |
| Test exercising the *consumer's* settlement logic | `PEEK_LOCK` | Lets you assert complete vs abandon vs deadLetter and redelivery |

A consumer's explicit settlement. A receiver with no receive mode set is in peek-lock; completing removes the message, and
dead-lettering moves it to the DLQ with a reason:

```java
try (ServiceBusReceiverClient receiver = builder.receiver().queueName("orders").buildClient()) {
    ServiceBusReceivedMessage message = receiver
            .receiveMessages(1, Duration.ofSeconds(10)).stream().findFirst().orElseThrow();

    if (canProcess(message)) {
        receiver.complete(message);
    } else {
        receiver.deadLetter(message, new DeadLetterOptions()
                .setDeadLetterReason("ValidationFailed")
                .setDeadLetterErrorDescription("missing customerId"));
    }
}
```

## Dead-letter-queue assertions

A common, high-value assertion: **a message that failed processing landed in the DLQ** (either the consumer
explicitly dead-lettered it, or it exceeded `MaxDeliveryCount`). The probe receives from the **DLQ sub-queue**
(`SubQueue.DEAD_LETTER_QUEUE`) with the same bounded long-poll. The reason the consumer documented is the expected value:

```java
@Test
public void Should_ParkTheMessageAsInvalid_When_ThePayloadIsNotAnOrder() {
    seeder.sendRaw("orders", "OrderPaid", "{ not valid order json }", UUID.randomUUID().toString());

    String reason = probe.receiveDeadLetterReason("orders", Duration.ofSeconds(10));
    Assert.assertEquals(reason, "ValidationFailed", "dead-letter reason");
}
```

For a **topic subscription's** DLQ, the sub-queue hangs off the subscription:
`builder.receiver().topicName("order-events").subscriptionName("fulfilment").subQueue(SubQueue.DEAD_LETTER_QUEUE)`.

## Topics, subscriptions & filters

Publish to a **topic**; assert each **subscription** received its own copy. Subscription **filters**
(SQL filters on properties, or correlation filters) mean not every subscription gets every message — assert
the routing, not just the publish. A SQL filter such as `region = 'EU'` matches the application property `region`, which
the publisher stamps through `getApplicationProperties()`. `events` is production code that publishes to `order-events`.

```java
@Test
public void Should_ReachEverySubscriber_When_AnOrderIsPlaced() {
    Order order = Orders.pending().build();

    events.publishPlaced(order);

    ReceivedMessage<OrderPlaced> toFulfilment =
            probe.receiveFromSubscription("order-events", "fulfilment", OrderPlaced.class, Duration.ofSeconds(10));
    ReceivedMessage<OrderPlaced> toAudit =
            probe.receiveFromSubscription("order-events", "audit", OrderPlaced.class, Duration.ofSeconds(10));
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(toFulfilment.body().orderId(), order.id(), "order sent to fulfilment");
    softly.assertEquals(toAudit.body().orderId(), order.id(), "order sent to audit");
    softly.assertAll();
}
```

## Receiving a batch / draining

To assert "exactly N messages were produced", read until the queue has been quiet for a bounded time, then compare the
count. Do not count one `receiveMessages(maxMessages, maxWaitTime)` call: it may return fewer messages than the queue
holds.

```java
int produced = probe.count("orders", Duration.ofSeconds(2));
Assert.assertEquals(produced, 3, "messages on 'orders'");
```

## Anti-patterns

- **`Thread.sleep(5000)` before receiving / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* `receiveMessages(n, maxWaitTime)` for the receive side (it long-polls),
  and **Awaitility** for consumer side-effects. The wait returns the instant the condition holds and *fails*
  if it never does.
- **Asserting on a peek-locked message but never settling it.** The lock expires, the message redelivers,
  and the next test sees a "phantom" message. *Fix:* `complete` (or dead-letter) every message you peek-lock,
  or drain with `RECEIVE_AND_DELETE` when you only need to read.
- **Sharing one queue across parallel test classes.** Competing receivers steal each other's messages.
  *Fix:* a unique queue/subscription per class, drain residuals in `@BeforeMethod`, and don't run messaging
  classes in the same TestNG parallel group unless verified isolated.
- **Not draining residual messages between tests.** *Fix:* drain-to-empty in `@BeforeMethod` (receive in a
  loop until empty), or a fresh queue per test.
- **Reading the connection string inside an `@Test` / hard-coding it.** *Fix:* surface it from the base class
  (emulator) or env (cloud test namespace), inject it; never log it.
- **Treating an empty receive as success.** Empty means nothing arrived in the window — a failed produce, not
  a pass. *Fix:* the probe's `receive` fails, naming the entity and the window; use `count` only where a number is the
  expectation.
- **Using `RECEIVE_AND_DELETE` to test the consumer's settlement logic.** You can't assert complete vs abandon
  vs deadLetter if the broker already deleted it. *Fix:* peek-lock when settlement is under test.

## Examples

**End-to-end: a consume → process → republish flow, asserted on the side-message.** The poison case of the same consumer
is the DLQ test above.

```java
public class FulfilmentConsumerTest extends ServiceBusTestBase {

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        probe.drain("orders");
        probe.drain("shipments");
    }

    @Test
    public void Should_AnnounceTheShipment_When_TheOrderIsPaid() throws Exception {
        UUID orderId = UUID.randomUUID();

        seeder.send("orders", new OrderPaid(orderId), orderId.toString());

        ReceivedMessage<ShipmentReady> ready = probe.receive("shipments", ShipmentReady.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(ready.body().orderId(), orderId, "order the shipment belongs to");
        softly.assertEquals(ready.correlationId(), orderId.toString(), "correlation id");
        softly.assertAll();
    }
}
```

Lifecycle for this test:
1. `@BeforeClass` (in `ServiceBusTestBase`) boots the emulator + MS SQL once; the connection string, the
   `ServiceBusSeeder` and the `ServiceBusProbe` are surfaced. Entities come from `Config.json`.
2. `@BeforeMethod` drains the queues so the test starts from empty — tests stay independent and order-free.
3. The test seeds an input message; the running SUT consumer processes `orders` and republishes onto `shipments`; the
   probe **long-polls** the output queue (the condition-wait) and the test asserts correlation was preserved.
4. `@AfterClass` stops the broker + SQL sidecar.

**Test-data builder for message payloads (4+ fields → builder, per the global rules).** `Order.Builder` carries
`withTotal(...)`, `withCustomer(...)` and `build()`: see `qa-java:test-data-builder`.

```java
public final class Orders {
    public static Order.Builder pending() {
        return new Order.Builder().status("Pending");
    }
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** `receiveMessages(n, maxWaitTime)` for the
  receive side (bounded long-poll); **Awaitility** for consumer side-effects. **No `Thread.sleep`** as an
  assertion wait.
- The SUT's publisher/consumer is **constructor-injected** with the client/connection string — never a static
  client or a connection string read inside an `@Test`.
- **Settle every peek-locked message** (`complete` / `abandon` / `deadLetter`), or use `RECEIVE_AND_DELETE`
  when the test only reads. Never leave a lock to expire and redeliver into the next test.
- **Independent tests:** unique queue/subscription per class **or** drain-to-empty in `@BeforeMethod`; keep
  messaging classes out of the same parallel group unless verified isolated.
- Assert the **fact**, not the absence: an empty receive is a *failed* produce, and the probe's `receive` fails on it.
- **Close every client** (`try (... = builder....buildClient())`); the SDK's network calls are bounded by the
  `maxWaitTime` you pass — never block unbounded.
- Local broker = the **emulator via Testcontainers** (pinned image + MS SQL sidecar + `Config.json`); a cloud
  test namespace's connection string/token comes from **env, read lazily, never logged**.
- Test names `Should_<Outcome>_When_<Condition>`; one behaviour per test, asserted with TestNG's `Assert` or a
  `SoftAssert`; builders for 4+-field payloads; structured logging (SLF4J message templates); no secrets in code.

## Cross-references

- `qa-dotnet:messaging-testing` — the **canonical** stack, .NET 8 / NUnit
  (`Azure.Messaging.ServiceBus`: `new ServiceBusClient(...)`, `CreateReceiver(queue, options)`,
  `ReceiveMessageAsync(maxWaitTime)`, `SubQueue.DeadLetter`, `WaitFor.Async` poll). This file is ported from it.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`@azure/service-bus`:
  `new ServiceBusClient(connStr)`, `createReceiver(queue, { subQueueType: "deadLetter" })`,
  `receiveMessages(maxCount, { maxWaitTimeInMs })`, `expect.poll`).
- `references/sqs.md` (`sqs`, next in family) — AWS SQS/SNS on LocalStack; visibility timeout +
  redrive-policy DLQ — same condition-wait discipline, different broker. Then Kafka (`kafka`, offset-based) and
  RabbitMQ (`rabbitmq`, AMQP exchanges) close the family.
- `qa-java:db-connection` — the Awaitility poll and seeder/probe split reused for the consumer
  side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-java:test-login-tokens` — when authing to a cloud test namespace with an Azure AD token
  (`DefaultAzureCredential`) instead of the emulator connection string; secrets-from-env discipline.
- `qa-java:test-reports` — attach the received message body / DLQ reason to the Allure result.
- `qa-java:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
