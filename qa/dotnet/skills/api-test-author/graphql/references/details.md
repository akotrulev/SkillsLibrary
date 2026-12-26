# Deep-dive details — `qa-dotnet:api-tests-graphql`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Three layers

### 1. Operation — `ApiTests/Operations/UserOperations.cs`

Operations are **parameterized documents**: variable values live in a separate object passed as `variables`,
**never interpolated into the query string** (interpolation invites injection and defeats server-side query
caching / APQ). `UniqueGetUser` is for the persisted-query tests only, which need a query the server has never seen.

```csharp
namespace ApiTests.Operations;

public static class UserOperations
{
    public const string GetUser = """
        query GetUser($id: ID!) {
          user(id: $id) {
            id
            email
            firstName
            lastName
          }
        }
        """;

    public const string CreateUser = """
        mutation CreateUser($input: CreateUserInput!) {
          createUser(input: $input) {
            id
            email
            firstName
            lastName
          }
        }
        """;

    public const string DeleteUser = """
        mutation DeleteUser($id: ID!) {
          deleteUser(id: $id)
        }
        """;

    public static string UniqueGetUser() => $$"""
        query GetUser{{Guid.NewGuid():N}}($id: ID!) { user(id: $id) { id email firstName lastName } }
        """;
}
```

### 2. Client — `ApiTests/Clients/GraphQLBaseClient.cs` + `UserGraphQLClient.cs`

`ExecuteAsync` POSTs `{ query, variables }` and **always returns the raw `GraphQLResponse<T>`** — it never throws on a GraphQL error, because the
test decides whether errors are expected. What it does throw on is a body that is not an envelope, with the body in the message. An empty body, as
middleware sends with a `401`, leaves the status for the test to read.

```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiTests.Models;

namespace ApiTests.Clients;

public abstract class GraphQLBaseClient(string token)
{
    private static readonly HttpClient Http = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected Task<GraphQLResponse<T>> ExecuteAsync<T>(string query, object? variables = null) where T : class =>
        SendAsync<T>(new { query, variables });

    protected async Task<GraphQLResponse<T>> SendAsync<T>(object payload) where T : class
    {
        using HttpRequestMessage request = new(HttpMethod.Post, ConfigurationLoader.GraphQLEndpoint)
        {
            Content = JsonContent.Create(payload),
        };
        if (token.Length > 0)
        {
            request.Headers.Authorization = new("Bearer", token);
        }

        using HttpResponseMessage response = await Http.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        GraphQLEnvelope<T> envelope = body.Length > 0 ? ReadEnvelope<T>(body) : new(null, null);
        return new GraphQLResponse<T>(response.StatusCode, envelope.Data, envelope.Errors ?? []);
    }

    private static GraphQLEnvelope<T> ReadEnvelope<T>(string body) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<GraphQLEnvelope<T>>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"No GraphQL envelope of {typeof(T).Name} at '{e.Path}': {body}", e);
        }
    }
}
```

The client holds one identity, given in the constructor; an empty token is the anonymous caller.

```csharp
using ApiTests.Models;
using ApiTests.Operations;

namespace ApiTests.Clients;

public sealed class UserGraphQLClient(string token) : GraphQLBaseClient(token)
{
    public Task<GraphQLResponse<GetUserData>> GetUserAsync(string id) =>
        ExecuteAsync<GetUserData>(UserOperations.GetUser, new { id });

    public Task<GraphQLResponse<CreateUserData>> CreateUserAsync(CreateUserInput input) =>
        ExecuteAsync<CreateUserData>(UserOperations.CreateUser, new { input });

    public Task<GraphQLResponse<DeleteUserData>> DeleteUserAsync(string id) =>
        ExecuteAsync<DeleteUserData>(UserOperations.DeleteUser, new { id });
}
```

### 3. Models — `ApiTests/Models/`

Records (immutability preferred). `GraphQLEnvelope` is the body as it arrives, `GraphQLResponse` is what the client hands the test, with the HTTP
status folded in.

