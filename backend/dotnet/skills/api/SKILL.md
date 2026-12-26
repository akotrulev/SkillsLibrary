---
name: api
description: Use when starting an ASP.NET Core service or adding endpoints (validation, errors, paging, limits, uploads, webhooks). Triggers "new service", "add an endpoint". Not for JWT setup (auth0, cognito).
disable-model-invocation: true
---

# .NET — HTTP API

An endpoint reads the request, calls one handler and turns the outcome into a status. **Everything a caller can send is limited, and everything open to the public is named.** The handler behind it is a plain injected class (`../pattern-writer/SKILL.md`, "Handler"); its queries are in `../database-code/SKILL.md`.

| Task | Read |
|---|---|
| A new service, or a missing piece of the host | `references/service-skeleton.md`: the whole host, with its tests |
| An outgoing URL from data, a file name, an upload, a webhook, personal data, protected values | `references/secure-coding.md` |
| JWT, policies, tokens for other APIs | `../auth0/SKILL.md` or `../cognito/SKILL.md` |
| `ETag` and `304`, output caching | `../caching/SKILL.md` |
| Timeouts below the request, compression, generated JSON | `../performance/SKILL.md` |
| An amount or a date in a request or response | `../money-and-time/SKILL.md` |
| Several tenants in one service | `../database-code/references/tenancy-and-audit.md` |
| Work after the response, a call to another service | `../concurrency/SKILL.md` |

## Version policy

Read the target framework first. `AddValidation()` is .NET 10; on an older one see "Input". Request timeouts and `IExceptionHandler` exist from .NET 8. The samples are compiled on .NET 10. Never raise a framework version to use one of these.

## Controllers or minimal APIs

**The project already has one: use it, for new endpoints too.** Two styles in one service means two places for errors, filters and versions. A new service uses minimal APIs, which Microsoft recommends for new work. The rules on this page hold for both:

| Here | With controllers |
|---|---|
| `MapGroup("/orders").RequireAuthorization(OrdersPermissions.Read)` | `[Route("orders")]`, `[Authorize(Policy = OrdersPermissions.Read)]` |
| `AddValidation()` | `[ApiController]` answers `400` by itself |
| `Results<Ok<T>, NotFound>` | `ActionResult<T>` with `[ProducesResponseType]` |
| `ConfigureHttpJsonOptions` | `AddControllers().AddJsonOptions(…)`: two separate settings |
| `.WithRequestTimeout(…)` | `[RequestTimeout]` |

## Endpoints

```csharp
public static void MapOrders(this IEndpointRouteBuilder routes)
{
    var orders = routes.MapGroup("/orders").WithTags("Orders");
    orders.MapGet("/", ListAsync).RequireAuthorization(OrdersPermissions.Read);
    orders.MapGet("/{id:guid}", FindAsync).RequireAuthorization(OrdersPermissions.Read).WithName("GetOrder");
    orders.MapPost("/", PlaceAsync).RequireAuthorization(OrdersPermissions.Write);
}
```

```csharp
private static async Task<Results<Ok<OrderListItem>, NotFound>> FindAsync(
    Guid id, ClaimsPrincipal user, GetOrderHandler orders, CancellationToken ct) =>
    await orders.HandleAsync(new GetOrder(user.CustomerId(), id), ct) is { } order
        ? TypedResults.Ok(order)
        : TypedResults.NotFound();
```

- **One file per feature, one method per endpoint.** `Program.cs` holds no route of its own. `OrdersPermissions` holds the names (`"orders:read"`) as constants
- **The customer comes from the token**, and the policy requires that claim, so a token without it is a `403` and not an exception. An order of someone else is a `404`: the query filters by customer and finds nothing
- **An expected outcome is a value, not an exception.** The handler returns null, a bool or an enum; the endpoint picks the status. Exceptions are for what nobody expected
- `Results<…>` puts every answer into the OpenAPI document and lets the compiler check them
- The `CancellationToken` parameter is `RequestAborted`: the client left, or the request ran out of time. Pass it to every call

### Create

```csharp
private static async Task<Results<CreatedAtRoute<PlacedOrder>, ValidationProblem>> PlaceAsync(
    PlaceOrderRequest request, ClaimsPrincipal user, CheckoutHandler checkout, CancellationToken ct) =>
    await checkout.HandleAsync(user.CustomerId(), request, ct) is { } id
        ? TypedResults.CreatedAtRoute(new PlacedOrder(id), "GetOrder", new { id })
        : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Lines"] = ["A product has no price."] });
```

