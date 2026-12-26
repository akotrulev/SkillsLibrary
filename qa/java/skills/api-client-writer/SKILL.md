---
name: api-client-writer
description: Use when creating an API client class ({Resource}Client.java) in a Java API test project. Triggers "write an API client for X". Not for DTOs (api-models).
disable-model-invocation: true
---

# qa-java:api-client-writer

Generator skill. Writes one `{Resource}Client.java` in the project's `clients` package, on the suite's `BaseApiClient`.

The finished form is in [`test-shapes`](../test-shapes/SKILL.md): [`BaseApiClient.java`](../test-shapes/assets/src/test/java/com/example/apitests/clients/BaseApiClient.java) and
[`OrderClient.java`](../test-shapes/assets/src/test/java/com/example/apitests/clients/OrderClient.java). Read both first. A suite with no base client gets the one of
[`api-project-setup`](../api-project-setup/SKILL.md), which adds the trace header and the certificate option, with `ErrorDto`. A suite on Playwright's
`APIRequestContext` takes the same methods over its context from `api-test-author/playwright/references/templates.md`.

## Folder and naming

```
src/test/java/com/example/apitests/clients/
├── BaseApiClient.java
├── TokenProvider.java             ← mints tokens (qa-java:test-login-tokens)
├── OrderClient.java               ← one client per resource
├── AdminOrderClient.java          ← its operator routes, when they are a surface of their own
├── v1/OrderClient.java            ← only while two versions of the API run side by side
└── v2/OrderClient.java
```

- One client per resource, named `{Resource}Client`. Routes of another caller (`/admin/orders`) get a client of their own, because
  they are called with another identity.
- A suite that covers several APIs has one folder per API (`clients/billing/InvoiceClient.java`). The package follows the folder.

## The template

Every endpoint that answers with a body gets **two overloads**. The raw one returns the `Response` unasserted: a refusal test reads it.
The typed one adds `int expectedStatus`, calls the raw one, asserts the status and returns the DTO.

```java
package com.example.apitests.clients;

import com.example.apitests.models.New{Resource}Dto;
import com.example.apitests.models.{Resource}Dto;
import com.example.apitests.models.{Resource}ListDto;
import com.example.apitests.models.{Resource}Query;
import io.restassured.http.ContentType;
import io.restassured.response.Response;

import java.util.UUID;

public final class {Resource}Client extends BaseApiClient {
    private static final String {RESOURCE}S_PATH = "/{basePath}";
    private static final String {RESOURCE}_PATH = "/{basePath}/{id}";

    public {Resource}Client(String token) {
        super(token);
    }

    public Response create(New{Resource}Dto body) {
        return spec().contentType(ContentType.JSON).body(body).post({RESOURCE}S_PATH);
    }

    public {Resource}Dto create(New{Resource}Dto body, int expectedStatus) {
        return read(create(body), expectedStatus, {Resource}Dto.class);
    }

    public Response getById(UUID id) {
        return spec().pathParam("id", id).get({RESOURCE}_PATH);
    }

    public {Resource}Dto getById(UUID id, int expectedStatus) {
        return read(getById(id), expectedStatus, {Resource}Dto.class);
    }

    public Response search({Resource}Query query) {
        return spec().queryParam("status", query.status()).queryParam("page", query.page()).get({RESOURCE}S_PATH);
    }

    public {Resource}ListDto search({Resource}Query query, int expectedStatus) {
        return read(search(query), expectedStatus, {Resource}ListDto.class);
    }

    public Response remove(UUID id) {
        return spec().pathParam("id", id).delete({RESOURCE}_PATH);
    }

    public void remove(UUID id, int expectedStatus) {
        assertStatus(remove(id), expectedStatus);
    }
}
```

Write only the operations a test calls. `BaseApiClient` owns the rest: `spec()` (address, identity header, trace header, report filter, no
redirects), `read` (status, then strict parsing), `assertStatus` and `readError`.

| Operation | Method |
|---|---|
| Create | `create(New{Resource}Dto body)` |
| Read one, or by another key | `getById(UUID id)`, `getBy{Key}(...)` |
| Find with a filter | `search({Resource}Query query)` |
| Change one thing | `change{Field}(id, value)` |
| Replace or patch the whole record | `update(id, body)`, `patch(id, {Resource}ModDto body)` |
| A domain action | its name: `ship(id)`, `refund(id)` |
| Delete | `remove(id, expectedStatus)`; the raw overload too when a test expects a refusal |
| A value a test asserts | what it returns: `totalOf(customerId, expectedStatus)`; the sum or query lives here, not in the test |