```csharp
using System.Net;
using System.Text.Json;

namespace ApiTests.Models;

public sealed record GraphQLEnvelope<T>(T? Data, IReadOnlyList<GraphQLError>? Errors) where T : class;

public sealed record GraphQLResponse<T>(HttpStatusCode Status, T? Data, IReadOnlyList<GraphQLError> Errors) where T : class
{
    public T ReadData() => Errors.Count == 0 && Data is not null
        ? Data
        : throw new InvalidOperationException($"Expected data without errors, got {Status}: {string.Join("; ", Errors)}");

    public GraphQLError ReadError() => Errors.Count == 1
        ? Errors[0]
        : throw new InvalidOperationException($"Expected one error, got {Errors.Count} and {Status}: {string.Join("; ", Errors)}");
}

public sealed record GraphQLError(string Message, IReadOnlyList<JsonElement>? Path, GraphQLErrorExtensions? Extensions)
{
    public string Code => Extensions?.Code ?? string.Empty;

    public string Field => string.Join('.', Path ?? []);
}

public sealed record GraphQLErrorExtensions(string? Code);
```

- **`ReadData()` is the gate of a happy path**: errors, or no data, fail the test there, with every error in the message. `ReadError()` is the
  gate of a refusal.
- A `path` mixes field names and list indexes, so its items arrive as `JsonElement`. Compared with a `string` they are never equal; `Field`
  joins them (`users.0.email`).

The per-operation records model the **selection set**, no more. `user` is nullable in the schema (a user that is not there is `null` plus an
error); a mutation's payload is not, so a refused mutation makes the whole of `data` null:

```csharp
namespace ApiTests.Models;

public sealed record User(string Id, string Email, string FirstName, string LastName);

public sealed record GetUserData(User? User);

public sealed record CreateUserData(User CreateUser);

public sealed record DeleteUserData(string DeleteUser);

public sealed record CreateUserInput(string Email, string FirstName, string LastName);
```

### 4. Test — `ApiTests/Tests/UserGraphQLTests.cs`

The fixture and `Cleanup` are those of [`test-shapes`](../../../test-shapes/SKILL.md). The status is asserted, `200` for a refusal too, but the
**envelope** is the gate.

```csharp
using System.Net;
using Allure.NUnit.Attributes;
using ApiTests.Clients;
using ApiTests.Models;
using ApiTests.Support;
using NUnit.Framework;

namespace ApiTests.Tests;

[AllureFeature("Users")]
public sealed class UserGraphQLTests : BaseApiTest
{
    private UserGraphQLClient _userClient = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _userClient = new UserGraphQLClient(await tokens.GetTokenAsync(TokenProvider.Olga));
    }

    [Test]
    public async Task Should_RefuseTheAccount_When_TheEmailIsTaken()
    {
        CreateUserInput input = new($"neo-{Guid.NewGuid():N}@example.com", "Thomas", "Anderson");
        CreateUserData owner = (await _userClient.CreateUserAsync(input)).ReadData();
        Cleanup.Register(async () => (await _userClient.DeleteUserAsync(owner.CreateUser.Id)).ReadData());

        GraphQLResponse<CreateUserData> refusal = await _userClient.CreateUserAsync(input);

        GraphQLError error = refusal.ReadError();
        Assert.Multiple(() =>
        {
            Assert.That(refusal.Status, Is.EqualTo(HttpStatusCode.OK), "status of a refused mutation");
            Assert.That(error.Code, Is.EqualTo("EMAIL_TAKEN"), "reason of the refusal");
            Assert.That(error.Field, Is.EqualTo("createUser"), "field that failed");
            Assert.That(refusal.Data, Is.Null, "payload of a refused mutation");
        });
    }

    [Test]
    public async Task Should_FreeTheEmail_When_TheUserIsDeleted()
    {
        CreateUserInput input = new($"neo-{Guid.NewGuid():N}@example.com", "Thomas", "Anderson");
        CreateUserData first = (await _userClient.CreateUserAsync(input)).ReadData();
        (await _userClient.DeleteUserAsync(first.CreateUser.Id)).ReadData();

        CreateUserData second = (await _userClient.CreateUserAsync(input)).ReadData();
        Cleanup.Register(async () => (await _userClient.DeleteUserAsync(second.CreateUser.Id)).ReadData());

        Assert.That(second.CreateUser.Email, Is.EqualTo(input.Email), "email of the second account");
    }
}
```

### Who may call

- **No test per operation for a missing token, and none for an unknown id or a blank field**: the backend's unit tests hold the last two, and one
  endpoint needs one anonymous test. The route walk sees a GraphQL API as a single route, so it says nothing about the fields behind it.
- **That one test pins how your server refuses**, the one place a GraphQL response legitimately varies its HTTP status: middleware may answer
  `401` before any resolver runs, or the schema answers `200` with `UNAUTHENTICATED` in `errors[]`. Assert the one your server does, never both
  behind a branch.
- **Whose data and which permission** keep tests of their own, one per decision, since every field can hold one: the partial response in
  `SKILL.md` is such a test.
