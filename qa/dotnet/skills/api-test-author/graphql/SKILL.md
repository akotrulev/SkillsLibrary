---
name: api-tests-graphql
description: Use when writing black-box GraphQL API tests in .NET (NUnit + HttpClient), asserting the data/errors envelope. Triggers "write a GraphQL test for X". Not for REST (api-tests).
disable-model-invocation: true
---

# QA — GraphQL API Test Writer (.NET 8 / NUnit + HttpClient + System.Text.Json)

> **Ported from the canonical `qa-typescript:api-tests-graphql`.** The four ideas and the section order
> are identical; only the runner (NUnit instead of Vitest), the client (`HttpClient`, async-all-the-way), and
> the typing (`System.Text.Json` records + tightened `Assert.That` instead of Zod `parse`) change. See the
> TypeScript file for the family rationale.

Scaffolds black-box API tests in .NET against a deployed **GraphQL** backend. It reuses the **Operation + Client
+ Model + Test** layering of the REST sibling (`qa-dotnet:api-tests`) but adapts every layer to
the one fact that makes GraphQL testing its own discipline: **a GraphQL response is one HTTP 200 carrying a
`{ data, errors }` envelope, and the assertion lives in that envelope, not in `response.StatusCode`.**

> **The discipline this skill encodes** — four ideas that separate a correct GraphQL test from a REST reflex:
>
> 1. **Status is (almost) always 200 — assert on the body's `errors`, not `StatusCode`.** A GraphQL error
>    surfaces as `{ "errors": [...] }` in a `200 OK` body. `Assert.That(response.StatusCode, Is.EqualTo(BadRequest))`
>    is the REST habit and it is **wrong here**. The client returns the raw `{ Data, Errors }` envelope and
>    **never throws** on a GraphQL error; the test decides whether errors were expected. (Transport failures —
>    malformed body, auth middleware rejecting before resolving — *can* be non-200; assert those too, but they're
>    the exception.)
> 2. **`data` and `errors` coexist — assert the whole envelope, both branches.** **Partial success** is a
>    first-class GraphQL outcome: some fields resolve into `Data` while a failing field is `null` with an entry
>    in `Errors` whose `Path` names it. A real test asserts **both** — the fields that resolved *and* the error
>    (its `Path`, its `Extensions.Code`).
> 3. **The response is query-shaped — model the typed `Data` per operation.** You get back **exactly the fields
>    you selected**. So a `Data` record models the *operation's selection set*, not a whole resource. Model the
>    `errors[]` envelope once and reuse it.
> 4. **Pick the operation type deliberately.** A **query** asserts shape + values. A **mutation** asserts the
>    returned payload **and round-trips a read** to prove the change persisted. A **subscription** is a
>    long-lived stream over WebSocket (`graphql-ws`) — that's `qa-dotnet:realtime-stream-testing`; cross-link,
>    don't reimplement.

What gets a test is the rule file `automation.md`'s; what a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

## Decision matrix — operation type → test shape

| Operation | What you're proving | Test shape |
|-----------|---------------------|------------|
| **Query** (read) | The right fields resolve with the right values | `POST { query, variables }` → `ReadData()` (no errors) → field checks |
| **Query — gone or forbidden** | A deleted or another caller's record stays hidden | status **200** → `ReadError()` → its `Code` (`NOT_FOUND`/`FORBIDDEN`) + `Data.<field>` is `null` |
| **Query — partial** | Partial success is handled | one resolved field asserted on `Data` **and** the failing field's error asserted by `Field` |
| **Mutation** (write) | The change happened and persisted | assert the mutation payload → **round-trip a query** → assert the new state is readable |
| **Mutation — refused by a rule** | The rule holds and nothing changed | `ReadError()` with the rule's `Code` (`EMAIL_TAKEN`); `Data` null. A blank field is the backend's unit test |
| **Subscription** (stream) | Server pushes events over time | **not this skill** → `qa-dotnet:realtime-stream-testing` |
| **Introspection** | The schema leaks nothing | query `__type` → a secret field is absent; in prod introspection is **disabled** |
| **Persisted queries (APQ)** | Only registered hashes execute | hash-only → `PERSISTED_QUERY_NOT_FOUND` → register (query+hash) → hash-only now resolves |

