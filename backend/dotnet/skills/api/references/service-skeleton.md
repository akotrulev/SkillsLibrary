# A new service: the whole host

Compiled and tested on .NET 10.0.16. Two operations of an orders module, each with its policy, over the host every service needs. Names, permissions and the quotes service are examples; the order of the calls is not. The `using` lines are left out.

**One web project until a second one is needed**: a worker that is deployed on its own, or a library two hosts share. Inside it, one folder per feature with its module, endpoints, handlers and types. The layers of a clean-architecture template are not a starting point; `../../pattern-writer/SKILL.md`, "Module boundaries" is for a system planned as several modules.

- The project
- The host
- The module
- Problem details
- Limits
- Health
- Shutdown
- Settings
- The tests

## The project

```bash
dotnet new web -n Orders.Api
dotnet new nunit -n Orders.Api.Tests
dotnet add Orders.Api package Microsoft.AspNetCore.OpenApi
dotnet add Orders.Api package Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore
dotnet add Orders.Api package Microsoft.Extensions.Http.Resilience
```

`Directory.Build.props`, above both:

```xml
<Project>
  <PropertyGroup>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <NuGetAuditMode>all</NuGetAuditMode>
    <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1901;NU1902</WarningsNotAsErrors>
  </PropertyGroup>
</Project>
```

- **Every restore checks the packages against known vulnerabilities.** `all` includes the packages your packages bring in; it is the default from `net10.0`, and `direct` before
- With warnings as errors, a high or critical one (`NU1903`, `NU1904`) stops the build. Low and moderate ones stay warnings, so that a new advisory does not block an urgent fix. Tried: `Newtonsoft.Json` 12.0.1 fails the restore, `Azure.Identity` 1.11.0 warns
- The way out is a newer version, of the direct package first. `NuGetAuditSuppress` takes one advisory, with the reason in the pull request; never `NuGetAudit=false`
- The analyzers and `.editorconfig` are in the rule file `dotnet-lint.md`

## The host

`Program.cs` is one line, `await OrdersApi.Build(args).RunAsync();`. The rest is a class, so that a test can build it.

```csharp
public static class OrdersApi
{
    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(20));

        builder.AddStructuredLogging();
        builder.AddTelemetry();
        builder.Services.AddProblems();
        builder.Services.AddLimits();
        builder.Services.AddAuth0Api();
        builder.Services.AddValidation();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddOpenApi();
        builder.Services.AddOrders(builder.Configuration.GetConnectionString("Orders")
            ?? throw new InvalidOperationException("ConnectionStrings:Orders is not set."));
        return builder;
    }

    public static WebApplication Build(string[] args)
    {
        var app = CreateBuilder(args).Build();
        app.UseRequestLogging();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseCors();
        app.UseRequestTimeouts();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapHealth();
        app.MapOrders();
        if (app.Environment.IsDevelopment())
            app.MapOpenApi().AllowAnonymous();
        return app;
    }

    private static void MapHealth(this IEndpointRouteBuilder routes)
    {
        var health = routes.MapGroup("/health").AllowAnonymous().DisableRateLimiting();
        health.WithRequestTimeout(TimeSpan.FromSeconds(2));
        health.MapHealthChecks("/live", new HealthCheckOptions { Predicate = _ => false });
        health.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
    }
}
```

- **`ValidateOnBuild` and `ValidateScopes` are on in Development only, by default.** Here they are on everywhere: a missing registration stops the deployment and not the first request that needs it
- What `ValidateOnBuild` does not see: a registration made with a factory (`AddHttpClient<T>` among them) and an open generic type. Those fail when the service is first resolved. **An endpoint whose handler is not registered is found when the host starts**, because the parameter is then taken for the request body: the start test below finds it
- **Each `Add…` is one extension method in one file.** `Program.cs` of a large service stays readable, and a test can use one of them alone
- `AddStructuredLogging`, `AddTelemetry` and `UseRequestLogging` are in the skills `structured-logging-dotnet` and `opentelemetry-dotnet`; `AddAuth0Api` in `../../auth0/SKILL.md`, with the fallback policy that closes everything
- `AddDataProtection` is missing on purpose: an API that takes bearer tokens and issues no cookie protects nothing. `secure-coding.md` says when it is needed

