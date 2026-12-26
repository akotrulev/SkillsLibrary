# Messaging Testing — AWS SQS / SNS (Java 21 / TestNG)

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

Ported from the **canonical** `.NET` stack of the `qa/java/skills/messaging-testing/` node (.NET led this node by the
user's choice; this file re-expresses the same model in Java idioms — `software.amazon.awssdk:sqs`/`sns`,
TestNG, Awaitility, Testcontainers). This is the **second `messaging-testing` sibling** (`service-bus`
service-bus → **SQS** → Kafka → RabbitMQ); it keeps the **same two assertion patterns and the same
eventual-consistency condition-wait discipline** as `service-bus` — only the broker SDK and its settlement semantics
change. Translate-the-concepts, not redesign — the Java AWS SDK v2 mirrors the same send / receive / delete
model.

Messaging tests assert one of two things about an **async** flow:

- **Producer-assert** — the SUT, when exercised, **produced** message X onto a queue.
- **Consumer-assert** — the SUT **consumed** a message and produced an observable **side-effect Y** (a row
  written, an email sent, another message published).

> **The boundary that defines this skill — eventual consistency.** Unlike an HTTP call, a message flow has no
> synchronous return you can assert on the next line. The message is in flight; the consumer runs on its own
> schedule; the side-effect lands "soon". So the core discipline is: **wait on a condition** for the message
> (or its effect) to appear, with a bounded timeout — **never `Thread.sleep`**. This is the exact lineage of
> `qa-java:db-connection`'s Awaitility usage and `references/service-bus.md`'s condition-wait.
> SQS gives you the **`waitTimeSeconds` long-poll** as a better primitive than spin-polling for the receive
> side: `receiveMessage` with `waitTimeSeconds` blocks up to a bounded window (max **20s**) for a message to
> arrive, then returns it or an empty `messages()` list. That bounded wait *is* the condition-wait; a fixed
> sleep is not.

## Stack

- Java 21 + TestNG (`org.testng:testng`, its own `Assert` and `SoftAssert`) + Awaitility
  (`org.awaitility:awaitility`) + Jackson (`com.fasterxml.jackson.core:jackson-databind`)
- `software.amazon.awssdk:sqs` (`SqsClient` — send / receive / delete / queue attributes) and
  `software.amazon.awssdk:sns` (`SnsClient`) for SNS→SQS fan-out
- `org.testcontainers:testcontainers-localstack` (`org.testcontainers.localstack.LocalStackContainer`) — boots
  **LocalStack** (the local AWS emulator) and surfaces an endpoint URI / region / credentials the SDK clients point at. On
  Testcontainers 1.x the artifact is `org.testcontainers:localstack`, the class is in
  `org.testcontainers.containers.localstack`, and `withServices` takes its `Service` constants
- The SUT's typed publisher/consumer is **constructor-injected** with the `SqsClient` (or the resolved queue
  URL) — never a static client or an endpoint read inside an `@Test`

```
src/test/java/.../messaging/
├── SqsTestBase.java        ← boots LocalStack, creates the queues (+DLQ via redrive), exposes the clients, URLs, seeder and probe
├── SqsSeeder.java          ← sends the input message of a consumer test
├── SqsProbe.java           ← test-side reader: bounded long-poll that deletes what it reads, typed messages
└── OrderPublishingTest.java
```

## The SQS model — visibility timeout, redrive → DLQ, FIFO, SNS fan-out

SQS has **no peek-lock and no per-message ack**. The whole settlement model is:

- **Queue** — competing consumers; one `receiveMessage` returns up to 10 messages and **hides** each one for
  its **visibility timeout** instead of removing it. You then call **`deleteMessage`** (with the message's
  **`receiptHandle`**) to remove it — that delete *is* the "I processed it" ack. If you don't delete before
  the visibility timeout elapses, the message becomes visible again and is **redelivered**. There is no
  "receive-and-delete" mode — every receive is followed by an explicit delete when you're done.
- **Visibility timeout** — the SQS analogue of Service Bus's peek-lock: a received message is *invisible*, not
  gone, until you delete it (or the timeout expires → redelivery). `changeMessageVisibility` lets a test
  shorten it to force fast redelivery.