## Stack

- .NET 8, C# (nullable reference types enabled)
- **NUnit** (`Assert.That` / `Assert.Multiple` — **no FluentAssertions**)
- **`HttpClient`** for transport — a GraphQL request is a `POST` of `{ query, variables }`; **async all the way**
- **`System.Text.Json`** for (de)serialization — **never Newtonsoft**
- **Allure.NUnit** for reporting; secrets via `ConfigurationLoader` / env, never hardcoded
- Project layout: `ApiTests/Operations/`, `ApiTests/Clients/`, `ApiTests/Models/`, `ApiTests/Tests/`

> **Why `HttpClient` and not Strawberry Shake / a typed GraphQL client?** Generated clients **throw on a
> `GraphQLException` when the response contains `errors`**, which makes the *error path* (idea #2) awkward to
> assert. A black-box test needs the **raw envelope**, errors and all. So the canonical client is a thin
> `HttpClient` wrapper that never throws on GraphQL errors. RestSharp (the REST sibling's client) works too —
> the envelope-returning behavior is what matters, not the transport library.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **Three layers**.

## Partial response — `Data` and `Errors` together (idea #2)

A query selecting several fields can **partially succeed**: the authorized fields resolve, a forbidden/erroring
field comes back `null` with an `Errors[]` entry pointing at its `Path`. Assert **both halves**. `_user` is made in `[SetUp]`.

```csharp
public const string GetUserWithBilling = """
    query GetUserWithBilling($id: ID!) {
      user(id: $id) { id email }
      billingProfile(userId: $id) { plan balanceCents }
    }
    """;

public sealed record UserWithBillingData(UserContact? User, BillingProfile? BillingProfile);
public sealed record UserContact(string Id, string Email);
public sealed record BillingProfile(string Plan, long BalanceCents);

[Test]
public async Task Should_WithholdTheBilling_When_TheCallerLacksTheScope()
{
    GraphQLResponse<UserWithBillingData> response = await _supportClient.GetUserWithBillingAsync(_user.Id);

    GraphQLError error = response.ReadError();
    Assert.Multiple(() =>
    {
        Assert.That(response.Data?.User?.Email, Is.EqualTo(_user.Email), "field the caller may read");
        Assert.That(response.Data?.BillingProfile, Is.Null, "field the caller may not read");
        Assert.That(error.Field, Is.EqualTo("billingProfile"), "field the error names");
        Assert.That(error.Code, Is.EqualTo("FORBIDDEN"), "reason");
    });
}
```

> Asserting only `Data` would pass while the user silently lost their billing data; asserting only `Errors` would
> miss that the rest of the query still worked. Partial success demands both.

## Mutation — assert the payload, then round-trip the read (idea #4)

A mutation returns a payload, but the payload alone doesn't prove the write **persisted**. Assert the returned
object, then query it back.

```csharp
[Test]
public async Task Should_HideTheUser_When_ItIsDeleted()
{
    CreateUserInput input = new($"neo-{Guid.NewGuid():N}@example.com", "Thomas", "Anderson");
    CreateUserData created = (await _userClient.CreateUserAsync(input)).ReadData();

    DeleteUserData deleted = (await _userClient.DeleteUserAsync(created.CreateUser.Id)).ReadData();

    GraphQLError readBack = (await _userClient.GetUserAsync(created.CreateUser.Id)).ReadError();
    Assert.Multiple(() =>
    {
        Assert.That(deleted.DeleteUser, Is.EqualTo(created.CreateUser.Id), "id in the payload");
        Assert.That(readBack.Code, Is.EqualTo("NOT_FOUND"), "reason the user cannot be read back");
    });
}
```

What a test creates and does not delete itself is registered with `Cleanup.Register` and removed in `[TearDown]`: no `try/finally` in the test, no
`try/catch` in the teardown, so a cleanup that fails fails loudly. A refused mutation is in `references/details.md`.

## Introspection — what the schema may not show, and that prod disables it

A single introspection query returns the schema's type system. Two rules live there: no type offers a field nobody may read, and production answers
no introspection at all (a common hardening requirement). That an expected field exists needs no test: every query that selects it shows it.

```csharp
public const string TypeIntrospection = """
    query ($name: String!) { __type(name: $name) { fields { name } } }
    """;

public sealed record IntrospectionData([property: JsonPropertyName("__type")] TypeInfo? Type);
public sealed record TypeInfo(IReadOnlyList<FieldInfo> Fields);
public sealed record FieldInfo(string Name);

[Test]
public async Task Should_OfferNoPasswordHash_When_TheUserTypeIsRead()
{
    IReadOnlyList<string> fields = await _schemaClient.GetFieldNamesAsync("User");

    Assert.That(fields, Is.Not.Empty, "fields of User");
    Assert.That(fields, Does.Not.Contain("passwordHash"), "fields of User");
}

[Test]
public async Task Should_RefuseIntrospection_When_TheServerRunsAsProduction()
{
    GraphQLResponse<IntrospectionData> response = await _productionSchemaClient.IntrospectTypeAsync("User");

    Assert.That(response.ReadError().Code, Is.EqualTo("GRAPHQL_VALIDATION_FAILED"), "reason of the refusal");
}
```

The code is the server's own: this one is Apollo Server's, which also answers `400`, since the operation never ran. `GetFieldNamesAsync` calls
`IntrospectTypeAsync` and returns the names, so the query over the fields stays out of the assertion.

## Persisted queries (Apollo APQ) — only registered hashes execute

APQ sends a **SHA-256 hash** of the operation instead of the full text. A hash the server has not seen answers
`PERSISTED_QUERY_NOT_FOUND`; the full query sent **with** its hash registers it; the hash alone then resolves. The hash is the client's work:

```csharp
public Task<GraphQLResponse<T>> ExecuteByHashAsync<T>(string query, object variables) where T : class =>
    SendAsync<T>(new { variables, extensions = PersistedQuery(query) });

public Task<GraphQLResponse<T>> RegisterAsync<T>(string query, object variables) where T : class =>
    SendAsync<T>(new { query, variables, extensions = PersistedQuery(query) });

private static object PersistedQuery(string query)
{
    string sha256Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(query))).ToLowerInvariant();
    return new { persistedQuery = new { version = 1, sha256Hash } };
}
```

```csharp
[Test]
public async Task Should_RefuseTheHash_When_ItsQueryIsNotRegistered()
{
    string query = UserOperations.UniqueGetUser();

    GraphQLResponse<GetUserData> response = await _persistedClient.ExecuteByHashAsync<GetUserData>(query, new { id = _user.Id });

    Assert.That(response.ReadError().Code, Is.EqualTo("PERSISTED_QUERY_NOT_FOUND"), "reason of the refusal");
}

[Test]
public async Task Should_AnswerTheHash_When_ItsQueryIsRegistered()
{
    string query = UserOperations.UniqueGetUser();
    (await _persistedClient.RegisterAsync<GetUserData>(query, new { id = _user.Id })).ReadData();

    GetUserData data = (await _persistedClient.ExecuteByHashAsync<GetUserData>(query, new { id = _user.Id })).ReadData();

    Assert.That(data.User?.Id, Is.EqualTo(_user.Id), "user read by hash");
}
```

> **The query is new in each test**: `UniqueGetUser()` puts a `Guid` in the operation's name. The server keeps what was registered, so with a fixed
> query the first test passes once and fails on every later run. Hash the **exact** string you send.

## Anti-patterns

- **Asserting `Is.EqualTo(HttpStatusCode.BadRequest)` for a GraphQL error.** GraphQL returns **200**; the error
  is in the body. *Fix:* `response.ReadError()`, then its `Code` and `Field`.
- **A typed client that throws on `errors` (Strawberry Shake / generated-client default).** You can't assert the
  error path if the client already threw. *Fix:* the thin `HttpClient` client returns the raw envelope.
- **Asserting only `Data` (or only `Errors`) on a partial response.** Half the truth. *Fix:* assert the resolved
  field on `Data` **and** the failing field's error by `Field`.
- **String-interpolating input into the query** (`$"{{ user(id: \"{id}\") {{...}} }}"`). Injection risk, breaks
  caching/APQ. *Fix:* always pass `variables` separately.
- **Trusting a mutation's echoed payload as proof of persistence.** *Fix:* round-trip a query and assert state.
- **A `Data` record modelling the whole resource.** GraphQL returns only the **selected** fields. *Fix:* model
  the operation's selection set.
- **`Assert.That(response.Errors, Is.Not.Empty)` and stopping.** "Some error" is not a contract. *Fix:* assert
  the specific `Code` and `Field`.
- **`var`, `Newtonsoft.Json`, FluentAssertions, `Thread.Sleep`, `.Result`/`.Wait()`.** All banned by CLAUDE.md.
  *Fix:* explicit types, `System.Text.Json`, `Assert.That`/`Assert.Multiple`, async-all-the-way.
- **Reaching for this skill for subscriptions.** *Fix:* `qa-dotnet:realtime-stream-testing`.
- **Hardcoding the endpoint / committing the token.** *Fix:* `ConfigurationLoader` / env, read lazily; secrets
  via `qa-dotnet:test-login-tokens`.

## Examples

**End-to-end: a deleted user proves the envelope discipline.** A REST author writes
`Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound))` and the test fails because the server
answered `200`. The GraphQL-correct version reads the one error and asserts its `Code`, `NOT_FOUND` — the status line
carries no signal; the envelope carries all of it.

**Composing with the REST sibling's `ProblemDetails` instinct.** The REST sibling parses `ProblemDetailsDto` on
a 4xx; here the analogue is the `GraphQLError` envelope on a 200 — same "validate the error shape, don't settle
for a status" discipline, different envelope.

## Rules (hard constraints)

- **The gate is the `errors` envelope, not `StatusCode`.** Assert `Status == OK` (it documents the contract) but
  make `ReadData()` (happy: no errors) / `ReadError()` with its `Code` + `Field` (refusal)
  the real gate. The one exception — transport-level auth/parse failures — is pinned explicitly per the
  server's contract.
- **The client never throws on a GraphQL error.** `ExecuteAsync` returns `GraphQLResponse<T>` raw; the test owns
  what counts as failure. **Async all the way** — `await Http.SendAsync(...)`, never `.Result`/`.Wait()`.
- **`Data` and `Errors` asserted together on partial responses** — the resolved field(s) on `Data` **and** the
  failing field's error by `Field`/`Code`.
- **Operations are parameterized — variables passed separately, never interpolated into the query string.**
- **Model the typed `Data` per operation** (selection set) as a record, plus the shared `GraphQLError` envelope.
  Wrap related checks in `Assert.Multiple`; assert specific `Code` + `Field`, never a bare presence.
- **A mutation test round-trips a read** to prove persistence; data created in a test is cleaned up in
  `[TearDown]` (ids tracked as created; no `try/finally` in the test, no `try/catch` in the teardown).
- **NUnit + `System.Text.Json` only** (no FluentAssertions, no Newtonsoft, no `var`). Subscriptions →
  `qa-dotnet:realtime-stream-testing`. Endpoint + token via `ConfigurationLoader`/env, lazy, never logged. No
  `Thread.Sleep`.
