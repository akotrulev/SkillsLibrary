# Rule templates: `qa-dotnet:api-tests`

The rules the files of [`test-shapes`](../../../test-shapes/SKILL.md) do not show, on that project's clients, base class and
flow. Each fixture opens its clients and `_shippingFlow` in `[OneTimeSetUp]`, as `OrderRuleTests` does.

**Contents:** a state change and what it allows next · a deleted record is gone · a filter over reference data · a named permission

## A state change and what it allows next

Two tests: the change is refused in the state that forbids it, and allowed in the one that does not. A flow reaches the state;
the state after the action is read back, not taken from the answer.

```csharp
[Test]
[Category("critical")]
[AllureTms("TC-ORD-010")]
public async Task Should_KeepTheQuantity_When_TheOrderIsShipped()
{
    OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 5 }, HttpStatusCode.Created);
    Cleanup.Register(() => _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));
    await _shippingFlow.PackAndShipAsync(order.Id);

    RestResponse refusal = await _orderClient.ChangeQuantityAsync(order.Id, 6);

    ProblemDto problem = _orderClient.ReadProblem(refusal, HttpStatusCode.Conflict);
    OrderDto unchanged = await _orderClient.GetAsync(order.Id, HttpStatusCode.OK);
    Assert.Multiple(() =>
    {
        Assert.That(problem.Type, Is.EqualTo("order-shipped"), "reason of the refusal");
        Assert.That(unchanged.Quantity, Is.EqualTo(5), "quantity of the shipped order");
    });
}
```

## A deleted record is gone

The proof is the read that follows, not the delete's own `204`.

```csharp
[Test]
[Category("regression")]
[AllureTms("TC-ORD-011")]
public async Task Should_HideTheOrder_When_TheCustomerDeletedIt()
{
    OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 1 }, HttpStatusCode.Created);

    await _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent);

    RestResponse response = await _orderClient.GetAsync(order.Id);
    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), response.Content);
}
```

## A filter over reference data

Only the filter a person finds a record with. The data is curated, named by a constant and never changed (`test-data.md`);
the query comes from the typed builder (`test-data-builder`, "Query-parameter builder").

```csharp
[Test]
[Category("regression")]
[AllureTms("TC-ORD-012")]
public async Task Should_ListOnlyShippedOrders_When_FilteredByStatus()
{
    OrderQuery query = new OrderQueryBuilder().WithStatus(ReferenceOrders.ShippedStatus).Build();

    OrderListDto orders = await _orderClient.SearchAsync(query, HttpStatusCode.OK);

    Assert.That(orders.Data, Is.Not.Empty, "shipped orders in the reference data");
    Assert.That(orders.Data, Has.All.Property(nameof(OrderDto.Status)).EqualTo("Shipped"), "status of the listed orders");
}
```

- The non-empty check comes first and outside `Assert.Multiple`: a constraint over an empty list passes and proves nothing.
- Never `orders.Data[0]` standing for the result, never a loop over it.

## A named permission

The route walk knows roles. A permission that two people of one role hold differently is a rule, with a test of its own: the
refusal, and the state unchanged. `_packingOperatorClient` signs in as an operator without the permission.

```csharp
[Test]
[Category("critical")]
[AllureTms("TC-ORD-013")]
public async Task Should_RefuseTheRefund_When_TheOperatorMayNotRefund()
{
    OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 1 }, HttpStatusCode.Created);
    Cleanup.Register(() => _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

    RestResponse refusal = await _packingOperatorClient.RefundAsync(order.Id);

    OrderDto unchanged = await _orderClient.GetAsync(order.Id, HttpStatusCode.OK);
    Assert.Multiple(() =>
    {
        Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), refusal.Content);
        Assert.That(unchanged.Status, Is.EqualTo("Placed"), "status after the refused refund");
    });
}
```