- **Redrive policy → dead-letter queue (DLQ)** — a queue's `RedrivePolicy` attribute names a separate DLQ and
  a `maxReceiveCount`. After a message has been **received** `maxReceiveCount` times **without being deleted**,
  SQS moves it to the DLQ. The DLQ is just another SQS queue — you receive from it to assert. *(This is the
  redrive-policy analogue of Service Bus's max-delivery-count → DLQ sub-queue.)*
- **Standard vs FIFO** — a **FIFO** queue's name ends `.fifo` (`FifoQueue=true`); every send needs a
  **`messageGroupId`** (ordering scope) and a **`messageDeduplicationId`** (or `ContentBasedDeduplication=true`
  to derive it from the body). Standard queues are best-effort-ordered and at-least-once; FIFO is
  exactly-once-per-dedup-window and ordered within a group.
- **SNS→SQS fan-out** — the topics/subscriptions analogue. Publish once to an **SNS topic**; each **SQS queue
  subscribed** to it gets a copy. Set `RawMessageDelivery=true` on the subscription or the SNS envelope wraps
  your payload in JSON. The subscribed queue also needs an access policy allowing the topic to send to it
  (LocalStack sets this for you when SNS creates the subscription).

## Local broker for tests — LocalStack

There is no in-memory SQS. For deterministic local + CI tests, run **LocalStack** (`localstack/localstack`),
which emulates SQS + SNS on a single endpoint. Point every SDK client at that endpoint via `endpointOverride`;
the container surfaces the region and (placeholder) credentials, and the account id is `000000000000`. The
cleanest path in Java is Testcontainers' **`LocalStackContainer`** — it boots the container, owns the
readiness wait, and surfaces the endpoint. Reuse the standard Testcontainers fixture discipline: boot once per class, pin
the image tag (never `latest`), and **never `Thread.sleep` for readiness**.

**Create the queues in `@BeforeClass`** (there is no `Config.json` equivalent — you declare them through the SDK): the DLQ
first, then the source queue wired to it by a redrive policy. `VISIBILITY_TIMEOUT` is one second in place of the default
30, so a redelivery is fast in tests.

```java
import org.testcontainers.localstack.LocalStackContainer;
import org.testcontainers.utility.DockerImageName;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;
import software.amazon.awssdk.auth.credentials.AwsBasicCredentials;
import software.amazon.awssdk.auth.credentials.StaticCredentialsProvider;
import software.amazon.awssdk.regions.Region;
import software.amazon.awssdk.services.sns.SnsClient;
import software.amazon.awssdk.services.sqs.SqsClient;
import software.amazon.awssdk.services.sqs.model.QueueAttributeName;

import java.util.Map;

public abstract class SqsTestBase {
    private final LocalStackContainer localstack =
            new LocalStackContainer(DockerImageName.parse("localstack/localstack:3.5"))
                    .withServices("sqs", "sns");

    protected SqsClient sqs;
    protected SnsClient sns;
    protected SqsSeeder seeder;
    protected SqsProbe probe;
    protected String ordersUrl;
    protected String ordersDlqUrl;
    protected String shipmentsUrl;

    @BeforeClass(alwaysRun = true)
    public void startBroker() {
        localstack.start();
        StaticCredentialsProvider credentials = StaticCredentialsProvider.create(
                AwsBasicCredentials.create(localstack.getAccessKey(), localstack.getSecretKey()));
        Region region = Region.of(localstack.getRegion());
        sqs = SqsClient.builder()
                .endpointOverride(localstack.getEndpoint()).region(region).credentialsProvider(credentials).build();
        sns = SnsClient.builder()
                .endpointOverride(localstack.getEndpoint()).region(region).credentialsProvider(credentials).build();
        seeder = new SqsSeeder(sqs);
        probe = new SqsProbe(sqs);

        shipmentsUrl = createQueue("shipments", Map.of());
        ordersDlqUrl = createQueue("orders-dlq", Map.of());
        String redrivePolicy = "{\"deadLetterTargetArn\":\"" + arnOf(ordersDlqUrl) + "\",\"maxReceiveCount\":\"3\"}";
        ordersUrl = createQueue("orders", Map.of(
                QueueAttributeName.VISIBILITY_TIMEOUT, "1",
                QueueAttributeName.REDRIVE_POLICY, redrivePolicy));
    }

    @AfterClass(alwaysRun = true)
    public void stopBroker() {
        if (sqs != null) {
            sqs.close();
        }
        if (sns != null) {
            sns.close();
        }
        localstack.stop();
    }

    protected String createQueue(String name, Map<QueueAttributeName, String> attributes) {
        return sqs.createQueue(request -> request.queueName(name).attributes(attributes)).queueUrl();
    }

    protected String arnOf(String queueUrl) {
        return sqs.getQueueAttributes(request -> request
                        .queueUrl(queueUrl)
                        .attributeNames(QueueAttributeName.QUEUE_ARN))
                .attributes().get(QueueAttributeName.QUEUE_ARN);
    }

    protected void subscribeRaw(String topicArn, String queueArn) {
        sns.subscribe(request -> request.topicArn(topicArn).protocol("sqs").endpoint(queueArn)
                .attributes(Map.of("RawMessageDelivery", "true")));
    }
}
```

> **Cloud test queue alternative.** If your org runs against a real **test** AWS account instead of LocalStack,
> drop the `endpointOverride` and let the SDK resolve the real endpoint; read the region from env and the
> credentials from the **default credential provider chain** (`DefaultCredentialsProvider`) — never hard-code
> an access key, never log it (cross-link `qa-java:test-login-tokens` for the secrets-from-env discipline).
> LocalStack is the default for CI determinism (an image published from 2026-03-23 on starts only with a
> `LOCALSTACK_AUTH_TOKEN`, so a newer tag needs that secret in CI); a shared cloud queue makes tests order-dependent unless each
> uses a uniquely named queue.

## Core pattern 1 — producer-assert (the SUT produced message X)

The SUT sends; the test **receives with a bounded long-poll** and asserts the message body and attributes.
`receiveMessage` with `waitTimeSeconds` long-polls — it *is* the condition-wait; an empty `messages()` list
means "nothing arrived within the window", a failed produce.

The test-side reader wraps that call:

- **It deletes what it reads**, which is the SQS ack, so nothing leaks into the next test.
- **It returns typed messages.** Deserializing and attribute lookup live here, and a payload that does not fit names the
  queue, the field and the body. A test never sees a `ReceiveMessageResponse`.
- **`receive` fails by itself when nothing arrives**, naming the queue and the window. `count` returns what arrived, for
  "exactly N" and "none".

```java
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import software.amazon.awssdk.services.sqs.SqsClient;
import software.amazon.awssdk.services.sqs.model.Message;
import software.amazon.awssdk.services.sqs.model.MessageAttributeValue;

import java.time.Duration;
import java.util.List;

public final class SqsProbe {
    private static final int LARGEST_PAGE = 10;
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final SqsClient sqs;

    public SqsProbe(SqsClient sqs) {
        this.sqs = sqs;
    }

    public <T> ReceivedMessage<T> receive(String queueUrl, Class<T> type, Duration timeout) {
        Message message = takeOne(queueUrl, timeout);
        delete(queueUrl, message);
        return new ReceivedMessage<>(
                deserialize(queueUrl, message.body(), type), attributeOf(message, "eventType"), attributeOf(message, "correlationId"));
    }

    public String receiveRaw(String queueUrl, Duration timeout) {
        Message message = takeOne(queueUrl, timeout);
        delete(queueUrl, message);
        return message.body();
    }

    public void abandon(String queueUrl, Duration timeout) {
        Message message = takeOne(queueUrl, timeout);
        sqs.changeMessageVisibility(request -> request
                .queueUrl(queueUrl).receiptHandle(message.receiptHandle()).visibilityTimeout(0));
    }

    public int count(String queueUrl, Duration quietFor) {
        int total = 0;
        List<Message> page = poll(queueUrl, LARGEST_PAGE, quietFor);
        while (!page.isEmpty()) {
            page.forEach(message -> delete(queueUrl, message));
            total += page.size();
            page = poll(queueUrl, LARGEST_PAGE, quietFor);
        }
        return total;
    }

    public void purge(String queueUrl) {
        sqs.purgeQueue(request -> request.queueUrl(queueUrl));
    }

    private Message takeOne(String queueUrl, Duration timeout) {
        return poll(queueUrl, 1, timeout).stream().findFirst().orElseThrow(() -> new AssertionError(
                "No message reached '" + queueUrl + "' within " + timeout));
    }

    private List<Message> poll(String queueUrl, int max, Duration timeout) {
        return sqs.receiveMessage(request -> request
                .queueUrl(queueUrl)
                .waitTimeSeconds((int) timeout.toSeconds())
                .maxNumberOfMessages(max)
                .messageAttributeNames("All")).messages();
    }

    private void delete(String queueUrl, Message message) {
        sqs.deleteMessage(request -> request.queueUrl(queueUrl).receiptHandle(message.receiptHandle()));
    }

    private static String attributeOf(Message message, String name) {
        MessageAttributeValue attribute = message.messageAttributes().get(name);
        return attribute == null ? null : attribute.stringValue();
    }

    private static <T> T deserialize(String queueUrl, String body, Class<T> type) {
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new AssertionError("Message on '" + queueUrl + "' does not match " + type.getSimpleName() + ": "
                    + e.getMessage() + "\nBody: " + body, e);
        }
    }
}
```

```java
public record ReceivedMessage<T>(T body, String eventType, String correlationId) {
}
```

`OrderPublisher` is production code, constructor-injected with the SQS client and the queue URL, and the order comes from
the builder of `qa-java:test-data-builder`:

```java
public class OrderPublishingTest extends SqsTestBase {
    private OrderPublisher sut;

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        probe.purge(ordersUrl);
        sut = new OrderPublisher(sqs, ordersUrl);
    }

    @Test
    public void Should_SendOrderPlaced_When_AnOrderIsSubmitted() {
        Order order = Orders.pending().withTotal(1999).build();

        sut.submit(order);

        ReceivedMessage<OrderPlaced> placed = probe.receive(ordersUrl, OrderPlaced.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(placed.eventType(), "OrderPlaced", "eventType attribute");
        softly.assertEquals(placed.correlationId(), order.id().toString(), "correlationId attribute");
        softly.assertEquals(placed.body().totalMinor(), 1999, "total of the placed order");
        softly.assertAll();
    }
}
```

## Core pattern 2 — consumer-assert (the SUT consumed → side-effect Y)

Here the SUT is a **consumer** that polls the queue, already running when the test starts. The test **seeds a message**
and waits for the observable side-effect — eventually consistent, so use **Awaitility** to poll on a condition, never on a
clock. The seeder sends the input:

```java
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import software.amazon.awssdk.services.sqs.SqsClient;
import software.amazon.awssdk.services.sqs.model.MessageAttributeValue;

import java.util.Map;

public final class SqsSeeder {
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final SqsClient sqs;

    public SqsSeeder(SqsClient sqs) {
        this.sqs = sqs;
    }

    public void send(String queueUrl, Object message, String correlationId) throws JsonProcessingException {
        String body = MAPPER.writeValueAsString(message);
        sqs.sendMessage(request -> request.queueUrl(queueUrl).messageBody(body).messageAttributes(Map.of(
                "eventType", text(message.getClass().getSimpleName()),
                "correlationId", text(correlationId))));
    }

    public void sendRaw(String queueUrl, String body) {
        sqs.sendMessage(request -> request.queueUrl(queueUrl).messageBody(body));
    }

    private static MessageAttributeValue text(String value) {
        return MessageAttributeValue.builder().dataType("String").stringValue(value).build();
    }
}
```

Read the effect through the API that shows it (`shipmentClient` is a `ShipmentClient`); a database probe goes in its place
only for a fact no API shows, when the project's rule file names the case.

```java
@Test
public void Should_PrepareTheShipment_When_TheOrderIsPaid() throws Exception {
    UUID orderId = UUID.randomUUID();

    seeder.send(ordersUrl, new OrderPaid(orderId), orderId.toString());

    await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200)).untilAsserted(() ->
            Assert.assertEquals(shipmentClient.statusOf(orderId), "Ready", "shipment of order " + orderId));
}
```

> `await()` is `org.awaitility.Awaitility.await`. It returns the instant the assertion holds and fails with the last
> status it saw if it never does, so a shipment that ended as `Failed` says so. A bare `Thread.sleep(5000)` standing in
> for "the message probably arrived by now" races the broker.

## Visibility timeout — received-but-not-deleted → redelivery (the peek-lock analogue)

A received message is **invisible**, not gone, for its visibility timeout. If the consumer doesn't
`deleteMessage` before that window elapses, the message becomes visible again and is **redelivered**. This is
SQS's settlement primitive — there's no `complete`/`abandon`. The rule it serves: work is not lost when a worker dies
half way.

The test plays the dead worker. `probe.abandon` receives the message and never deletes it, then calls
`changeMessageVisibility(..., 0)`, which makes it visible at once: no sleeping through the timeout. Only then does the
test start the real worker (`worker`, stopped in `@AfterMethod`):

```java
@Test
public void Should_PrepareTheShipment_When_AnEarlierWorkerDied() throws Exception {
    UUID orderId = UUID.randomUUID();
    seeder.send(ordersUrl, new OrderPaid(orderId), orderId.toString());
    probe.abandon(ordersUrl, Duration.ofSeconds(10));

    worker.start();

    await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200)).untilAsserted(() ->
            Assert.assertEquals(shipmentClient.statusOf(orderId), "Ready", "shipment of order " + orderId));
}
```

To see a redelivery from the queue's side, ask for the system attribute
`MessageSystemAttributeName.APPROXIMATE_RECEIVE_COUNT`: it is 2 or more on a redelivered copy.

## Redrive-policy DLQ assertions

The high-value assertion: **a message that kept failing landed in the DLQ**. With `maxReceiveCount=3` (set in
the base's redrive policy), a message received 3 times without a delete is moved to the DLQ on the **next**
receive attempt (a documented SQS/LocalStack behaviour — the move is triggered by a receive). The running consumer does
those receives; the test seeds the poison message and long-polls the **DLQ**, for long enough to cover three visibility
timeouts. The payload is not JSON, so the probe's raw read is used:

```java
@Test
public void Should_ParkTheMessage_When_ThePayloadIsInvalid() {
    seeder.sendRaw(ordersUrl, "{ not valid order json }");

    String parked = probe.receiveRaw(ordersDlqUrl, Duration.ofSeconds(20));
    Assert.assertEquals(parked, "{ not valid order json }", "payload on the dead-letter queue");
}
```

> With **no consumer in the test**, `probe.abandon` called `maxReceiveCount` times and one more receive cause the same
> move. That proves the redrive policy, which is configuration: use it to find out why a DLQ stays empty, not as a test
> of the suite.

## Standard vs FIFO queues

A **FIFO** queue (`.fifo` suffix, `FifoQueue=true`) guarantees ordering within a `messageGroupId` and
deduplicates within a 5-minute window. Each send must carry a `messageGroupId`, and a `messageDeduplicationId`
unless the queue has `ContentBasedDeduplication=true`, which derives it from the body. The rule that rests on it: a submit
that is retried does not announce the order twice.

```java
public class OrderRetryTest extends SqsTestBase {
    private String fifoUrl;
    private OrderPublisher sut;

    @BeforeClass(alwaysRun = true)
    public void createFifoQueue() {
        fifoUrl = createQueue("orders.fifo", Map.of(
                QueueAttributeName.FIFO_QUEUE, "true",
                QueueAttributeName.CONTENT_BASED_DEDUPLICATION, "true"));
        sut = new OrderPublisher(sqs, fifoUrl);
    }

    @Test
    public void Should_AnnounceTheOrderOnce_When_TheSubmitIsRetried() {
        Order order = Orders.pending().build();

        sut.submit(order);
        sut.submit(order);

        int announced = probe.count(fifoUrl, Duration.ofSeconds(2));
        Assert.assertEquals(announced, 1, "messages for order " + order.id());
    }
}
```

A publisher that puts a send time in the body fails here under content-based deduplication: the two bodies differ. It
needs a `messageDeduplicationId` of its own, such as the order id.

## SNS→SQS fan-out

Publish once to an **SNS topic**; assert each **subscribed SQS queue** received its copy — the topics/
subscriptions analogue. Use `RawMessageDelivery=true` so the queue gets your raw payload, not the SNS JSON
envelope; the base class's `subscribeRaw` does. `OrderEventPublisher` is production code, constructor-injected with the SNS client and the topic ARN.

```java
public class OrderFanOutTest extends SqsTestBase {
    private String fulfilmentUrl;
    private String auditUrl;
    private OrderEventPublisher sut;

    @BeforeClass(alwaysRun = true)
    public void subscribeQueues() {
        fulfilmentUrl = createQueue("fulfilment", Map.of());
        auditUrl = createQueue("audit", Map.of());
        String topicArn = sns.createTopic(request -> request.name("order-events")).topicArn();
        subscribeRaw(topicArn, arnOf(fulfilmentUrl));
        subscribeRaw(topicArn, arnOf(auditUrl));
        sut = new OrderEventPublisher(sns, topicArn);
    }

    @Test
    public void Should_ReachEverySubscriber_When_AnOrderIsPlaced() {
        Order order = Orders.pending().build();

        sut.publishPlaced(order);

        ReceivedMessage<OrderPlaced> toFulfilment = probe.receive(fulfilmentUrl, OrderPlaced.class, Duration.ofSeconds(10));
        ReceivedMessage<OrderPlaced> toAudit = probe.receive(auditUrl, OrderPlaced.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(toFulfilment.body().orderId(), order.id(), "order sent to fulfilment");
        softly.assertEquals(toAudit.body().orderId(), order.id(), "order sent to audit");
        softly.assertAll();
    }
}
```

## Receiving a batch / draining

To assert "exactly N messages were produced", read until the queue has been quiet for a bounded time, then compare the
count. SQS returns **at most 10** messages per receive, and often fewer than the queue holds, so `SqsProbe.count` loops
until a long-poll comes back empty:

```java
int produced = probe.count(ordersUrl, Duration.ofSeconds(2));
Assert.assertEquals(produced, 3, "messages on 'orders'");
```


## Anti-patterns

- **`Thread.sleep(5000)` before receiving / before asserting the side-effect.** Races the broker and the
  consumer; slow and flaky. *Fix:* `receiveMessage` with `waitTimeSeconds` for the receive side (it long-polls,
  max 20s), and **Awaitility** for consumer side-effects.
- **`waitTimeSeconds(0)` (short-polling) in a test.** Short-poll returns immediately, usually empty even when a
  message is in flight, so it races the produce. *Fix:* always set `waitTimeSeconds` (long-poll) — that *is*
  the condition-wait.
- **Receiving but never deleting.** The message stays invisible for the visibility timeout, then redelivers
  into the next test as a "phantom". *Fix:* `deleteMessage(receiptHandle)` every message you've finished with —
  that's the SQS ack — or `purgeQueue` in `@BeforeMethod`.
- **Treating an empty `messages()` list as success.** Empty means nothing arrived in the window — a failed
  produce, not a pass. *Fix:* the probe's `receive` fails, naming the queue and the window; use `count` only where a
  number is the expectation.
- **Expecting the DLQ move after exactly `maxReceiveCount` receives.** SQS moves the message on the *next*
  receive after the count is exceeded. *Fix:* let the SUT consumer fail it, and give the DLQ long-poll a window that
  covers `maxReceiveCount` visibility timeouts.
- **Sharing one queue across parallel test classes.** Competing receivers steal each other's messages. *Fix:*
  a uniquely named queue per class, `purgeQueue` in `@BeforeMethod`, and keep messaging classes out of the same
  TestNG parallel group unless verified isolated.
- **FIFO send without a `messageGroupId`.** The send is rejected. *Fix:* every FIFO send carries a
  `messageGroupId`; supply a `messageDeduplicationId` unless `ContentBasedDeduplication=true`.
- **Hard-coding the endpoint / an AWS access key in an `@Test`.** *Fix:* surface the LocalStack endpoint from
  the base class; for a cloud test account use `DefaultCredentialsProvider` + region from env; never log
  secrets.

## Examples

**End-to-end: a consume → process → republish flow, asserted on the side-message.** The poison case of the same consumer
is the DLQ test above.

```java
public class FulfilmentConsumerTest extends SqsTestBase {

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        probe.purge(ordersUrl);
        probe.purge(shipmentsUrl);
    }

    @Test
    public void Should_AnnounceTheShipment_When_TheOrderIsPaid() throws Exception {
        UUID orderId = UUID.randomUUID();

        seeder.send(ordersUrl, new OrderPaid(orderId), orderId.toString());

        ReceivedMessage<ShipmentReady> ready = probe.receive(shipmentsUrl, ShipmentReady.class, Duration.ofSeconds(10));
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(ready.body().orderId(), orderId, "order the shipment belongs to");
        softly.assertEquals(ready.correlationId(), orderId.toString(), "correlationId attribute");
        softly.assertAll();
    }
}
```

Lifecycle for this test:
1. `@BeforeClass` (in `SqsTestBase`) boots LocalStack once and creates the queues (DLQ + source wired by a
   redrive policy); the clients, the queue URLs, the `SqsSeeder` and the `SqsProbe` are surfaced.
2. `@BeforeMethod` purges the queues so the test starts from empty — tests stay independent and order-free.
3. The test seeds an input message; the running SUT consumer polls `orders` and republishes onto `shipments`; the probe
   **long-polls** the output queue (the condition-wait), deletes what it read, and the test asserts correlation was
   preserved.
4. `@AfterClass` closes the clients and stops the container.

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

- **Eventual consistency = wait on a condition, never a sleep.** `receiveMessage` with `waitTimeSeconds` for
  the receive side (bounded long-poll, max 20s); **Awaitility** for consumer side-effects. **No `Thread.sleep`**
  as an assertion wait. Never short-poll (`waitTimeSeconds(0)`) in a test.
- The SUT's publisher/consumer is **constructor-injected** with the `SqsClient` / queue URL — never a static
  client or an endpoint read inside an `@Test`.
- **Delete (ack) every message you've finished processing** with its `receiptHandle`, or `purgeQueue` in
  `@BeforeMethod`. Never leave an un-deleted message to redeliver into the next test.
- **Independent tests:** uniquely named queue per class **or** `purgeQueue` in `@BeforeMethod`; keep messaging
  classes out of the same parallel group unless verified isolated.
- Assert the **fact**, not the absence: an empty `messages()` list is a *failed* produce, and the probe's `receive` fails
  on it.
- **DLQ via redrive policy:** let the SUT consumer fail the message, then long-poll the DLQ for longer than
  `maxReceiveCount` visibility timeouts. The move comes on the receive after the last allowed one.
- **Close every client** (`sqs.close()` / `sns.close()`); the SDK's network calls are bounded by the
  `waitTimeSeconds` you pass — never block unbounded.
- Local broker = **LocalStack via Testcontainers** (pinned image; queues created in `@BeforeClass`); a cloud
  test account uses `DefaultCredentialsProvider` + region from env, read lazily, never logged.
- Test names `Should_<Outcome>_When_<Condition>`; one behaviour per test, asserted with TestNG's `Assert` or a
  `SoftAssert`; builders for 4+-field payloads; structured logging (SLF4J message templates); no secrets in code.

## Cross-references

- `qa-dotnet:messaging-testing` — the **canonical** stack, .NET 8 / NUnit (`AWSSDK.SQS`:
  `new AmazonSQSClient(creds, new AmazonSQSConfig { ServiceURL })`, `ReceiveMessageAsync(WaitTimeSeconds)`,
  `RedrivePolicy` attribute, `WaitFor.Async` poll, `Testcontainers.LocalStack`). This file is ported from it.
- `qa-typescript:messaging-testing` — same skill, Node 24 + TS (`@aws-sdk/client-sqs`/`client-sns`:
  `new SQSClient({ endpoint })`, `ReceiveMessageCommand({ WaitTimeSeconds: 10 })`, `expect.poll`,
  `@testcontainers/localstack`).
- `references/service-bus.md` (`service-bus`, the **structure this node is ported from**) — Azure Service
  Bus on the emulator; **the `service-bus`-vs-`sqs` boundary**: Service Bus peek-lock + DLQ *sub-queue* vs SQS
  visibility-timeout + redrive-policy *DLQ queue* — same condition-wait discipline, different settlement.
  Kafka (`kafka`, offset-based) and RabbitMQ (`rabbitmq`, AMQP exchanges) close the family.
- `qa-java:db-connection` — the Awaitility poll and seeder/probe split reused for the consumer
  side-effect assertions; the **eventual-consistency lineage** this skill leans on hardest.
- `qa-java:test-login-tokens` — when running against a cloud test account; the
  default-credential-provider-chain + secrets-from-env discipline.
- `qa-java:test-reports` — attach the received message body / DLQ payload to the Allure result.
- `qa-java:test-data-builder` — builders/ObjectMother for message payloads with 4+ fields.