**The order of the middleware**, from the outside in:

| Call | It stands here because |
|---|---|
| `UseForwardedHeaders` (behind a proxy) | everything after it uses the caller's address and scheme |
| `UseRequestLogging` | it logs the final status, also of a failure |
| `UseExceptionHandler`, `UseStatusCodePages` | they write the body for whatever fails inside |
| `UseCors` | a preflight carries no token, and errors need the headers too |
| `UseRequestTimeouts` | inside the status pages, so that its `504` gets a body |
| `UseAuthentication`, `UseRateLimiter` | the limiter counts by user |
| `UseAuthorization` | after the limiter, so that refused calls count too |
| `UseOutputCache` (when used) | never before authorization |

`WebApplication` puts routing before all of them. Call `UseRouting()` only where something must run before it.

## The module

```csharp
public static class OrdersModule
{
    public static IServiceCollection AddOrders(this IServiceCollection services, string database)
    {
        services.AddOrdersPersistence(database);
        services.AddHealthChecks().AddDbContextCheck<OrdersDbContext>("orders-database", tags: ["ready"]);

        services.AddOptions<QuotesOptions>()
            .BindConfiguration("Quotes")
            .Validate(quotes => quotes.BaseUrl is { IsAbsoluteUri: true, Scheme: "https" }, "Quotes:BaseUrl is not an https address.")
            .ValidateOnStart();
        services.AddHttpClient<QuotesClient>((provider, client) =>
                client.BaseAddress = provider.GetRequiredService<IOptions<QuotesOptions>>().Value.BaseUrl)
            .AddOutboundResilience();

        services.AddScoped<OrderQueries>();
        services.AddScoped<GetOrderHandler>();
        services.AddScoped<PlaceOrderHandler>();
        services.AddScoped<CheckoutHandler>();

        services.AddAuthorizationBuilder()
            .AddPolicy(OrdersPermissions.Read, policy => policy.RequireOrdersPermission(OrdersPermissions.Read))
            .AddPolicy(OrdersPermissions.Write, policy => policy.RequireOrdersPermission(OrdersPermissions.Write));
        return services;
    }

    private static void RequireOrdersPermission(this AuthorizationPolicyBuilder policy, string permission) =>
        policy.RequireClaim("permissions", permission).RequireClaim(CustomerIdentity.Claim);
}
```

```csharp
public static class OrdersPermissions
{
    public const string Read = "orders:read";
    public const string Write = "orders:write";
}
```

- **The module registers its own policies and its own readiness check.** The host does not know what orders need
- The connection string is asked for once, by name, in the host. Its pool size and timeouts are in `../../performance/SKILL.md`, "Connections and timeouts"
- The options of a feature are validated at start (`../../pattern-writer/SKILL.md`, "Options pattern")
- `AddOutboundResilience` gives `QuotesClient` one budget of 5 seconds, retries included, below the 10 of the request: `../../concurrency/SKILL.md`, "Outbound calls". If the other service wants a token, it gets a token handler for its audience (`../../auth0/SKILL.md`, "Outbound")

The handler takes the values the caller must not choose from the server:

```csharp
/// <summary>Prices the order on the server. Returns null when a product has no price, and then stores nothing.</summary>
public sealed class CheckoutHandler(QuotesClient quotes, PlaceOrderHandler orders)
{
    public async Task<Guid?> HandleAsync(Guid customerId, PlaceOrderRequest request, CancellationToken ct)
    {
        var quote = await quotes.GetAsync(request.Currency, request.Lines.Select(line => line.ProductId).Distinct(), ct);
        if (!request.Lines.All(line => quote.PricesMinor.ContainsKey(line.ProductId))) return null;

        var lines = request.Lines
            .Select(line => new NewOrderLine(line.ProductId, line.Quantity, quote.PricesMinor[line.ProductId]))
            .ToList();
        return await orders.HandleAsync(new PlaceOrder(customerId, request.Currency, quote.ExchangeRate, lines), ct);
    }
}
```

