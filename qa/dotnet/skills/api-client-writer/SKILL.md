---
name: api-client-writer
description: Use when creating an API client class (*Client.cs) in a .NET API test project. Triggers "write an API client for X". Not for DTOs (api-models).
disable-model-invocation: true
---

# qa-dotnet:api-client-writer

Generator skill. Writes one `{Resource}Client.cs` in the project's `ApiTests/Clients/`, on the suite's `BaseApiClient`.

The finished form is in [`test-shapes`](../test-shapes/SKILL.md): [`BaseApiClient.cs`](../test-shapes/assets/Clients/BaseApiClient.cs) and
[`OrderClient.cs`](../test-shapes/assets/Clients/OrderClient.cs). Read both first. A suite with no base client gets that file, with
`ProblemDto`. A suite on Playwright's `APIRequest` takes the same methods over its context from
`api-test-author/playwright/references/templates.md`.

## Folder and naming

```
ApiTests/Clients/
├── BaseApiClient.cs
├── CachedTokenProvider.cs        ← token provider (qa-dotnet:test-login-tokens)
├── OrderClient.cs                ← one client per resource
├── AdminOrderClient.cs           ← its operator routes, when they are a surface of their own
├── V1/OrderClient.cs             ← only while two versions of the API run side by side
└── V2/OrderClient.cs
```

- One client per resource, named `{Resource}Client`. Routes of another caller (`/admin/orders`) get a client of their own, because
  they are called with another identity.
- A suite that covers several APIs has one folder per API (`Clients/Billing/InvoiceClient.cs`). The namespace follows the folder.

## The template

Every endpoint that answers with a body gets **two overloads**. The raw one returns the `RestResponse` unasserted: a refusal test reads
it. The typed one adds `HttpStatusCode expected`, calls the raw one, asserts the status and returns the DTO.

```csharp
using System.Net;
using Example.ApiTests.Models;
using RestSharp;

namespace Example.ApiTests.Clients;

public sealed class {Resource}Client(string token) : BaseApiClient(token)
{
    private const string {Resource}sPath = "/{basePath}";
    private const string {Resource}Path = "/{basePath}/{id}";

    public Task<RestResponse> CreateAsync(New{Resource}Dto body) =>
        SendAsync(new RestRequest({Resource}sPath, Method.Post).AddJsonBody(body));

    public async Task<{Resource}Dto> CreateAsync(New{Resource}Dto body, HttpStatusCode expected) =>
        Read<{Resource}Dto>(await CreateAsync(body), expected);

    public Task<RestResponse> GetAsync(Guid id) =>
        SendAsync(new RestRequest({Resource}Path).AddUrlSegment("id", id));

    public async Task<{Resource}Dto> GetAsync(Guid id, HttpStatusCode expected) =>
        Read<{Resource}Dto>(await GetAsync(id), expected);

    public Task<RestResponse> SearchAsync({Resource}Query query) =>
        SendAsync(new RestRequest({Resource}sPath)
            .AddQueryParameter("status", query.Status)
            .AddQueryParameter("page", query.Page));

    public async Task<{Resource}ListDto> SearchAsync({Resource}Query query, HttpStatusCode expected) =>
        Read<{Resource}ListDto>(await SearchAsync(query), expected);

    public async Task DeleteAsync(Guid id, HttpStatusCode expected) =>
        AssertStatus(await SendAsync(new RestRequest({Resource}Path, Method.Delete).AddUrlSegment("id", id)), expected);
}
```

Write only the operations a test calls. `BaseApiClient` owns the rest: `SendAsync`, `Read<T>` (status, then strict deserializing),
`AssertStatus` and `ReadProblem`.

| Operation | Method |
|---|---|
| Create | `CreateAsync(New{Resource}Dto body)` |
| Read one, or by another key | `GetAsync(Guid id)`, `GetBy{Key}Async(...)` |
| Find with a filter | `SearchAsync({Resource}Query query)` |
| Change one thing | `Change{Field}Async(id, value)` |
| Replace or patch the whole record | `UpdateAsync(id, body)`, `PatchAsync(id, body)` |
| A domain action | its name: `ShipAsync(id)`, `RefundAsync(id)` |
| Delete | `DeleteAsync(id, expected)`; the raw overload too when a test expects a refusal |
| A value a test asserts | what it returns: `GetCustomerTotalAsync(customerId, expected)`; the sum or query lives here, not in the test |

