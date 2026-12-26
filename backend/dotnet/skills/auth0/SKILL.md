---
name: auth0
description: Use when adding Auth0 to an ASP.NET Core API (JWT validation, RBAC policies, M2M). Triggers "add Auth0 to my ASP.NET Core API", "validate Auth0 JWTs". Not for Cognito (cognito).
disable-model-invocation: true
---

# Auth — Auth0 in ASP.NET Core

Wires Auth0 into an ASP.NET Core service: validates RS256 access tokens, enforces permissions through authorization policies, closes every endpoint that does not say otherwise, and calls other APIs with the Client Credentials flow. The Auth0 concepts (tenant, API, audience, permissions) are in `auth/_shared/auth0-concepts`; read that first if they are new.

## Version policy

Detect the project's `<TargetFramework>` before wiring. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. The recipes use nothing newer than .NET 8.

## Inputs needed

1. **Tenant domain** per environment (`yourco-dev.eu.auth0.com`)
2. **API identifier**, the token's `aud` (`https://api.yourco.com`)
3. **Permission** each endpoint requires (`stock:read`), and which endpoints are public on purpose
4. **Downstream APIs** this service calls, each with its audience and its own M2M application
5. **Claim namespace** of the tenant's custom claims (`https://yourco.com/…`)

## Inbound: validating access tokens

```bash
dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer
```

Its major version is the framework's. 10.0.16 still brings in `Microsoft.Bcl.Cryptography` 10.0.2, which has a known vulnerability (GHSA-jhxf-6qff-p2jg) and fails a restore that treats warnings as errors: pin that package to 10.0.16 or later.

### Settings

```csharp
public sealed class Auth0Options
{
    [Required] public required string Domain { get; init; }
    [Required] public required string Audience { get; init; }
}
```

```json
{
  "Auth0": {
    "Domain": "yourco-dev.eu.auth0.com",
    "Audience": "https://api.yourco.com"
  }
}
```

Each environment overrides them (`Auth0__Domain`, `Auth0__Audience`). They are bound to validated options and not read from `IConfiguration`, so a missing value stops the service at startup and not at the first request.

### Registration

```csharp
public static IServiceCollection AddAuth0Api(this IServiceCollection services)
{
    services.AddOptions<Auth0Options>().BindConfiguration("Auth0").ValidateDataAnnotations().ValidateOnStart();

    services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<Auth0Options>>((jwt, auth0) =>
        {
            jwt.Authority = $"https://{auth0.Value.Domain}/";
            jwt.Audience = auth0.Value.Audience;
            jwt.MapInboundClaims = false;
            jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
            jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            jwt.TokenValidationParameters.NameClaimType = "sub";
        });

    services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy("stock:read", policy => policy.RequireClaim("permissions", "stock:read"))
        .AddPolicy("stock:write", policy => policy.RequireClaim("permissions", "stock:write"));
    return services;
}
```

- **The fallback policy closes the API by default.** An endpoint that says nothing needs a signed-in caller, so a forgotten attribute is a 401 and not a leak. It also covers a request that matches no endpoint.
- **`Authority` and `Audience` are enough** for the handler to check issuer, audience, lifetime and signature, with the signing keys fetched and rotated from the tenant's discovery document. Never turn one of these checks off to make a token pass; find out why it fails.
- **`MapInboundClaims = false`** keeps the claim names of the token. With the default, `sub` arrives under a long XML-style name and `FindFirstValue("sub")` is null.
- **`ValidAlgorithms`** accepts RS256 only, Auth0's recommended algorithm. HS256 would need the signing secret inside every API.
- **`ClockSkew`** is 30 seconds. The default of 5 minutes keeps an expired token alive that long. A clock that drifts more is fixed on the host.
- **`permissions`** is in the token only when "Add Permissions in the Access Token" is on for the API in Auth0. When every policy fails, look there first.

### Endpoints

```csharp
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live").AllowAnonymous();
app.MapGet("/me", CurrentUser.From);
app.MapGet("/stock/{sku}", (string sku, IInventoryClient inventory, CancellationToken ct) =>
    inventory.CountInStockAsync(sku, ct)).RequireAuthorization("stock:read");
```

A controller states the same with `[Authorize(Policy = "stock:read")]`. Name the policy wherever a specific permission is needed: a bare `[Authorize]` lets in every signed-in user. `AllowAnonymous` is for health checks and for what the product publishes on purpose.

### Reading the caller

```csharp
public sealed record CurrentUser(string? Subject, string? TenantId, IReadOnlyList<string> Permissions)
{
    public static CurrentUser From(ClaimsPrincipal user) => new(
        user.FindFirstValue("sub"),
        user.FindFirstValue("https://yourco.com/tenant_id"),
        [.. user.FindAll("permissions").Select(claim => claim.Value)]);
}
```

Handlers take the caller from `ClaimsPrincipal`, never by parsing the token again: the principal exists only after validation. Read a custom claim by its full namespaced name; a short name returns null without an error. The tenant and the user come from here, never from the request body; what the tenant then filters: `../database-code/references/tenancy-and-audit.md`.

## Outbound: Client Credentials (M2M)

One M2M application per downstream API, so that a leaked secret opens one door only.

```csharp
public sealed class InventoryOptions
{
    [Required] public required Uri BaseUrl { get; init; }
    [Required] public required string Audience { get; init; }
    [Required] public required string ClientId { get; init; }
    [Required] public required string ClientSecret { get; init; }
}
```

`ClientSecret` comes from the secret store or an environment variable, never from `appsettings.json`.

### One token for all callers