- A path is a `private static final String` at the top, named `*_PATH` for what it addresses.
- `pathParam` for a path value, `queryParam` for a query, `body` with a DTO. Never a `Map` and never `Object`: a renamed field then breaks the build, not a run.
- A body that is a bare JSON array is read as `read(response, expectedStatus, OrderDto[].class)`, and the typed overload returns `List.of(...)` of it.
- The client holds one identity, given in the constructor. It never mints a token and never reads the environment: the test class gets the
  token from the token provider and builds the client in `@BeforeClass(alwaysRun = true)`.
- **A malformed body** is sent only for a rule that needs it, by one named method that takes the text:
  `importRaw(String rawJson)`, whose body is `spec().contentType(ContentType.JSON).body(rawJson).post(IMPORTS_PATH)`. A missing or badly formed field
  is the backend's unit test.

## An API key or a custom header

`BaseApiClient` takes the header's name and value; the bearer token is one case of it. A client of an API that authenticates with a key
passes its header:

```java
public final class PartnerOrderClient extends BaseApiClient {
    private static final String ORDERS_PATH = "/partner/orders";

    public PartnerOrderClient(String apiKey) {
        super("X-Api-Key", apiKey);
    }

    public Response create(NewOrderDto order) {
        return spec().contentType(ContentType.JSON).body(order).post(ORDERS_PATH);
    }

    public OrderDto create(NewOrderDto order, int expectedStatus) {
        return read(create(order), expectedStatus, OrderDto.class);
    }
}
```

- **The key comes from the environment, one variable per identity**: `Env.partnerApiKey()` reads `PARTNER_API_KEY`, and
  `Env.otherPartnerApiKey()` the second partner's, for the tests of whose data. The test class passes it: `new PartnerOrderClient(Env.partnerApiKey())`.
  An empty string sends no header, which is the anonymous caller.
- **It is never logged.** The Allure filter hides `Authorization` by itself and knows no other header, so the base client names this one in
  `LogConfig.blacklistHeader`. Keep that line: without it the key is in every report.
- **The route walk sends the same header:** `RouteAccessProbe` passes the name and the key to `super` instead of a token.
- On Playwright the header goes into the request context: `setExtraHTTPHeaders` holds `X-Api-Key` in place of `Authorization`.
- A second fixed header (a tenant id, say) is added to the requests of the client that needs it, not to the base.

## v1 beside v2

While both versions run, each has a client class and a package of its own, with the version in the path constant:

```java
package com.example.apitests.clients.v2;

import com.example.apitests.clients.BaseApiClient;
import com.example.apitests.models.v2.OrderDto;
import io.restassured.response.Response;

import java.util.UUID;

public final class OrderClient extends BaseApiClient {
    private static final String ORDER_PATH = "/v2/orders/{id}";

    public OrderClient(String token) {
        super(token);
    }

    public Response getById(UUID id) {
        return spec().pathParam("id", id).get(ORDER_PATH);
    }

    public OrderDto getById(UUID id, int expectedStatus) {
        return read(getById(id), expectedStatus, OrderDto.class);
    }
}
```

- Never a version argument or field on one client: two versions differ in more than the path sooner or later, and that is a branch.
- **A DTO is copied only when its shape differs** (`models/v2/OrderDto.java`). One both versions answer with stays in `models/`.
- **v1 keeps the tests of the rules it still promises**, not a copy of v2's suite. A rule that lives behind both versions is tested on v2,
  and on v1 only what differs there.
- A test uses one version. The rare rule across both (an order made on v1 is readable on v2) imports one client and writes the other's full
  name, `com.example.apitests.clients.v1.OrderClient`: Java has no import alias.
- An API that takes its version in a header or a query keeps the same two classes; the constant is the version, added to each request.
- Each version with an OpenAPI document of its own gets its own route walk.
- When v1 is switched off, its package, its DTOs and its tests are deleted in one change.

## Trace context

Every request a test sends carries a W3C `traceparent` header with one trace id per test, so a failed test
links to the backend's trace and logs. `BaseApiClient.spec()` adds a REST Assured `TraceparentFilter` once, so every client inherits it;
`BaseApiTest`'s `@AfterMethod` reads the same trace id for the report link. The header goes to the API under
test only, never to a third-party client. Code and the W3C format: [`references/trace-context.md`](references/trace-context.md).

## Rules

The standards this skill's output must meet are the qa-java rule files, not a list here: `qa-java.md` (core) and `qa-java-api.md`. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Generation steps

1. Read the suite's `BaseApiClient` and one existing client, and match them. With an OpenAPI document, take the resource, paths, verbs,
   security scheme and version from it and ask nothing.
2. Without one, ask for the resource, its paths and the operations the tests need, and how the API authenticates.
3. Make sure the DTOs exist in `models/`; if not, run the `api-models` skill first.
4. Write `clients/{Resource}Client.java`, in the version's package when two versions run side by side.
5. Run `./gradlew compileTestJava`: 0 errors, 0 warnings.
6. Confirm the base client sends `traceparent` (`references/trace-context.md`); add it once if it does not.
