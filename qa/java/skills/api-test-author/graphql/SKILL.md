---
name: api-tests-graphql
description: Use when writing black-box GraphQL API tests in Java (RestAssured + TestNG), asserting the data/errors envelope. Triggers "write a GraphQL test for X". Not for REST (api-tests).
disable-model-invocation: true
---

# QA — GraphQL API Test Writer (Java 21 / RestAssured + TestNG + Jackson)

> **Ported from the canonical `qa-typescript:api-tests-graphql`.** The four ideas and the section order
> are identical; only the runner (TestNG instead of Vitest), the HTTP client (RestAssured instead of `fetch`),
> and the typing (Jackson records + TestNG assertions instead of Zod `parse`) change. See the TypeScript
> file for the family rationale.

Scaffolds black-box API tests in Java against a deployed **GraphQL** backend. It reuses the **Operation + Client
+ Model + Test** layering of the REST sibling (`qa-java:api-tests`) but adapts every layer to the one fact
that makes GraphQL testing its own discipline: **a GraphQL response is one HTTP 200 carrying a `{ data, errors }`
envelope, and the assertion lives in that envelope, not in the HTTP status.**

> **The discipline this skill encodes** — four ideas that separate a correct GraphQL test from a REST reflex:
>
> 1. **Status is (almost) always 200 — assert on the body's `errors`, not the status code.** A GraphQL error
>    surfaces as `{ "errors": [...] }` in a `200 OK` body. `assertEquals(response.status(), SC_BAD_REQUEST, …)` is
>    the REST habit and it is **wrong here**. The client returns the raw `{ data, errors }` envelope and **never
>    throws** on a GraphQL error; the test decides whether errors were expected. (Transport failures — malformed
>    body, auth middleware rejecting before resolving — *can* be non-200; assert those too, but they're the
>    exception.)
> 2. **`data` and `errors` coexist — assert the whole envelope, both branches.** **Partial success** is a
>    first-class GraphQL outcome: some fields resolve into `data` while a failing field is `null` with an entry
>    in `errors[]` whose `path` names it. A real test asserts **both** — the fields that resolved *and* the error
>    (its `path`, its `extensions.code`).
> 3. **The response is query-shaped — model the typed `data` per operation.** You get back **exactly the fields
>    you selected**. So a `*Data` record models the *operation's selection set*, not a whole resource. Model the
>    `errors[]` envelope once and reuse it.
> 4. **Pick the operation type deliberately.** A **query** asserts shape + values. A **mutation** asserts the
>    returned payload **and round-trips a read** to prove the change persisted. A **subscription** is a
>    long-lived stream over WebSocket (`graphql-ws`) — that's `qa-java:realtime-stream-testing`; cross-link, don't
>    reimplement.

What gets a test is the rule file `qa-java.md`'s; what a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

## Decision matrix — operation type → test shape

| Operation | What you're proving | Test shape |
|-----------|---------------------|------------|
| **Query** (read) | The right fields resolve with the right values | `POST { query, variables }` → `readData()` (no errors) → field checks |
| **Query — gone or forbidden** | A deleted or another caller's record stays hidden | status **200** → `readError()` → its `code()` (`NOT_FOUND`/`FORBIDDEN`) + the field is `null` in `data` |
| **Query — partial** | Partial success is handled | the resolved fields asserted on `data` **and** the failing field's error asserted by `field()` |
| **Mutation** (write) | The change happened and persisted | assert the mutation payload → **round-trip a query** → assert the new state is readable |
| **Mutation — refused by a rule** | The rule holds and nothing changed | `readError()` with the rule's `code()` (`EMAIL_TAKEN`); `data` null. A blank field is the backend's unit test |
| **Subscription** (stream) | Server pushes events over time | **not this skill** → `qa-java:realtime-stream-testing` |
| **Introspection** | The schema leaks nothing | query `__type` → a secret field is absent; in prod introspection is **disabled** |
| **Persisted queries (APQ)** | Only registered hashes execute | hash-only → `PERSISTED_QUERY_NOT_FOUND` → register (query+hash) → hash-only now resolves |

## Stack