```csharp
public sealed class InventoryTokenProvider(
    IHttpClientFactory clients,
    IOptions<Auth0Options> auth0,
    IOptions<InventoryOptions> inventory,
    TimeProvider clock) : IDisposable
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private volatile CachedToken? _token;

    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (FreshToken() is { } cached)
            return cached.Value;

        await _refresh.WaitAsync(ct);
        try
        {
            return (FreshToken() ?? (_token = await RequestTokenAsync(ct))).Value;
        }
        finally
        {
            _refresh.Release();
        }
    }

    public void Dispose() => _refresh.Dispose();

    private CachedToken? FreshToken() => _token is { } token && clock.GetUtcNow() < token.RefreshAt ? token : null;

    private async Task<CachedToken> RequestTokenAsync(CancellationToken ct)
    {
        var requestedAt = clock.GetUtcNow();
        using var client = clients.CreateClient();
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = inventory.Value.ClientId,
            ["client_secret"] = inventory.Value.ClientSecret,
            ["audience"] = inventory.Value.Audience,
        });
        using var response = await client.PostAsync($"https://{auth0.Value.Domain}/oauth/token", body, ct);
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
            ?? throw new InvalidOperationException("The token endpoint returned an empty body.");
        return new CachedToken(token.AccessToken, requestedAt.AddSeconds(token.ExpiresIn) - RefreshMargin);
    }

    private sealed record CachedToken(string Value, DateTimeOffset RefreshAt);

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token"), JsonRequired] string AccessToken,
        [property: JsonPropertyName("expires_in"), JsonRequired] int ExpiresIn);
}
```

- **One request at a time.** When the token runs out, every waiting call would ask for its own. The gate lets one ask, and the second look inside it gives the others the new token.
- **It refreshes a minute before expiry**, so a token does not die on its way to the downstream API.
- A failed request is not stored: the next caller asks again.
- With several downstream APIs, give each its own provider and handler. One token never serves two audiences.

### Registration

```csharp
public sealed class InventoryTokenHandler(InventoryTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetTokenAsync(ct));
        return await base.SendAsync(request, ct);
    }
}
```

```csharp
services.AddOptions<InventoryOptions>().BindConfiguration("Inventory").ValidateDataAnnotations().ValidateOnStart();
services.TryAddSingleton(TimeProvider.System);
services.AddSingleton<InventoryTokenProvider>();
services.AddTransient<InventoryTokenHandler>();
services.AddHttpClient<IInventoryClient, InventoryClient>((provider, client) =>
        client.BaseAddress = provider.GetRequiredService<IOptions<InventoryOptions>>().Value.BaseUrl)
    .AddHttpMessageHandler<InventoryTokenHandler>()
    .AddOutboundResilience();
```

- **The handler is registered itself, as transient.** `AddHttpMessageHandler<T>` only resolves it; without the registration the first call throws.
- **`AddOutboundResilience` sets the timeouts and the retries**, 5 seconds in all: `../concurrency/SKILL.md`, "Outbound calls". It comes after the token handler, so that one token serves every attempt.
- **The provider is a singleton**, or each scope would hold a token of its own. It takes `IHttpClientFactory` and not a typed client, which a singleton would keep past its handler's lifetime.
- Business code calls `IInventoryClient` and never sees a token.
- This flow is a service's own identity. A call made on behalf of a user is a different grant, decided with the user.

## Server-rendered web

Only for an MVC or Razor Pages app that signs users in itself. A SPA uses `auth/auth0-react` and calls the API with an access token; it never holds a client secret.

```csharp
services.AddOptions<Auth0WebOptions>().BindConfiguration("Auth0Web").ValidateDataAnnotations().ValidateOnStart();

services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie()
    .AddOpenIdConnect();
services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
    .Configure<IOptions<Auth0WebOptions>>((oidc, web) =>
    {
        oidc.Authority = $"https://{web.Value.Domain}/";
        oidc.ClientId = web.Value.ClientId;
        oidc.ClientSecret = web.Value.ClientSecret;
        oidc.ResponseType = OpenIdConnectResponseType.Code;
        oidc.MapInboundClaims = false;
        oidc.SaveTokens = true;
    });
```

`Auth0WebOptions` holds the domain, the client id and the client secret, all required. PKCE and the `openid` and `profile` scopes are on by default. Register `/signin-oidc` as a callback URL and `/signout-callback-oidc` as a logout URL in Auth0. `SaveTokens` keeps the ID token, which sign-out sends as a hint; without it Auth0 asks the user to confirm. Sign out of both schemes, the cookie and OpenID Connect. The handler finds Auth0's logout address in the discovery document, where it is on by default for tenants created since 14 November 2023; an older tenant turns on "RP-Initiated Logout End Session Endpoint Discovery".

## Tests

In a unit test: missing settings are refused, the fallback policy refuses an anonymous principal, the downstream call carries the token, and fifty callers with a held-back token endpoint make one request (`FakeTimeProvider`, and a stub `HttpMessageHandler` set through `ConfigureHttpClientDefaults`). Responses over HTTP (401, 403) belong to the `qa-api-dotnet` peer.

## Generation steps

1. Settle the five inputs. Done when each endpoint has a permission or is on the public list.
2. Add the package, the options and the registration, with one policy per permission.
3. Add `UseAuthentication()` and then `UseAuthorization()`, and give each endpoint its policy.
4. For a downstream API: options, provider, handler, registration.
5. For server-rendered sign-in: the web registration.
6. Write the tests above. Report what they do not cover, such as the tenant's own settings, as unverified.
