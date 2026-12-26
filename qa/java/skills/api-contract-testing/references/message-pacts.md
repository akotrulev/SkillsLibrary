# Message pacts (async CDCT) — Java / Pact-JVM

For event-driven interactions the consumer never makes an HTTP call — it consumes a message off a broker. Pact contracts the **message body + metadata**, not the broker. The consumer test asserts that its real message handler can process a message of the agreed shape; the provider test asserts the code that produces the message emits that shape. The broker (Kafka/SQS/RabbitMQ) is mocked out on both sides — its wiring belongs to `qa/java/skills/messaging-testing`, not here.

Use the V4 async DSL: `@PactTestFor(providerType = ProviderType.ASYNCH)` and the `PactBuilder` (not `PactDslWithProvider`).

### Consumer side — feed the message through the real handler

```java
package com.example.cart.contract;

import au.com.dius.pact.consumer.dsl.PactBuilder;
import au.com.dius.pact.consumer.dsl.PactDslJsonBody;
import au.com.dius.pact.consumer.junit5.PactConsumerTestExt;
import au.com.dius.pact.consumer.junit5.PactTestFor;
import au.com.dius.pact.consumer.junit5.ProviderType;
import au.com.dius.pact.core.model.V4Interaction;
import au.com.dius.pact.core.model.V4Pact;
import au.com.dius.pact.core.model.annotations.Pact;
import com.example.cart.messaging.OrderPaidHandler;
import com.example.cart.messaging.PaidOrder;
import com.example.cart.messaging.PaidOrders;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.extension.ExtendWith;

import java.util.Map;

import static org.junit.jupiter.api.Assertions.assertEquals;

@ExtendWith(PactConsumerTestExt.class)
@PactTestFor(providerName = "orders-service", providerType = ProviderType.ASYNCH)
class OrderPaidConsumerTest {

    @Pact(consumer = "cart-service")
    public V4Pact orderPaidPact(PactBuilder builder) {
        return builder
            .expectsToReceiveMessageInteraction("an OrderPaid event", message -> message
                .withContents(contents -> contents
                    .withMetadata(Map.of("contentType", "application/json", "topic", "order.paid"))
                    .withContent(new PactDslJsonBody()
                        .stringType("orderId", "123")
                        .stringType("customerId", "cus_alice")
                        .integerType("amountMinor", 9999)
                        .stringMatcher("currency", "^[A-Z]{3}$", "EUR")
                        .datetime("paidAt", "yyyy-MM-dd'T'HH:mm:ssXXX"))))
            .toPact();
    }

    @Test
    @PactTestFor(pactMethod = "orderPaidPact")
    void Should_RecordThePayment_When_TheEventArrivesAsAgreed(V4Interaction.AsynchronousMessage message) {
        PaidOrders paidOrders = new PaidOrders();

        new OrderPaidHandler(paidOrders).handle(message.contentsAsString());

        assertEquals(new PaidOrder("123", 9999, "EUR"), paidOrders.find("123"), "payment recorded for order 123");
    }
}
```

- `PaidOrders` is the in-memory form of the store the handler writes to. The assertion is on what the handler recorded: a test that only calls it
  passes when the handler drops the event.
- Assert the message through the **actual handler** the consumer ships — a passing test means "our deserialization + processing works against this shape", which is the only thing worth contracting.
- `eachLike(min)`, `stringType`, `datetime` matchers apply to message bodies exactly as to HTTP bodies.
- Metadata (topic, partition key, `contentType`) is part of the contract — assert it via `message.metadata`.

### Provider side — `@PactVerifyProvider` returns the produced message

```java
package com.example.orders.contract;

import au.com.dius.pact.provider.MessageAndMetadata;
import au.com.dius.pact.provider.PactVerifyProvider;
import au.com.dius.pact.provider.junit5.MessageTestTarget;
import au.com.dius.pact.provider.junit5.PactVerificationContext;
import au.com.dius.pact.provider.junit5.PactVerificationInvocationContextProvider;
import au.com.dius.pact.provider.junitsupport.Provider;
import au.com.dius.pact.provider.junitsupport.loader.PactBroker;
import au.com.dius.pact.provider.junitsupport.loader.PactBrokerConsumerVersionSelectors;
import au.com.dius.pact.provider.junitsupport.loader.SelectorBuilder;
import com.example.orders.events.OrderPaid;
import com.example.orders.events.OrderPaidPublisher;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.TestTemplate;
import org.junit.jupiter.api.extension.ExtendWith;

import java.nio.charset.StandardCharsets;
import java.time.OffsetDateTime;
import java.util.Map;

@Provider("orders-service")
@PactBroker
public class OrderPaidProviderVerificationTest {

    @PactBrokerConsumerVersionSelectors
    public static SelectorBuilder consumerVersions() {
        return new SelectorBuilder().mainBranch().deployedOrReleased();
    }

    @BeforeEach
    void setTarget(PactVerificationContext context) {
        context.setTarget(new MessageTestTarget());
    }

    @TestTemplate
    @ExtendWith(PactVerificationInvocationContextProvider.class)
    void verifyPact(PactVerificationContext context) {
        context.verifyInteraction();
    }

    @PactVerifyProvider("an OrderPaid event")
    public MessageAndMetadata orderPaid() {
        OrderPaid event = new OrderPaid("123", "cus_alice", 9999, "EUR", OffsetDateTime.parse("2026-01-01T12:00:00Z"));
        String body = new OrderPaidPublisher().serialize(event);
        return new MessageAndMetadata(body.getBytes(StandardCharsets.UTF_8), Map.of("topic", OrderPaidPublisher.TOPIC));
    }
}
```

- Provider target is **`MessageTestTarget`**, never `HttpTestTarget`.
- **One verification class per provider name.** HTTP and message interactions of one consumer with `orders-service` share a pact file, and each
  class with `@Provider("orders-service")` gets all of them. Where both kinds exist, `orderPaid()` moves into the HTTP class, and its `setTarget` also
  calls `context.addAdditionalTarget(new MessageTestTarget())`.
- `@PactVerifyProvider("<description>")` matches the consumer's `expectsToReceive(...)` description; what it returns is replayed against the consumer's expected
  body and metadata. Body and topic come from the production publisher, never from a string in the test. A method that returns only a `String` has no
  metadata, so a pact that names a topic fails on it. Pact calls the method by reflection from another package: class and method are `public`.
- State setup (`@State`) works the same as HTTP when the produced message depends on data.
- Publish/verify CI and `can-i-deploy` are identical to the HTTP flow — message pacts go to the same Broker.
