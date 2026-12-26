# Templates: `qa-java:api-tests-playwright`

What changes when the tests of [`test-shapes`](../../../test-shapes/SKILL.md) run on Playwright's HTTP client. The rules, the test
names and bodies, the DTOs, `TeardownRegistry` and `route-access.json` are the shapes' own; the base class is in SKILL.md, "Base class template".

**Contents:** the base client · a client · a test class · the route walk

## The base client

The one place that writes a body and reads a status or a response. A failed assertion carries the body; a body that does not fit
names the property path.

```java
package com.example.apitests.clients;

import com.example.apitests.models.ErrorDto;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.json.JsonMapper;
import com.fasterxml.jackson.datatype.jsr310.JavaTimeModule;
import com.microsoft.playwright.APIRequestContext;
import com.microsoft.playwright.APIResponse;
import com.microsoft.playwright.options.RequestOptions;
import io.qameta.allure.Allure;
import io.qameta.allure.AttachmentOptions;
import org.testng.Assert;

public abstract class BaseApiClient {
    public static final int HTTP_UNPROCESSABLE_ENTITY = 422;

    protected static final ObjectMapper MAPPER = JsonMapper.builder()
            .addModule(new JavaTimeModule())
            .enable(DeserializationFeature.FAIL_ON_UNKNOWN_PROPERTIES)
            .build();

    protected final APIRequestContext context;

    protected BaseApiClient(APIRequestContext context) {
        this.context = context;
    }

    public ErrorDto readError(APIResponse response, int expectedStatus) {
        return read(response, expectedStatus, ErrorDto.class);
    }

    protected static RequestOptions json(Object body) {
        try {
            return RequestOptions.create().setHeader("Content-Type", "application/json").setData(MAPPER.writeValueAsBytes(body));
        } catch (JsonProcessingException e) {
            throw new IllegalArgumentException("Cannot write " + body.getClass().getSimpleName() + " as JSON", e);
        }
    }

    protected static <T> T read(APIResponse response, int expectedStatus, Class<T> type) {
        assertStatus(response, expectedStatus);
        String body = response.text();
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            Allure.attachment("unparsed response", "application/json", body, AttachmentOptions.withFileExtension("json"));
            throw new AssertionError(response.url() + " does not match " + type.getSimpleName() + ": " + e.getMessage() + "\nPayload: " + body, e);
        }
    }

    protected static void assertStatus(APIResponse response, int expectedStatus) {
        Assert.assertEquals(response.status(), expectedStatus, "status of " + response.url() + ", with body " + response.text());
    }
}
```

- **`json` writes the body with the suite's mapper.** `setData(dto)` would hand the record to Playwright's Gson, which ignores
  `@JsonProperty`: a component named differently from its property is sent under the wrong name, and nothing says so.
- `HttpURLConnection` has the status constants but none for `422` or `429`: the base client declares the ones the suite needs.
- A body that must be refused as sent (a signature that no longer matches) goes out as bytes, from one named client method:
  `setHeader("Content-Type", "application/json").setData(notice.getBytes(StandardCharsets.UTF_8))`. As a `String` under a JSON
  content type, text that does not parse would be quoted into a JSON string first.

## A client

The constructor takes the context, which carries the identity. Raw overload first; the typed one calls it.

```java
public final class OrderClient extends BaseApiClient {
    private static final String ORDERS_PATH = "/orders";
    private static final String ORDER_PATH = "/orders/%s";
    private static final String QUANTITY_PATH = "/orders/%s/quantity";

    public OrderClient(APIRequestContext context) {
        super(context);
    }

    public APIResponse create(NewOrderDto order) {
        return context.post(ORDERS_PATH, json(order));
    }

    public OrderDto create(NewOrderDto order, int expectedStatus) {
        return read(create(order), expectedStatus, OrderDto.class);
    }

    public APIResponse getById(UUID id) {
        return context.get(ORDER_PATH.formatted(id));
    }

    public OrderDto getById(UUID id, int expectedStatus) {
        return read(getById(id), expectedStatus, OrderDto.class);
    }

    public APIResponse changeQuantity(UUID id, int quantity) {
        return context.put(QUANTITY_PATH.formatted(id), json(new QuantityDto(quantity)));
    }

    public APIResponse remove(UUID id) {
        return context.delete(ORDER_PATH.formatted(id));
    }

    public void remove(UUID id, int expectedStatus) {
        assertStatus(remove(id), expectedStatus);
    }
}
```

## A test class

One client per identity, opened in `@BeforeClass` from a context of its own. `TokenProvider` is the shapes' own, on a context without a token.

```java
@Feature("Orders")
public class OrderRuleTest extends BaseApiTest {
    private OrderClient ownerOrderClient;
    private OrderClient otherCustomerOrderClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        TokenProvider tokens = new TokenProvider(newContext(""));
        ownerOrderClient = new OrderClient(newContext(tokens.tokenFor(TokenProvider.ANA)));
        otherCustomerOrderClient = new OrderClient(newContext(tokens.tokenFor(TokenProvider.BORIS)));
    }

    @Test(groups = {"orders", "critical"})
    @TmsLink("TC-ORD-002")
    public void Should_RefuseTheQuantity_When_ItIsAboveTheCap() {
        OrderDto order = ownerOrderClient.create(new NewOrderDto(5), HttpURLConnection.HTTP_CREATED);
        cleanup.register("order " + order.id(), () -> ownerOrderClient.remove(order.id(), HttpURLConnection.HTTP_NO_CONTENT));

        APIResponse refusal = ownerOrderClient.changeQuantity(order.id(), 21);

        ErrorDto error = ownerOrderClient.readError(refusal, BaseApiClient.HTTP_UNPROCESSABLE_ENTITY);
        OrderDto unchanged = ownerOrderClient.getById(order.id(), HttpURLConnection.HTTP_OK);
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(error.type(), "quantity-cap", "reason of the refusal");
        softly.assertEquals(unchanged.quantity(), 5, "quantity after the refusal");
        softly.assertAll();
    }

    @Test(groups = {"orders", "critical"})
    @TmsLink("TC-ORD-003")
    public void Should_HideTheOrder_When_ItBelongsToAnotherCustomer() {
        OrderDto order = ownerOrderClient.create(new NewOrderDto(1), HttpURLConnection.HTTP_CREATED);
        cleanup.register("order " + order.id(), () -> ownerOrderClient.remove(order.id(), HttpURLConnection.HTTP_NO_CONTENT));

        APIResponse response = otherCustomerOrderClient.getById(order.id());

        Assert.assertEquals(response.status(), HttpURLConnection.HTTP_NOT_FOUND, "status, with body " + response.text());
    }
}
```

The deletion is registered on the line after the create. The base class runs it after each test, and closes the contexts after the class.

## The route walk

`access/` of the shapes, with two changes: `RouteAccessProbe` takes the context of its caller, and it sends through it:

```java
int status = context.fetch(route.url(), RequestOptions.create().setMethod(route.verb())).status();
```

A request without a body carries no content type here, so `noContentType()` has no counterpart. The base class sets `setMaxRedirects(0)`, so
a redirect to a sign-in page is seen as the `302` it is, not as the page's `200`.
