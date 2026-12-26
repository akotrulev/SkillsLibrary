---
name: cognito
description: Use when adding AWS Cognito to an ASP.NET Core API (access-token JWTs, scopes, groups, M2M). Triggers "add Cognito to my ASP.NET Core API". Not for Auth0 (auth0).
disable-model-invocation: true
---

# Auth — AWS Cognito in ASP.NET Core

Wires an Amazon Cognito **user pool** into an ASP.NET Core service: validates access tokens, accepts only the clients on a list, authorizes by resource-server scope or group, closes every endpoint that does not say otherwise, and calls other APIs with the Client Credentials flow. The OIDC concepts and the comparison with Auth0 are in `auth/_shared/oidc-concepts`.

## Version policy

Detect the project's `<TargetFramework>` before wiring. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. The recipes use nothing newer than .NET 8.

## How Cognito differs from Auth0

| Concern | Auth0 | **Cognito** |
|---|---|---|
| Issuer | `https://{domain}/` | `https://cognito-idp.{region}.amazonaws.com/{userPoolId}` |
| Who the token is for | `aud` is the API | an access token has `client_id` and **no `aud`**, unless the client asked for a resource binding; check `token_use` and `client_id` |
| Permissions | `permissions` array | `scope`, one space-separated string |
| Roles | a namespaced custom claim | `cognito:groups` |
| M2M token request | `audience`, secret in the body | `scope`, no `audience`, HTTP Basic |

## Inputs needed

1. **Region** and **user pool id** per environment
2. **App client ids** whose tokens this API accepts
3. **Scope** or group each endpoint requires (`https://api.yourco.com/stock.read`), and which endpoints are public on purpose
4. **Downstream APIs** this service calls, each with its scope, the pool domain's token URL and its own machine app client

## Inbound: validating access tokens

```bash
dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer
```

Its major version is the framework's. 10.0.16 still brings in `Microsoft.Bcl.Cryptography` 10.0.2, which has a known vulnerability (GHSA-jhxf-6qff-p2jg) and fails a restore that treats warnings as errors: pin that package to 10.0.16 or later.

### Settings

```csharp
public sealed class CognitoOptions
{
    [Required] public required string Region { get; init; }
    [Required] public required string UserPoolId { get; init; }
    public string[] AllowedClientIds { get; init; } = [];

    public string Issuer => $"https://cognito-idp.{Region}.amazonaws.com/{UserPoolId}";
}
```

```json
{
  "Cognito": {
    "Region": "eu-west-1",
    "UserPoolId": "eu-west-1_ABC123",
    "AllowedClientIds": [ "<web-app-client-id>", "<spa-client-id>" ]
  }
}
```

Each environment overrides them (`Cognito__UserPoolId`, `Cognito__AllowedClientIds__0`). Never commit a production pool as the default.

### Registration

```csharp
public static IServiceCollection AddCognitoApi(this IServiceCollection services)
{
    services.AddOptions<CognitoOptions>()
        .BindConfiguration("Cognito")
        .ValidateDataAnnotations()
        .Validate(
            cognito => cognito.AllowedClientIds is { Length: > 0 } ids && !ids.Any(string.IsNullOrWhiteSpace),
            "Cognito:AllowedClientIds must name at least one app client, and none may be blank.")
        .ValidateOnStart();

    services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<CognitoOptions>>((jwt, cognito) =>
        {
            jwt.Authority = cognito.Value.Issuer;
            jwt.MapInboundClaims = false;
            jwt.TokenValidationParameters.ValidateAudience = false;
            jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
            jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            jwt.TokenValidationParameters.NameClaimType = "username";
            jwt.TokenValidationParameters.RoleClaimType = "cognito:groups";
            jwt.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (context.Principal?.FindFirstValue("token_use") != "access")
                        context.Fail("The token is not an access token.");
                    else if (!cognito.Value.AllowedClientIds.Contains(context.Principal.FindFirstValue("client_id")))
                        context.Fail("The token belongs to a client that is not allowed.");
                    return Task.CompletedTask;
                },
            };
        });

    services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy("stock:read", policy => policy.RequireScope("https://api.yourco.com/stock.read"))
        .AddPolicy("stock:write", policy => policy.RequireScope("https://api.yourco.com/stock.write"))
        .AddPolicy("admins", policy => policy.RequireRole("Admins"));
    return services;
}

private static AuthorizationPolicyBuilder RequireScope(this AuthorizationPolicyBuilder policy, string scope) =>
    policy.RequireAssertion(context => context.User.FindFirstValue("scope")?.Split(' ').Contains(scope) == true);
```

