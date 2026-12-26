---
name: test-shapes
description: Use when a Java test needs a finished example to copy (API rule, route walk, BDD, journey). Triggers "show me a finished test". Not for generating a suite (api-tests).
disable-model-invocation: true
---

# Test shapes (Java)

What a finished test looks like, as files of projects that build. Copy the shape, not the domain. The rules behind it
are `qa-java.md`, `qa-java-api.md`, `qa-java-bdd.md` and `qa-java-data.md`: the project's copy in
`.claude/rules/qa-java/`, or the plugin's in [`rules/`](../rules/).

| Shape | File | Shows |
|---|---|---|
| API, a business rule | [`OrderRuleTest.java`](assets/src/test/java/com/example/apitests/tests/OrderRuleTest.java) | The tiers of one rule as `@DataProvider` rows of literals. A refusal: the raw overload, the reason read from the error, the state read back unchanged, both in one `SoftAssert`. |
| API, whose data | [`OrderOwnershipTest.java`](assets/src/test/java/com/example/apitests/tests/OrderOwnershipTest.java) | Two customers, two clients: another customer's order answers `404`. |
| Route access | [`RouteAccessTest.java`](assets/src/test/java/com/example/apitests/tests/RouteAccessTest.java) | One walk per kind of caller in place of a `401` or `403` test per endpoint. See below. |
| BDD scenario and its steps | [`shipped-order.feature`](assets/src/test/resources/features/shipped-order.feature), [`ShippedOrderSteps.java`](assets/src/test/java/com/example/apitests/steps/ShippedOrderSteps.java) | One binding per field. `the operator ships the order` has one annotation and serves `Given` and `When`; it calls [`ShippingFlow`](assets/src/test/java/com/example/apitests/flows/ShippingFlow.java), which holds the sequence. |
| Data check | [`OrderRetentionTest.java`](assets/src/test/java/com/example/apitests/tests/OrderRetentionTest.java) | The exception: a fact no API shows. See below. |
| UI, one screen's rule | [`OrdersTest.java`](../ui-test-author/playwright/assets/OrdersTest.java) | A page object with control components, data seeded through a client, web-first assertions. |
| Journey | [`BookingJourneyTest.java`](../ui-test-author/playwright/assets/BookingJourneyTest.java) | A goal across screens, its steps in the body, the effect read back through the client. |

The API shapes share [`BaseApiClient`](assets/src/test/java/com/example/apitests/clients/BaseApiClient.java) (exact status,
strict deserializing, a token or any other header as the identity), [`OrderClient`](assets/src/test/java/com/example/apitests/clients/OrderClient.java) (raw and typed
overloads) and [`BaseApiTest`](assets/src/test/java/com/example/apitests/support/BaseApiTest.java) (what a test registers is
deleted after a pass; after a failure it is kept and logged). A case id is `@TmsLink`: allure-testng shows a `description` in
place of the test's name. A project scaffolded by `api-project-setup` keeps its own
`Env` and base client, which have what these shapes call.

## The route walk

- [`RouteAccessProbe`](assets/src/test/java/com/example/apitests/access/RouteAccessProbe.java) reads the running service's
  OpenAPI document and sends one request per path and verb, with a random id in each placeholder and no body. A route
  the document leaves out is not walked.
- [`route-access.json`](assets/src/test/resources/route-access.json) is the policy: a path prefix and verbs to the roles
  allowed, the longest prefix deciding, and the routes open by design, each with its reason. A new route needs a line
  there, or the walk fails.
- A finding is any answer but `401` (no token) or `403` (wrong role). A `400` or `404` is one too: the service looked at
  the request before the caller.
- **`noContentType()` stays on the walk's request.** RestAssured gives a `POST` a form content type, and an API that takes
  JSON answers `415` before it looks at the caller.
- **An empty walk fails:** the number of routes walked is asserted not to be zero.
- **Never against production:** a route left open would act on the request. The probe reads `TEST_ENVIRONMENT`, which has
  no default, and refuses a name that starts with `prod`.
- Whose data, a named permission, a hub or socket, and a refusal that must change nothing keep tests of their own.

## The data check

Written only when the project's own rule file names the case, with the reason. The line this shape stands on:

> Database: `orders.deleted_at` is read by `OrderRetentionTest`. A deleted order is kept for audit, and every API answers `404` for it.

## Readable assertions

The query, sum or cast moves behind a name that says what it returns:

```java bad
Assert.assertEquals(orders.stream().map(OrderDto::total).reduce(BigDecimal.ZERO, BigDecimal::add), new BigDecimal("120.50"));
```

```java
BigDecimal customerTotal = orderClient.totalOf(customerId, HttpStatus.SC_OK);
Assert.assertEquals(customerTotal, new BigDecimal("120.50"), "total of customer " + customerId);
```

A check of every row compares the distinct values with the one expected, so an empty result fails too:

```java bad
assertThat(orders).allSatisfy(order -> assertThat(order.status()).isEqualTo("ACTIVE"));
```

```java
Set<String> statuses = orderClient.statusesFor(ACTIVE_FILTER, HttpStatus.SC_OK);
Assert.assertEquals(statuses, Set.of("ACTIVE"), "statuses of the filtered orders: " + statuses);
```

| Bad name | Good name |
|---|---|
| `Should_Return422AndNotCreateTheOrderAndKeepTheStock_When_QuantityIsAboveTheCapForARetailCustomer` | `Should_RefuseTheOrder_When_QuantityIsAboveTheCap` |

TestNG's `Assert`, where it surprises:

- `assertEquals` on two sets fails with the message alone, so the message carries the actual values. On two lists it
  compares order and names the first difference; `assertEqualsNoOrder` ignores order.
- `assertEquals` on `BigDecimal` compares scale: `120.5` is not `120.50`. The literal has the scale the API returns.

## Running them

`API_URL` and `TEST_ENVIRONMENT` are required; the data check also needs `DATABASE_URL`, a JDBC URL:

```bash
./gradlew test cucumberTest
./gradlew databaseTest
```

- `test` runs `testng.xml` without the `database` group, and `databaseTest` runs that group alone.
- `cucumberTest` runs the features on the JUnit Platform, so its steps use JUnit's `Assertions`, expected value first.
- The build turns off Gradle's up-to-date check for test tasks: the service under test is not one of their inputs.
