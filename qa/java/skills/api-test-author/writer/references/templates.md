# Rule templates: `qa-java:api-tests`

The rules the files of [`test-shapes`](../../../test-shapes/SKILL.md) do not show, on that project's clients, base class and
flow. Each class opens its clients and its `shippingFlow` in `@BeforeClass(alwaysRun = true)`, as `OrderRuleTest` does.

**Contents:** a state change and what it allows next · a deleted record is gone · a filter over reference data · a named permission · a body that must be refused as sent

## A state change and what it allows next

Two tests: the change is refused in the state that forbids it, and allowed in the one that does not. A flow reaches the state;
the state after the action is read back, not taken from the answer.

```java
@Test(groups = {"orders", "critical"})
@TmsLink("TC-ORD-010")
public void Should_KeepTheQuantity_When_TheOrderIsShipped() {
    OrderDto order = orderClient.create(new NewOrderDto(5), HttpStatus.SC_CREATED);
    cleanup.register("order " + order.id(), () -> orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));
    shippingFlow.packAndShip(order.id());

    Response refusal = orderClient.changeQuantity(order.id(), 6);

    ErrorDto error = orderClient.readError(refusal, HttpStatus.SC_CONFLICT);
    OrderDto unchanged = orderClient.getById(order.id(), HttpStatus.SC_OK);
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(error.type(), "order-shipped", "reason of the refusal");
    softly.assertEquals(unchanged.quantity(), 5, "quantity of the shipped order");
    softly.assertAll();
}
```

## A deleted record is gone

The proof is the read that follows, not the delete's own `204`.

```java
@Test(groups = {"orders", "regression"})
@TmsLink("TC-ORD-011")
public void Should_HideTheOrder_When_TheCustomerDeletedIt() {
    OrderDto order = orderClient.create(new NewOrderDto(1), HttpStatus.SC_CREATED);

    orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT);

    Response response = orderClient.getById(order.id());
    Assert.assertEquals(response.statusCode(), HttpStatus.SC_NOT_FOUND, "status, with body " + response.asString());
}
```

## A filter over reference data

Only the filter a person finds a record with. The data is curated and never changed (`qa-java-data.md`); the query comes from
the typed builder (`test-data-builder`, "Query parameters").

```java
@Test(groups = {"orders", "regression"})
@TmsLink("TC-ORD-012")
public void Should_ListOnlyShippedOrders_When_FilteredByStatus() {
    OrderQuery shippedOrders = OrderQuery.builder().status("Shipped").build();

    Set<String> statuses = orderClient.statusesFor(shippedOrders, HttpStatus.SC_OK);

    Assert.assertEquals(statuses, Set.of("Shipped"), "status of the listed orders: " + statuses);
}
```

The client reduces the list to its distinct values:

```java
public Set<String> statusesFor(OrderQuery query, int expectedStatus) {
    OrderDto[] orders = read(search(query), expectedStatus, OrderDto[].class);
    return Arrays.stream(orders).map(OrderDto::status).collect(Collectors.toSet());
}
```

- An empty result gives an empty set, which is not the expected one, so it fails: no separate check for a row.
- Never the first row standing for the result, never a loop over it.

## A named permission

The route walk knows roles. A permission that two people of one role hold differently is a rule, with a test of its own: the
refusal, and the state unchanged. `packingOperatorClient` signs in as an operator without the permission.

```java
@Test(groups = {"orders", "critical"})
@TmsLink("TC-ORD-013")
public void Should_RefuseTheRefund_When_TheOperatorMayNotRefund() {
    OrderDto order = orderClient.create(new NewOrderDto(1), HttpStatus.SC_CREATED);
    cleanup.register("order " + order.id(), () -> orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));

    Response refusal = packingOperatorClient.refund(order.id());

    OrderDto unchanged = orderClient.getById(order.id(), HttpStatus.SC_OK);
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(refusal.statusCode(), HttpStatus.SC_FORBIDDEN, "status, with body " + refusal.asString());
    softly.assertEquals(unchanged.status(), "Placed", "status after the refused refund");
    softly.assertAll();
}
```

## A body that must be refused as sent

A few rules are about the body itself, such as a payment notice whose signature no longer matches it. The client gets one method,
named for what it sends, that takes the text as it is:

```java
public Response sendSigned(String notice, String signature) {
    return spec().contentType(ContentType.JSON).header("X-Signature", signature).body(notice).post(NOTICES_PATH);
}
```

Never an untyped map beside it. JSON that does not parse, an extra property or a missing one is a field check, which the service's unit
tests prove.