The endpoints are in `../SKILL.md`. They read the customer with this:

```csharp
public static class CustomerIdentity
{
    public const string Claim = "https://yourco.com/customer_id";

    public static Guid CustomerId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(Claim)
            ?? throw new InvalidOperationException("The endpoint's policy does not require the customer claim."));
}
```

## Problem details

```csharp
public static class ProblemRegistration
{
    public static IServiceCollection AddProblems(this IServiceCollection services)
    {
        services.AddExceptionHandler<UnexpectedErrorHandler>();
        return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions.TryAdd("code", CodeOf(context.ProblemDetails)));
    }

    private static string CodeOf(ProblemDetails problem) => problem.Status switch
    {
        _ when problem is HttpValidationProblemDetails => "validation-failed",
        StatusCodes.Status400BadRequest => "malformed-request",
        StatusCodes.Status401Unauthorized => "not-signed-in",
        StatusCodes.Status403Forbidden => "not-allowed",
        StatusCodes.Status404NotFound => "not-found",
        StatusCodes.Status413PayloadTooLarge => "too-large",
        StatusCodes.Status429TooManyRequests => "too-many-requests",
        StatusCodes.Status504GatewayTimeout => "timed-out",
        >= 500 => "internal-error",
        _ => "request-refused",
    };
}
```

The exception handler and the reasons are in `../SKILL.md`, "Errors: one shape".

## Limits

```csharp
public sealed class LimitsOptions
{
    [Range(1, 100_000)] public int RequestsPerMinute { get; init; } = 300;
    [Range(1_024, 10_485_760)] public long MaxBodyBytes { get; init; } = 1_048_576;
    [Range(1, 60)] public int RequestSeconds { get; init; } = 10;
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];
}
```

```csharp
public static class LimitsRegistration
{
    public static IServiceCollection AddLimits(this IServiceCollection services)
    {
        services.AddOptions<LimitsOptions>()
            .BindConfiguration("Limits")
            .ValidateDataAnnotations()
            .Validate(limits => limits.AllowedOrigins.All(IsHttpsOrigin), "Limits:AllowedOrigins takes entries such as https://app.example.com.")
            .ValidateOnStart();

        services.AddOptions<KestrelServerOptions>().Configure<IOptions<LimitsOptions>>((server, limits) =>
            server.Limits.MaxRequestBodySize = limits.Value.MaxBodyBytes);

        services.AddRequestTimeouts();
        services.AddOptions<RequestTimeoutOptions>().Configure<IOptions<LimitsOptions>>((timeouts, limits) =>
            timeouts.DefaultPolicy = new RequestTimeoutPolicy { Timeout = TimeSpan.FromSeconds(limits.Value.RequestSeconds) });

        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<LimitsOptions>>((cors, limits) =>
            cors.AddDefaultPolicy(policy => policy
                .WithOrigins([.. limits.Value.AllowedOrigins])
                .WithMethods("GET", "POST")
                .WithHeaders("Authorization", "Content-Type")));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = SayWhenToRetryAsync;
        });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<LimitsOptions>>((limiter, limits) =>
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                RateLimitPartition.GetFixedWindowLimiter(CallerOf(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.Value.RequestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                })));
        return services;
    }

    private static string CallerOf(HttpContext http) =>
        http.User.Identity is { IsAuthenticated: true, Name: { } name } ? $"user:{name}" : $"ip:{http.Connection.RemoteIpAddress}";

    private static ValueTask SayWhenToRetryAsync(OnRejectedContext context, CancellationToken ct)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    }

    private static bool IsHttpsOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.GetLeftPart(UriPartial.Authority) == origin;
}
```

- **The settings go through one options class** and from there into the options of Kestrel, CORS, timeouts and the limiter. A zero or a `*` stops the service at start
- The numbers are a start, not advice: take the limit from the busiest honest client, and the time from the slowest honest request
- The limiter counts requests, not cost. An expensive endpoint gets a named policy of its own (`AddPolicy`, `.RequireRateLimiting(name)`), which applies on top of the global one

## Health