- **An empty client list stops the service at startup.** Every app client of the pool gets tokens from the same issuer, so the list is the only thing that keeps another application's token out. A list that is missing in one environment must be a failed deploy, never an open API.
- **`token_use` must be `access`.** An ID token has the same issuer and signature, and says who signed in, not what the caller may do.
- **`ValidateAudience = false`** because the claim is absent. The two checks in `OnTokenValidated` replace it; never remove one without the other. A pool that uses resource binding does send `aud`: then validate it as well.
- **The fallback policy closes the API by default.** An endpoint that says nothing needs a signed-in caller, so a forgotten attribute is a 401 and not a leak. It also covers a request that matches no endpoint.
- **`MapInboundClaims = false`** keeps the claim names of the token. With the default, `sub` arrives under a long XML-style name and `FindFirstValue("sub")` is null.
- **`Authority`** lets the handler check issuer, lifetime and signature, with the keys fetched and rotated from the pool's discovery document. Never build the key URL by hand.
- **`ValidAlgorithms`** accepts RS256 only, the algorithm Cognito signs with. **`ClockSkew`** is 30 seconds, because the default of 5 minutes keeps an expired token alive that long.

### Endpoints and caller

`app.UseAuthentication()` and then `app.UseAuthorization()` stand before the endpoints. An endpoint names its policy with `.RequireAuthorization("stock:read")` or `[Authorize(Policy = "stock:read")]`; a bare `[Authorize]` lets in every signed-in user. A public one, such as a health check, says `.AllowAnonymous()`.

```csharp
public sealed record CurrentUser(string? Subject, IReadOnlyList<string> Groups, IReadOnlyList<string> Scopes)
{
    public static CurrentUser From(ClaimsPrincipal user) => new(
        user.FindFirstValue("sub"),
        [.. user.FindAll("cognito:groups").Select(claim => claim.Value)],
        user.FindFirstValue("scope")?.Split(' ') ?? []);
}
```

Handlers take the caller from `ClaimsPrincipal`, never by parsing the token again: the principal exists only after validation. Two things surprise people:

- **The access token has no `email`** unless a pre token generation trigger adds it. Look the user up by `sub`.
- **A user who signs in through the Cognito API**, and not through the pool's OAuth endpoints, gets only the scope `aws.cognito.signin.user.admin`. Authorize such a client by group.

## Outbound: Client Credentials (M2M)

One machine app client per downstream API, so that a leaked secret opens one door only.

```csharp
public sealed class InventoryOptions
{
    [Required] public required Uri BaseUrl { get; init; }
    [Required] public required Uri TokenUrl { get; init; }
    [Required] public required string Scope { get; init; }
    [Required] public required string ClientId { get; init; }
    [Required] public required string ClientSecret { get; init; }
}
```

`TokenUrl` is on the pool's domain (`https://<domain>/oauth2/token`), not on the issuer. `ClientSecret` comes from Secrets Manager or an environment variable, never from `appsettings.json`.

### One token for all callers

```csharp
public sealed class InventoryTokenProvider(
    IHttpClientFactory clients,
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
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{inventory.Value.ClientId}:{inventory.Value.ClientSecret}")));
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["scope"] = inventory.Value.Scope,
        });
        using var response = await client.PostAsync(inventory.Value.TokenUrl, body, ct);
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
- **It refreshes a minute before expiry**, so a token does not die on its way to the downstream API. Cognito's shortest token lives 5 minutes.
- A failed request is not stored: the next caller asks again.
- With several downstream APIs, give each its own provider and handler. One token never serves two scopes.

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
- An API that receives such a token authorizes it by scope: it has no `username` and no `cognito:groups`, and its `sub` is the client id.

## Tests

In a unit test: an empty list and a blank entry stop the host from starting; a token of an unknown client, a token without a client and an ID token are refused; a known client is accepted; the fallback policy refuses an anonymous principal; fifty callers with a held-back token endpoint make one request. Sign the test tokens with a local RSA key, and give `JwtBearerOptions.ConfigurationManager` a `StaticConfigurationManager<OpenIdConnectConfiguration>` that holds it. Responses over HTTP (401, 403) belong to the `qa-api-dotnet` peer.

## Generation steps

1. Settle the four inputs. Done when each endpoint has a scope or group or is on the public list.
2. Add the package, the options and the registration, with one policy per scope or group.
3. Add `UseAuthentication()` and then `UseAuthorization()`, and give each endpoint its policy.
4. For a downstream API: options, provider, handler, registration.
5. Write the tests above. Report what they do not cover, such as the pool's own settings, as unverified.