- Java 21, Gradle (Kotlin DSL)
- **TestNG** (`org.testng:testng`) — the global default Java runner
- **RestAssured** (`io.rest-assured:rest-assured`) — a GraphQL request is a `POST` of `{ query, variables }`
- **Jackson** (`jackson-databind` + `jackson-datatype-jsr310`) for (de)serialization
- TestNG's `Assert` and `SoftAssert`, the message naming the subject; **Allure TestNG** for reporting
- `org.apache.http.HttpStatus` for status constants; secrets via `Env` (the suite's config class), never hardcoded
- Packages under `src/test/java/com/example/apitests/`: `operations`, `clients`, `models`, `tests`

> **Why RestAssured and not a typed GraphQL client?** Java GraphQL clients (e.g. the
> Netflix DGS client, Apollo Kotlin) **throw when the response contains `errors`**, which makes the *error path*
> (idea #2) awkward to assert. A black-box test needs the **raw envelope**, errors and all. So the canonical
> client POSTs the request via RestAssured and deserializes the full `{ data, errors }` envelope into a record —
> it never throws on a GraphQL error.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **Three layers**.

## Partial response — `data` and `errors` together (idea #2)

A query selecting several fields can **partially succeed**: the authorized fields resolve, a forbidden/erroring
field comes back `null` with an `errors[]` entry pointing at its `path`. Assert **both halves**. `user` is made in `@BeforeMethod`.

```java
public static final String GET_USER_WITH_BILLING = """
        query GetUserWithBilling($id: ID!) {
          user(id: $id) { id email }
          billingProfile(userId: $id) { plan balanceCents }
        }
        """;
```

```java
public record UserWithBillingData(
        @JsonProperty("user") UserContact user,
        @JsonProperty("billingProfile") BillingProfile billingProfile
) {
}

public record UserContact(@JsonProperty("id") String id, @JsonProperty("email") String email) {
}

public record BillingProfile(@JsonProperty("plan") String plan, @JsonProperty("balanceCents") long balanceCents) {
}
```

```java
@Test
public void Should_WithholdTheBilling_When_TheCallerLacksTheScope() {
    GraphQLResponse<UserWithBillingData> response = supportClient.getUserWithBilling(user.id());

    GraphQLError error = response.readError();
    UserContact contact = new UserContact(user.id(), user.email());
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(response.data(), new UserWithBillingData(contact, null), "what the caller may read");
    softly.assertEquals(error.field(), "billingProfile", "field the error names");
    softly.assertEquals(error.code(), "FORBIDDEN", "reason");
    softly.assertAll();
}
```

> Asserting only `data` would pass while the user silently lost their billing data; asserting only `errors` would
> miss that the rest of the query still worked. Partial success demands both.

## Mutation — assert the payload, then round-trip the read (idea #4)

A mutation returns a payload, but the payload alone doesn't prove the write **persisted**. Assert the returned
object, then query it back.

```java
@Test
public void Should_HideTheUser_When_ItIsDeleted() {
    CreateUserInput input = new CreateUserInput("neo-" + UUID.randomUUID() + "@example.com", "Thomas", "Anderson");
    User created = userClient.createUser(input).readData().createUser();

    DeleteUserData deleted = userClient.deleteUser(created.id()).readData();

    GraphQLError readBack = userClient.getUser(created.id()).readError();
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(deleted.deleteUser(), created.id(), "id in the payload");
    softly.assertEquals(readBack.code(), "NOT_FOUND", "reason the user cannot be read back");
    softly.assertAll();
}
```

What a test creates and does not delete itself is registered with `cleanup.register`, which the base test runs in `@AfterMethod(alwaysRun = true)`:
no `try/finally` in the test, no `try/catch` in the teardown, so a cleanup that fails fails loudly. A refused mutation is in `references/details.md`.

## Introspection — what the schema may not show, and that prod disables it

A single introspection query returns the schema's type system. Two rules live there: no type offers a field nobody may read, and production answers
no introspection at all (a common hardening requirement). That an expected field exists needs no test: every query that selects it shows it.

```java
public static final String TYPE_INTROSPECTION = """
        query ($name: String!) { __type(name: $name) { fields { name } } }
        """;
```

```java
public record IntrospectionData(@JsonProperty("__type") TypeInfo type) {
}

public record TypeInfo(@JsonProperty("fields") List<FieldInfo> fields) {
}

public record FieldInfo(@JsonProperty("name") String name) {
}
```

```java
@Test
public void Should_OfferNoPasswordHash_When_TheUserTypeIsRead() {
    List<String> fields = schemaClient.getFieldNames("User");

    Assert.assertFalse(fields.isEmpty(), "User has no fields");
    Assert.assertFalse(fields.contains("passwordHash"), "passwordHash is among the fields of User: " + fields);
}

@Test
public void Should_RefuseIntrospection_When_TheServerRunsAsProduction() {
    GraphQLResponse<IntrospectionData> response = productionSchemaClient.introspectType("User");

    Assert.assertEquals(response.readError().code(), "GRAPHQL_VALIDATION_FAILED", "reason of the refusal");
}
```

The code is the server's own: this one is Apollo Server's, which also answers `400`, since the operation never ran. `getFieldNames` calls
`introspectType` and returns the names, so the query over the fields stays out of the assertion.

## Persisted queries (Apollo APQ) — only registered hashes execute

APQ sends a **SHA-256 hash** of the operation instead of the full text. A hash the server has not seen answers
`PERSISTED_QUERY_NOT_FOUND`; the full query sent **with** its hash registers it; the hash alone then resolves. The hash is the client's work:

```java
public GraphQLResponse<GetUserData> getUserByHash(String query, String id) {
    return send(new GraphQLRequest(null, new UserIdVariables(id), RequestExtensions.persisted(query)), GetUserData.class);
}

public GraphQLResponse<GetUserData> registerGetUser(String query, String id) {
    return send(new GraphQLRequest(query, new UserIdVariables(id), RequestExtensions.persisted(query)), GetUserData.class);
}
```

```java
@Test
public void Should_RefuseTheHash_When_ItsQueryIsNotRegistered() {
    String query = UserOperations.uniqueGetUser();

    GraphQLResponse<GetUserData> response = persistedClient.getUserByHash(query, user.id());

    Assert.assertEquals(response.readError().code(), "PERSISTED_QUERY_NOT_FOUND", "reason of the refusal");
}

@Test
public void Should_AnswerTheHash_When_ItsQueryIsRegistered() {
    String query = UserOperations.uniqueGetUser();
    persistedClient.registerGetUser(query, user.id()).readData();

    GetUserData data = persistedClient.getUserByHash(query, user.id()).readData();

    Assert.assertEquals(data.user(), user, "user read by hash");
}
```

> **The query is new in each test**: `uniqueGetUser()` puts a `UUID` in the operation's name. The server keeps what was registered, so with a fixed
> query the first test passes once and fails on every later run. Hash the **exact** string you send.

## Anti-patterns

- **Asserting `SC_BAD_REQUEST` for a GraphQL error.** GraphQL returns **200**; the error is in
  the body. *Fix:* `response.readError()`, then its `code()` and `field()`.
- **A typed client that throws on `errors` (DGS / Apollo-Kotlin default).** You can't assert the error path if
  the client already threw. *Fix:* the RestAssured client returns the raw envelope.
- **Asserting only `data` (or only `errors`) on a partial response.** Half the truth. *Fix:* assert the resolved
  field on `data` **and** the failing field's error by `field()`.
- **String-interpolating input into the query** (`"{ user(id: \"" + id + "\") {...} }"`). Injection risk, breaks
  caching/APQ. *Fix:* always pass `variables` separately.
- **Trusting a mutation's echoed payload as proof of persistence.** *Fix:* round-trip a query and assert state.
- **A `*Data` record modelling the whole resource.** GraphQL returns only the **selected** fields. *Fix:* model the
  operation's selection set.
- **Asserting that `errors` is not empty, and stopping.** "Some error" is not a contract. *Fix:* assert the
  specific `code()` and `field()`.
- **A `Map<String, Object>` for variables or data.** *Fix:* a record per operation (`qa-java:api-models`); the client returns the typed envelope.
- **`Thread.sleep`.** Banned by CLAUDE.md (and RestAssured is synchronous). Reaching for this skill for
  **subscriptions** → `qa-java:realtime-stream-testing`.
- **Hardcoding the endpoint / committing the token.** *Fix:* `Env`, read lazily; secrets
  via `qa-java:test-login-tokens`.

## Examples

**End-to-end: a not-found query proves the envelope discipline.** A REST author writes
`assertEquals(response.status(), SC_NOT_FOUND, …)` and the test fails because the server answered `200`. The
GraphQL-correct version reads the one error and asserts its `code()`, `NOT_FOUND` — the status line carries no signal; the envelope carries all of it.

**Composing with the REST sibling's `ProblemDetails` instinct.** The REST sibling reads an `ErrorDto`
on a 4xx; here the analogue is the `GraphQLError` envelope on a 200 — same "validate
the error shape, don't settle for a status" discipline, different envelope.

## Rules (hard constraints)

- **The gate is the `errors` envelope, not the status code.** Assert `SC_OK` on a refusal (it documents the contract), but
  make `readData()` (happy: no errors) / `readError()` with its `code()` + `field()` (refusal) the real gate. The one
  exception — transport-level auth/parse failures — is pinned explicitly per the server's contract.
- **The client never throws on a GraphQL error.** It returns `GraphQLResponse<T>` raw; the test owns what counts as failure.
- **`data` and `errors` asserted together on partial responses** — the resolved field(s) on `data` **and** the
  failing field's error by `field()`/`code()`.
- **Operations are parameterized — variables passed in a record of their own, never interpolated into the query string.**
- **Model the typed `data` per operation** (selection set) as a record, plus the shared `GraphQLError` envelope; `data`
  records are strict, envelope types ignore unknowns. Related checks share one `SoftAssert`.
- **A mutation test round-trips a read** to prove persistence; what a test creates is registered with `cleanup`.
- **TestNG + RestAssured + Jackson**; `HttpStatus.SC_*` constants, never raw ints. Subscriptions →
  `qa-java:realtime-stream-testing`. Endpoint + token via `Env`, lazy, never logged. No
  `Thread.sleep`.