- **Live answers without checking anything.** If it checked the database, an outage would restart every replica and help nobody
- **Ready runs the checks tagged `ready`.** While it fails, the replica gets no traffic and stays up
- **Both have a limit of 2 seconds.** `AddDbContextCheck` opens a connection under EF's retry policy: with the database down, it kept retrying until the request timeout ended it
- The body is one word. Do not add a writer that lists the checks: it tells strangers what the service is built on
- The probe's `timeoutSeconds` is 1 by default in Kubernetes. Set it to 3, above the limit here

## Shutdown

On `SIGTERM` Kestrel stops accepting and lets running requests finish, up to `ShutdownTimeout`. **Each wait fits into the one around it:**

```
request timeout  10 s  <  ShutdownTimeout  20 s  <  terminationGracePeriodSeconds  30 s
```

- The defaults are 30 s for the host and 30 s for a pod: the pod is killed at the moment the host would give up, and the last log lines are lost
- A `preStop` pause of 5 s lets the load balancer forget the replica first. It counts against the 30
- Background work shares the same 20 seconds: `../../concurrency/SKILL.md`, "A worker"

## Settings

```json
{
  "Auth0": { "Domain": "yourco-dev.eu.auth0.com", "Audience": "https://api.yourco.com" },
  "Quotes": { "BaseUrl": "https://quotes.yourco.com/" },
  "Limits": { "RequestsPerMinute": 300, "RequestSeconds": 10, "AllowedOrigins": [ "https://app.yourco.com" ] }
}
```

`ConnectionStrings__Orders` holds a password and comes from the secret store. `OTEL_SERVICE_NAME` and `OTEL_EXPORTER_OTLP_ENDPOINT` come from the environment.

A base address ends with `/`. Without it, `HttpClient` drops the last part of the path.

## The tests

They build and start the host in the test process and send nothing. No database is needed: opening one at start would make every start depend on it.

```csharp
[Test]
public async Task Should_Start_When_TheSettingsAreComplete()
{
    await using var app = OrdersApi.Build(Settings);

    await app.StartAsync();

    var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
    Assert.That(lifetime.ApplicationStarted.IsCancellationRequested, Is.True);
}
```

```csharp
[TestCase("Production", new[] { "/health/live", "/health/ready" })]
[TestCase("Development", new[] { "/health/live", "/health/ready", "/openapi/{documentName}.json" })]
public async Task Should_LeaveOnlyTheseRoutesPublic_When_TheEndpointsAreMapped(string environment, string[] expected)
{
    await using var app = OrdersApi.Build([.. Settings, $"--environment={environment}"]);

    var publicRoutes = Endpoints(app)
        .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        .Select(endpoint => endpoint.RoutePattern.RawText);

    Assert.That(publicRoutes, Is.EquivalentTo(expected));
}
```

```csharp
private static IEnumerable<RouteEndpoint> Endpoints(WebApplication app) =>
    ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();
```

The settings are the arguments of the program, complete and false, with a free port:

```csharp
private static readonly string[] Settings =
[
    "--urls=http://127.0.0.1:0",
    "--ConnectionStrings:Orders=Host=unused",
    "--Auth0:Domain=yourco-dev.eu.auth0.com",
    "--Auth0:Audience=https://api.yourco.com",
    "--Quotes:BaseUrl=https://quotes.test/",
    "--OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:1",
    "--Serilog:MinimumLevel:Default=Fatal",
];
```

Add one for each rule that must stop the start:

```csharp
[TestCase("--Limits:AllowedOrigins:0=*")]
[TestCase("--Limits:AllowedOrigins:0=http://app.example.com")]
[TestCase("--Limits:AllowedOrigins:0=https://app.example.com/")]
public async Task Should_NotStart_When_ASettingIsInvalid(string setting) =>
    await Assert.ThrowsAsync<OptionsValidationException>(async () =>
    {
        await using var app = OrdersApi.Build([.. Settings, setting]);
        await app.StartAsync();
    });
```

Not covered by these, and reported as unverified until `qa-api-dotnet` has tests: that a request passes the pipeline, that the database answers, that signals arrive.