- A path is a `private const string` at the top, named for what it addresses.
- `AddUrlSegment` for a path value, `AddQueryParameter` for a query, `AddJsonBody` with a DTO for a body, never `object`.
- The client holds one identity, given in the constructor. It never mints a token and never reads the environment: the fixture gets the
  token from the token provider, builds the client in `[OneTimeSetUp]` and disposes it in `[OneTimeTearDown]`.
- **A malformed body** is sent only for a rule that needs it, by one named method:
  `SendAsync(new RestRequest(ImportsPath, Method.Post).AddStringBody(rawJson, DataFormat.Json))`. A missing or badly formed field is the
  backend's unit test.

## An API key or a custom header

`BaseApiClient` takes the header's name and value; the bearer token is one case of it. A client of an API that authenticates with a key
passes its header:

```csharp
public sealed class PartnerOrderClient(string apiKey) : BaseApiClient("X-Api-Key", apiKey)
{
    private const string OrdersPath = "/partner/orders";

    public Task<RestResponse> CreateAsync(NewOrderDto order) =>
        SendAsync(new RestRequest(OrdersPath, Method.Post).AddJsonBody(order));

    public async Task<OrderDto> CreateAsync(NewOrderDto order, HttpStatusCode expected) =>
        Read<OrderDto>(await CreateAsync(order), expected);
}
```

- **The key comes from the environment, one variable per identity**: `Env.PartnerApiKey` reads `PARTNER_API_KEY`, and
  `Env.OtherPartnerApiKey` the second partner's, for the tests of whose data. The fixture passes it: `new PartnerOrderClient(Env.PartnerApiKey)`.
  An empty string sends no header, which is the anonymous caller.
- **It is never logged.** The base client's failure message carries the method, path and body, never the headers. Keep it so.
- **The route walk sends the same header:** `RouteAccessProbe` passes the name and the key to its base instead of a token.
- On Playwright the header goes into the context: `ExtraHTTPHeaders` holds `X-Api-Key` in place of `Authorization`.
- A second fixed header (a tenant id, say) is added to the requests of the client that needs it, not to the base.

## v1 beside v2

While both versions run, each has a client class and a folder of its own, with the version in the path constant:

```csharp
namespace Example.ApiTests.Clients.V2;

public sealed class OrderClient(string token) : BaseApiClient(token)
{
    private const string OrderPath = "/v2/orders/{id}";

    public Task<RestResponse> GetAsync(Guid id) =>
        SendAsync(new RestRequest(OrderPath).AddUrlSegment("id", id));

    public async Task<OrderDto> GetAsync(Guid id, HttpStatusCode expected) =>
        Read<OrderDto>(await GetAsync(id), expected);
}
```

- Never a version argument or property on one client: two versions differ in more than the path sooner or later, and that is a branch.
- **A DTO is copied only when its shape differs** (`Models/V2/OrderDto.cs`). One both versions answer with stays in `Models/`.
- **v1 keeps the tests of the rules it still promises**, not a copy of v2's suite. A rule that lives behind both versions is tested on v2,
  and on v1 only what differs there.
- A test uses one version. The rare rule across both (an order made on v1 is readable on v2) names them by alias:
  `using V1OrderClient = Example.ApiTests.Clients.V1.OrderClient;`.
- An API that takes its version in a header or a query keeps the same two classes; the constant is the version, added to each request.
- Each version with an OpenAPI document of its own gets its own route walk.
- When v1 is switched off, its folder, its DTOs and its tests are deleted in one change.

## Trace context

Every request a test sends carries a W3C `traceparent` header with one trace id per test, so a failed test
links to the backend's trace and logs. `BaseApiClient` registers a RestSharp `TraceparentInterceptor` once, so every client inherits it;
`BaseApiTest`'s `[TearDown]` reads the same trace id for the report link. The header goes to the API under
test only, never to a third-party client. Code and the W3C format: [`references/trace-context.md`](references/trace-context.md).

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `automation.md` and `api.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Generation steps

1. Read the suite's `BaseApiClient` and one existing client, and match them. With an OpenAPI document, take the resource, paths, verbs,
   security scheme and version from it and ask nothing.
2. Without one, ask for the resource, its paths and the operations the tests need, and how the API authenticates.
3. Make sure the DTOs exist in `Models/`; if not, run the `api-models` skill first.
4. Write `ApiTests/Clients/{Resource}Client.cs`, in the version's folder when two versions run side by side.
5. Run `dotnet build ApiTests/ApiTests.csproj`: 0 errors, 0 warnings.
6. Confirm the base client sends `traceparent` (`references/trace-context.md`); add it once if it does not.
