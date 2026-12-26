# Templates: `qa-dotnet:api-tests-playwright`

What changes when the tests of [`test-shapes`](../../../test-shapes/SKILL.md) run on Playwright's HTTP client. The rules, the test
names and bodies, the DTOs, `TeardownRegistry` and `route-access.json` are the shapes' own; the base class is in SKILL.md, "Base class template".

**Contents:** the base client · a client · a fixture · the route walk

## The base client

The one place that reads a status or a body. A failed assertion carries the body; a body that does not fit names the property path.

```csharp
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Example.ApiTests.Models;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.ApiTests.Clients;

public abstract class BaseApiClient(IAPIRequestContext context)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    protected IAPIRequestContext Context { get; } = context;

    public Task<ProblemDto> ReadProblemAsync(IAPIResponse response, HttpStatusCode expected) =>
        ReadAsync<ProblemDto>(response, expected);

    protected static async Task<T> ReadAsync<T>(IAPIResponse response, HttpStatusCode expected)
    {
        await AssertStatusAsync(response, expected);
        string body = await response.TextAsync();
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"{response.Url}: {e.Path} does not fit {typeof(T).Name} ({e.Message}). Body: {body}", e);
        }
    }

    protected static async Task AssertStatusAsync(IAPIResponse response, HttpStatusCode expected) =>
        Assert.That((HttpStatusCode)response.Status, Is.EqualTo(expected), $"{response.Url}: {await response.TextAsync()}");
}
```

## A client

The constructor takes the context, which carries the identity. Raw overload first; the typed one calls it.

```csharp
public sealed class OrderClient(IAPIRequestContext context) : BaseApiClient(context)
{
    private const string OrdersPath = "/orders";

    public Task<IAPIResponse> CreateAsync(NewOrderDto order) =>
        Context.PostAsync(OrdersPath, new() { DataObject = order });

    public async Task<OrderDto> CreateAsync(NewOrderDto order, HttpStatusCode expected) =>
        await ReadAsync<OrderDto>(await CreateAsync(order), expected);

    public Task<IAPIResponse> GetAsync(Guid id) => Context.GetAsync($"{OrdersPath}/{id}");

    public async Task<OrderDto> GetAsync(Guid id, HttpStatusCode expected) =>
        await ReadAsync<OrderDto>(await GetAsync(id), expected);

    public Task<IAPIResponse> ChangeQuantityAsync(Guid id, int quantity) =>
        Context.PutAsync($"{OrdersPath}/{id}/quantity", new() { DataObject = new QuantityDto { Quantity = quantity } });

    public async Task DeleteAsync(Guid id, HttpStatusCode expected) =>
        await AssertStatusAsync(await Context.DeleteAsync($"{OrdersPath}/{id}"), expected);
}
```

## A fixture

One client per identity, opened in `[SetUp]`: a context is per test, its token is cached (`Tokens` holds one provider per
test identity, `test-login-tokens`).

```csharp
[AllureFeature("Orders")]
public sealed class OrderRuleTests : BasePlaywrightApiTest
{
    private OrderClient _ownerOrderClient = null!;
    private OrderClient _otherCustomerOrderClient = null!;

    [SetUp]
    public async Task OpenClients()
    {
        _ownerOrderClient = new OrderClient(await NewContextAsync(await Tokens.Customer.GetAccessTokenAsync()));
        _otherCustomerOrderClient = new OrderClient(await NewContextAsync(await Tokens.OtherCustomer.GetAccessTokenAsync()));
    }

    [Test]
    [Category("critical")]
    [AllureTms("TC-ORD-002")]
    public async Task Should_RefuseTheQuantity_When_ItIsAboveTheCap()
    {
        OrderDto order = await _ownerOrderClient.CreateAsync(new NewOrderDto { Quantity = 5 }, HttpStatusCode.Created);
        Cleanup.Register(() => _ownerOrderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        IAPIResponse refusal = await _ownerOrderClient.ChangeQuantityAsync(order.Id, 21);

        ProblemDto problem = await _ownerOrderClient.ReadProblemAsync(refusal, HttpStatusCode.UnprocessableEntity);
        OrderDto unchanged = await _ownerOrderClient.GetAsync(order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(problem.Type, Is.EqualTo("quantity-cap"), "reason of the refusal");
            Assert.That(unchanged.Quantity, Is.EqualTo(5), "quantity after the refusal");
        });
    }

    [Test]
    [Category("critical")]
    [AllureTms("TC-ORD-003")]
    public async Task Should_HideTheOrder_When_ItBelongsToAnotherCustomer()
    {
        OrderDto order = await _ownerOrderClient.CreateAsync(new NewOrderDto { Quantity = 1 }, HttpStatusCode.Created);
        Cleanup.Register(() => _ownerOrderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        IAPIResponse response = await _otherCustomerOrderClient.GetAsync(order.Id);

        HttpStatusCode status = (HttpStatusCode)response.Status;
        Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound), await response.TextAsync());
    }
}
```

The deletion is registered on the line after the create, so a failing assertion still leaves nothing behind. The base
teardown runs it before it disposes the contexts.

## The route walk

`Access/` of the shapes, with three changes: `RouteAccessProbe` takes the context of its caller, `ApiRoute.Verb` is the verb as text, and
the probe sends and reads through the context:

```csharp
IAPIResponse response = await Context.FetchAsync(route.Url, new() { Method = route.Verb });
HttpStatusCode status = (HttpStatusCode)response.Status;
```

The base class sets `MaxRedirects = 0`, so a redirect to a sign-in page is seen as the `302` it is, not as the page's `200`.