- **The request holds only what the caller decides.** Price, exchange rate, customer and status are not in it: the server looks them up. A request type of its own, never the entity, keeps it that way
- **A create that must not happen twice takes an `Idempotency-Key` header.** A client that got no answer sends again. Store the key with the result, in the transaction of the order, and answer a repeat with that result: the handler, its table and the statuses are in `../concurrency/references/outbox-and-messaging.md`. Without a key, do not tell clients that they may retry

## Input

```csharp
public sealed record PlaceOrderRequest(
    [Required, RegularExpression("^[A-Z]{3}$")] string Currency,
    [Required, Length(1, 100)] IReadOnlyList<PlaceOrderLine> Lines);
```

```csharp
public sealed record PlaceOrderLine(Guid ProductId, [Range(1, 1000)] int Quantity);
```

- **Which validation:** FluentValidation where the project has it. Otherwise `builder.Services.AddValidation()` on .NET 10 or later. On .NET 8 or 9 a minimal API has none of its own: call the validator in an endpoint filter on the group
- **`AddValidation()` must be called in the assembly that holds the endpoints.** A source generator finds the types there and nowhere else. If it finds none, nothing is validated and nothing complains: a test on the rules is the only sign
- It covers the body, nested items and parameters (`[Range(1, 100)] int take`), before the method runs. Errors are named by property: `Currency`, `Lines[0].Quantity`
- **Every list has a maximum length and every number both ends.** An unlimited list is a request that costs what the caller likes
- Rules that need the database belong in the handler, not in an attribute
- A property the type does not have is ignored without a word. To refuse it, set `UnmappedMemberHandling = Disallow`; on an API with clients that is a breaking change

## Errors: one shape

```csharp
services.AddExceptionHandler<UnexpectedErrorHandler>();
return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions.TryAdd("code", CodeOf(context.ProblemDetails)));
```

```csharp
public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
{
    var status = exception is BadHttpRequestException unreadable
        ? unreadable.StatusCode
        : StatusCodes.Status500InternalServerError;
    if (status >= 500)
        logger.LogError(exception, "The request failed with an unexpected error");

    httpContext.Response.StatusCode = status;
    await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext });
    return true;
}
```

- **`UseExceptionHandler()` and `UseStatusCodePages()` together** give every failure this body, also those no endpoint wrote: `401`, `404` for an unknown route, `405`, `413`, `429`, `504`. Without the second one they have no body at all:

```json
{"title":"Not Found","status":404,"traceId":"00-22c86c66ffb2ea019c9d08773d8416ce-6e1746ac4f9a68db-02","code":"not-found"}
```

- **`code` is what clients test**, so it never changes; `title` is for people. An endpoint with a reason of its own states it: `TypedResults.Problem(statusCode: 409, extensions: …)` with `code` = `order-not-pending`
- **`traceId` is written by the framework.** Its middle part is the `TraceId` of the log lines
- **The handler logs, because nobody else does.** From .NET 10 the middleware writes no log and no `error.type` on the request metric once a handler returned `true`, and the tracing does not see the exception either
- `ex.Message` never reaches the caller: it holds host names, SQL and file paths
- `BadHttpRequestException` is the caller's fault: a body that is too large or cannot be read keeps its own status
- A client that left is not an error. The middleware answers `499` and calls no handler

## Lists

```csharp
private static async Task<Ok<OrderPage>> ListAsync(
    ClaimsPrincipal user,
    OrderQueries orders,
    CancellationToken ct,
    PageToken? after = null,
    [Range(1, OrderPages.MaxPageSize)] int take = 50)
{
    var items = after is null
        ? await orders.FirstPageAsync(user.CustomerId(), take, ct)
        : await orders.NextPageAsync(user.CustomerId(), after.Last, take, ct);
    return TypedResults.Ok(OrderPage.Of(items, take));
}
```

```csharp
public static OrderPage Of(IReadOnlyList<OrderListItem> items, int take) =>
    new(items, items.Count < take ? null : new PageToken(new OrderCursor(items[^1].PlacedAt, items[^1].Id)).ToString());
```

- **Keyset, not page numbers:** the token holds the sort values of the last row, and the query continues from there (`../database-code/SKILL.md`, "Keyset pagination")
- A type with a static `TryParse` binds from the query string. A token that cannot be read is a `400` before the method runs. `PageToken` also refuses a number no date can hold, which would otherwise be a `500`
- The token is not a secret and gives no access: the customer filter is in every page query
- `next` is null on the last page. When the number of rows divides evenly, one empty page comes last
- No total count: it reads every row the caller owns. Add one only when a screen needs it
- A filter or sort the caller picks is an enum or a `switch`, each value with its index; never a column name from the request

