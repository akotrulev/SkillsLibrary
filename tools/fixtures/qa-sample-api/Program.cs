using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

const int QuantityCap = 20;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrEmpty(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls("http://127.0.0.1:0");
}

builder.Services.AddOpenApi();
builder.Services.AddSingleton<OrderStore>();
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddAuthentication("Token").AddScheme<AuthenticationSchemeOptions, TokenHandler>("Token", null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("customer", policy => policy.RequireRole("customer"))
    .AddPolicy("operator", policy => policy.RequireRole("operator"));

WebApplication app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();

app.MapGet("/health", () => TypedResults.Ok(new { status = "up" }));
app.MapPost("/test-tokens/{caller}", Results<Ok<AccessToken>, NotFound> (string caller, TokenStore tokens) =>
    tokens.Issue(caller) is { } token ? TypedResults.Ok(new AccessToken(token)) : TypedResults.NotFound());

RouteGroupBuilder orders = app.MapGroup("/orders").RequireAuthorization("customer");
orders.MapGet("/", (ClaimsPrincipal caller, OrderStore store) => store.OwnedBy(caller.Identity!.Name!));
orders.MapPost("/", (NewOrder body, ClaimsPrincipal caller, OrderStore store) => QuantityProblem(body.Quantity)
    ?? Results.Created((string?)null, store.Save(new Order(Guid.NewGuid(), caller.Identity!.Name!, body.Quantity, body.DeliveryNote, "Placed"))));
orders.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal caller, OrderStore store) => WithOwnOrder(id, caller, store, Results.Ok));
orders.MapDelete("/{id:guid}", (Guid id, ClaimsPrincipal caller, OrderStore store) => WithOwnOrder(id, caller, store, order =>
{
    store.Remove(order.Id);
    return Results.NoContent();
}));
orders.MapPut("/{id:guid}/quantity", (Guid id, NewQuantity body, ClaimsPrincipal caller, OrderStore store) => WithOwnOrder(id, caller, store, order =>
    order.Status == "Shipped"
        ? Problem(StatusCodes.Status409Conflict, "order-shipped", "A shipped order keeps its quantity")
        : QuantityProblem(body.Quantity) ?? Results.Ok(store.Save(order with { Quantity = body.Quantity }))));
orders.MapPut("/{id:guid}/delivery-note", (Guid id, NewDeliveryNote body, ClaimsPrincipal caller, OrderStore store) => WithOwnOrder(id, caller, store, order =>
    Results.Ok(store.Save(order with { DeliveryNote = body.DeliveryNote }))));

RouteGroupBuilder admin = app.MapGroup("/admin/orders").RequireAuthorization("operator");
admin.MapGet("/", (OrderStore store) => store.All());
admin.MapPost("/{id:guid}/pack", (Guid id, OrderStore store) => store.Find(id) switch
{
    null => Results.NotFound(),
    { Status: "Placed" } order => Results.Ok(store.Save(order with { Status = "Packed" })),
    _ => Problem(StatusCodes.Status409Conflict, "order-not-placed", "Only a placed order can be packed"),
});
admin.MapPost("/{id:guid}/ship", (Guid id, OrderStore store) => store.Find(id) switch
{
    null => Results.NotFound(),
    { Status: "Packed" } order => Results.Ok(store.Save(order with { Status = "Shipped" })),
    _ => Problem(StatusCodes.Status409Conflict, "order-not-packed", "Only a packed order can be shipped"),
});

if (builder.Configuration.GetValue<bool>("LEAK_ONE_ROUTE"))
{
    app.MapGet("/admin/orders/export", (OrderStore store) => store.All());
}

app.Run();

static IResult Problem(int status, string slug, string title) => Results.Problem(type: slug, title: title, statusCode: status);

static IResult? QuantityProblem(int quantity) => quantity switch
{
    < 1 => Results.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["must be at least 1"] }),
    > QuantityCap => Problem(StatusCodes.Status422UnprocessableEntity, "quantity-cap", $"An order holds at most {QuantityCap} units"),
    _ => null,
};

static IResult WithOwnOrder(Guid id, ClaimsPrincipal caller, OrderStore store, Func<Order, IResult> answer) =>
    store.Find(id) is { } order && order.Customer == caller.Identity!.Name ? answer(order) : Results.NotFound();

record AccessToken(string Token);

record NewOrder(int Quantity, string DeliveryNote = "");

record NewQuantity(int Quantity);

record NewDeliveryNote(string DeliveryNote);

record Order(Guid Id, string Customer, int Quantity, string DeliveryNote, string Status)
{
    private const decimal UnitPrice = 20.00m;

    public decimal Total => decimal.Round(Quantity * UnitPrice * (1.00m - Discount), 2);

    private decimal Discount => Quantity switch { >= 10 => 0.10m, >= 5 => 0.05m, _ => 0.00m };
}

sealed class OrderStore
{
    private readonly ConcurrentDictionary<Guid, Order> _orders = new();

    public IEnumerable<Order> All() => _orders.Values;

    public IEnumerable<Order> OwnedBy(string customer) => _orders.Values.Where(order => order.Customer == customer);

    public Order? Find(Guid id) => _orders.GetValueOrDefault(id);

    public Order Save(Order order) => _orders[order.Id] = order;

    public void Remove(Guid id) => _orders.TryRemove(id, out _);
}

sealed class TokenStore
{
    private static readonly Dictionary<string, string> Roles = new() { ["ana"] = "customer", ["boris"] = "customer", ["olga"] = "operator" };

    private readonly ConcurrentDictionary<string, string> _callers = new();

    public string? Issue(string caller)
    {
        if (!Roles.ContainsKey(caller))
        {
            return null;
        }

        string token = Guid.NewGuid().ToString("N");
        _callers[token] = caller;
        return token;
    }

    public ClaimsIdentity? Identify(string token, string scheme) =>
        _callers.TryGetValue(token, out string? caller)
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, caller), new Claim(ClaimTypes.Role, Roles[caller])], scheme)
            : null;
}

sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, TokenStore tokens)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string token = Request.Headers.Authorization.ToString().Replace("Bearer ", string.Empty, StringComparison.Ordinal);
        ClaimsIdentity? identity = tokens.Identify(token, Scheme.Name);
        return Task.FromResult(identity is null
            ? AuthenticateResult.NoResult()
            : AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
