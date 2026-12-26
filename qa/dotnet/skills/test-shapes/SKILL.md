---
name: test-shapes
description: Use when a .NET test needs a finished example to copy (API rule, route walk, BDD, journey). Triggers "show me a finished test". Not for generating a suite (api-tests).
disable-model-invocation: true
---

# Test shapes (.NET)

What a finished test looks like, as files of projects that build with the analyzer set of
[`api-project-setup/references/analyzers.md`](../api-project-setup/references/analyzers.md). Copy the shape, not the
domain. The rules behind it are `automation.md`, `api.md`, `bdd.md` and `db-verification.md`: the project's copy in
`.claude/rules/qa-dotnet/`, or the plugin's in [`rules/`](../rules/).

| Shape | File | Shows |
|---|---|---|
| API, a business rule | [`OrderRuleTests.cs`](assets/Tests/OrderRuleTests.cs) | The tiers of one rule as rows of literals. A refusal: the raw overload, the reason read from the problem, the state read back unchanged. |
| API, whose data | [`OrderOwnershipTests.cs`](assets/Tests/OrderOwnershipTests.cs) | Two customers, two clients: another customer's order answers `404`. |
| Route access | [`RouteAccessTests.cs`](assets/Access/RouteAccessTests.cs) | One walk per kind of caller in place of a `401` or `403` test per endpoint. See below. |
| BDD scenario and its steps | [`ShippedOrder.feature`](assets/Features/ShippedOrder.feature), [`ShippedOrderSteps.cs`](assets/StepDefinitions/ShippedOrderSteps.cs) | One binding per field. `the operator ships the order` carries `[Given]` and `[When]`, and calls [`ShippingFlow`](assets/Flows/ShippingFlow.cs), which holds the sequence. |
| Data check | [`OrderRetentionTests.cs`](assets/Database/OrderRetentionTests.cs) | The exception: a fact no API shows. See below. |
| UI, one screen's rule | [`OrdersTests.cs`](../ui-test-author/playwright/assets/OrdersTests.cs) | A page object with control components, data seeded through a client, web-first assertions. |
| Journey | [`BookingJourneyTests.cs`](../ui-test-author/playwright/assets/BookingJourneyTests.cs) | A goal across screens, its steps in the body, the effect read back through the client. |

The API shapes share [`BaseApiClient`](assets/Clients/BaseApiClient.cs) (the identity's header, exact status, strict deserializing),
[`OrderClient`](assets/Clients/OrderClient.cs) (raw and typed overloads) and
[`BaseApiTest`](assets/Support/BaseApiTest.cs) (what a test registers is deleted after it).

## The route walk

- [`RouteAccessProbe`](assets/Access/RouteAccessProbe.cs) reads the running service's OpenAPI document and sends one
  request per path and verb, with a random id in each placeholder and no body. A route the document leaves out is not walked.
- [`route-access.json`](assets/Access/route-access.json) is the policy: a path prefix and verbs to the roles allowed, the
  longest prefix deciding, and the routes open by design, each with its reason. A new route needs a line there, or the walk fails.
- A finding is any answer but `401` (no token) or `403` (wrong role). A `400` or `404` is one too: the service looked at
  the request before the caller.
- **An empty walk fails:** the number of routes walked is asserted not to be zero.
- **Never against production:** a route left open would act on the request. The probe reads `TEST_ENVIRONMENT`, which has
  no default, and refuses a name that starts with `prod`.
- Whose data, a named permission, a hub or socket, and a refusal that must change nothing keep tests of their own.

## The data check

Written only when the project's own rule file names the case, with the reason. The line this shape stands on:

> Database: `orders.deleted_at` is read by `OrderRetentionTests`. A deleted order is kept for audit, and every API answers `404` for it.

## Readable assertions

The query, sum or cast moves behind a name that says what it returns:

```csharp bad
Assert.That(orders.Where(o => o.CustomerId == id).Sum(o => o.Total), Is.EqualTo(120.50m));
```

```csharp
decimal customerTotal = await orderClient.GetCustomerTotalAsync(id, HttpStatusCode.OK);
Assert.That(customerTotal, Is.EqualTo(120.50m), $"total of customer {id}");
```

A constraint over a collection may stay in the assertion:

```csharp bad
Assert.That(orders.All(o => o.Status == "Active"), Is.True);
```

```csharp
Assert.That(orders, Is.Not.Empty, "filtered orders");
Assert.That(orders, Has.All.Property(nameof(OrderDto.Status)).EqualTo("Active"), "status of the filtered orders");
```

| Bad name | Good name |
|---|---|
| `Should_Return422AndNotCreateTheOrderAndKeepTheStock_When_QuantityIsAboveTheCapForARetailCustomer` | `Should_RefuseTheOrder_When_QuantityIsAboveTheCap` |

## Running them

`API_BASE_URL` and `TEST_ENVIRONMENT` are required; the data check also needs `DATABASE_CONNECTION_STRING`, so a run
without a database leaves its category out:

```bash
dotnet test --filter "TestCategory!=database"
```