## Versions and contract

- **No version until a second one exists.** Adding an optional field or a new endpoint is not one (`dotnet-contracts.md`). When a breaking change is needed, the new contract gets `/v2` as a group of its own, the old one stays mapped, and both call the same handlers. `Asp.Versioning.Http` pays off with several versioned groups. A project that already versions keeps its scheme
- **The OpenAPI document comes from the code**: `AddOpenApi()` and `MapOpenApi()` (`Microsoft.AspNetCore.OpenApi`). Never write it by hand beside the code
- **Enums travel by name.** The default is a number, which changes its meaning when someone inserts a value. The skeleton adds `JsonStringEnumConverter`; on a running API that is a breaking change

## Limits

Set on every service, from one validated `LimitsOptions`. The registration is in the skeleton.

| Limit | Default | Set |
|---|---|---|
| Requests per caller | none | `GlobalLimiter`, by user, by address when nobody is signed in |
| Body size | 30,000,000 bytes | `MaxRequestBodySize` = 1 MB. An upload raises it for itself: `.WithMetadata(new RequestSizeLimitAttribute(bytes))` |
| Time for the whole request | none | `AddRequestTimeouts` with a `DefaultPolicy` of 10 s, longer by name for an export |
| Browser origins | none allowed | `WithOrigins`, `https` only, no slash at the end |

```csharp
services.AddOptions<RateLimiterOptions>().Configure<IOptions<LimitsOptions>>((limiter, limits) =>
    limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        RateLimitPartition.GetFixedWindowLimiter(CallerOf(http), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.Value.RequestsPerMinute,
            Window = TimeSpan.FromMinutes(1),
        })));
```

- **The default rejection is `503`.** Set `429`, with `Retry-After`
- **Each replica counts for itself:** three replicas allow three times the number. An exact limit belongs in the gateway
- **Never partition by something the caller writes**, such as a header: each new value is a new, full allowance and takes memory
- **Behind a proxy every caller has the proxy's address** until `UseForwardedHeaders()` runs with the proxy in `KnownProxies` or `KnownIPNetworks`. Without that list any caller can invent an address
- **A timeout only cancels the token.** Code that ignores it runs on. It is off while a debugger is attached. EF's retries count against it
- **CORS protects no API.** It tells browsers which sites may read the answer; `curl` does not ask. `AllowAnyOrigin` is for data that is public anyway

## What is public

The fallback policy closes everything, also what is easily forgotten:

| Route | Who |
|---|---|
| `/health/live`, `/health/ready` | public, no rate limit, 2 seconds |
| `/openapi/v1.json` | mapped in Development only, public there. To serve it elsewhere, leave the policy on |
| A route that does not exist | `401` without a token, `404` with one |
| A webhook | `AllowAnonymous()`, and the signature is its login |

**Live checks nothing; ready checks what the service cannot work without**: the database. A Redis that is only a cache is not in it (`../caching/SKILL.md`), nor is another team's API: its outage would take this service down too.

## Tests

In-process, no request sent:

- **The host starts with complete settings.** This one test finds a missing registration, a singleton that holds a `DbContext`, an endpoint whose handler nobody registered and an invalid option
- The list of public routes equals a literal, and each other route names its policy
- The rules of each request type, the page token against bad input, the error handler, the limiter for two callers

The skeleton has the first two. **A test that sends a request, through `TestServer` too, is the `qa-api-dotnet` peer's**: status codes over the wire, the middleware order, the contract.

## Rules

The standards are the be-dotnet rule files `dotnet-api.md`, `dotnet-contracts.md` and `dotnet-config.md`, plus `dotnet.md`: the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has none (`/be-dotnet:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Find out what is there: controllers or minimal APIs, the error shape, the validation library, the paging and version scheme. Follow them
2. New service: the skeleton first, with its start test green before the first endpoint
3. Write the request and response types with their limits, then the handler, then the endpoint with its policy
4. Name every outcome and its status. Give a new reason its `code`
5. Go through `references/secure-coding.md` when the input is a URL, a file name, a file or a signed message
6. Add the tests above
7. Report: the routes with their policies, what is public and why, the limits chosen, new settings per environment

Read 2026-12-26: Microsoft's pages on minimal APIs, validation, error handling, rate limiting, request timeouts, CORS, health checks, OpenAPI and Kestrel limits; the ASP.NET Core 10 source for the exception, status-code and timeout middleware. The error bodies were seen once on a running copy of the skeleton.
