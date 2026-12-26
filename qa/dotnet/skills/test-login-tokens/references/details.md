# Deep-dive details — `qa-dotnet:test-login-tokens`

**Contents:**

- Templates

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Templates

### Config — `Tests/Support/Auth/Auth0Config.cs`

Every value comes from the environment, and **secrets are read lazily** through methods so unrelated tests
don't require them. No static initializer touches a secret, and no tenant or API URL is a literal default — a
default would silently point a run at somebody's tenant.

```csharp
namespace Tests.Support.Auth;

public static class Auth0Config
{
    public static string Domain => Required("AUTH0_DOMAIN");
    public static string Audience => Required("AUTH0_AUDIENCE");
    public static string Realm => Environment.GetEnvironmentVariable("AUTH0_REALM") ?? "Username-Password-Authentication";

    public static string M2MClientId() => Required("AUTH0_M2M_CLIENT_ID");
    public static string M2MClientSecret() => Required("AUTH0_M2M_CLIENT_SECRET");
    public static string RopgClientId() => Required("AUTH0_ROPG_CLIENT_ID");
    public static string RopgClientSecret() => Environment.GetEnvironmentVariable("AUTH0_ROPG_CLIENT_SECRET") ?? string.Empty;
    public static string DeviceClientId() => Required("AUTH0_DEVICE_CLIENT_ID");
    public static (string Username, string Password) TestUser() =>
        (Required("AUTH0_TEST_USERNAME"), Required("AUTH0_TEST_PASSWORD"));

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Environment variable {name} is not set (Auth0 test-token config)");
}
```

`Realm` defaults to Auth0's own default database connection name, not to anything of the app's.
`RopgClientSecret()` is optional: a public (SPA-style) client has none, and the SDK leaves an empty secret out of the request.

### Cached token provider — `Tests/Support/Auth/CachedTokenProvider.cs`

One provider per grant, caching the token for its `ExpiresIn` and re-fetching 60 s early so a token never
expires mid-test. **No sleep, no per-test fetch.** A `SemaphoreSlim` keeps NUnit's parallel fixtures from stampeding the
token endpoint.

```csharp
using Auth0.AuthenticationApi;
using Auth0.AuthenticationApi.Models;

namespace Tests.Support.Auth;

public abstract class CachedTokenProvider
{
    private static readonly TimeSpan Skew = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    protected abstract Task<AccessTokenResponse> FetchTokenAsync();

    public async Task<string> GetAccessTokenAsync()
    {
        if (IsFresh())
        {
            return _token!;
        }
        await _gate.WaitAsync();
        try
        {
            if (!IsFresh())
            {
                AccessTokenResponse response = await FetchTokenAsync();
                _token = response.AccessToken;
                _expiresAt = DateTimeOffset.UtcNow.AddSeconds(response.ExpiresIn);
            }
            return _token!;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsFresh() => _token is not null && DateTimeOffset.UtcNow < _expiresAt - Skew;
}

public sealed class M2MTokenProvider : CachedTokenProvider
{
    private readonly AuthenticationApiClient _client = new(new Uri($"https://{Auth0Config.Domain}/"));

    protected override Task<AccessTokenResponse> FetchTokenAsync() =>
        _client.GetTokenAsync(new ClientCredentialsTokenRequest
        {
            ClientId = Auth0Config.M2MClientId(),
            ClientSecret = Auth0Config.M2MClientSecret(),
            Audience = Auth0Config.Audience,
        });
}

public sealed class TestUserTokenProvider : CachedTokenProvider
{
    private readonly AuthenticationApiClient _client = new(new Uri($"https://{Auth0Config.Domain}/"));

    protected override Task<AccessTokenResponse> FetchTokenAsync()
    {
        (string username, string password) = Auth0Config.TestUser();
        return _client.GetTokenAsync(new ResourceOwnerTokenRequest
        {
            ClientId = Auth0Config.RopgClientId(),
            ClientSecret = Auth0Config.RopgClientSecret(),
            Username = username,
            Password = password,
            Audience = Auth0Config.Audience,
            Scope = "openid profile email",
            Realm = Auth0Config.Realm,
        });
    }
}
```

The `try`/`finally` releases the semaphore inside the token provider; no test carries one. Setting `Realm` makes the
request the `password-realm` grant. Keep `openid` in the scope: the SDK validates the ID token of this grant and throws
`IdTokenValidationException` when the answer has none.

### Suite-wide providers — `Tests/Support/Auth/Tokens.cs`

One token per suite, **not per test**: tests never construct a provider or call `GetTokenAsync` directly.

```csharp
namespace Tests.Support.Auth;

public static class Tokens
{
    public static readonly M2MTokenProvider M2M = new();
    public static readonly TestUserTokenProvider TestUser = new();
}
```

### Hand the token to an API client — `Authorization: Bearer`

The fixture asks the provider for the token and gives it to the client's constructor; the suite's `BaseApiClient`
(`qa-dotnet:api-client-writer`) sends it as the bearer header. Below, a customer (ROPG) owns the order and a service (M2M),
whose Auth0 grant holds the read scope only, must not change it. That is a named permission, which the route walk does not see.

```csharp
using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;
using Tests.Support.Auth;

namespace Example.ApiTests.Tests;

[AllureFeature("Orders")]
public sealed class OrderPermissionTests : BaseApiTest
{
    private OrderClient _customerClient = null!;
    private OrderClient _reportingServiceClient = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        _customerClient = new OrderClient(await Tokens.TestUser.GetAccessTokenAsync());
        _reportingServiceClient = new OrderClient(await Tokens.M2M.GetAccessTokenAsync());
    }

    [OneTimeTearDown]
    public void SignOut()
    {
        _customerClient.Dispose();
        _reportingServiceClient.Dispose();
    }

    [Test]
    [Category("critical")]
    public async Task Should_KeepTheOrder_When_AServiceMayOnlyReadOrders()
    {
        OrderDto order = await _customerClient.CreateAsync(new NewOrderDto { Quantity = 5 }, HttpStatusCode.Created);
        Cleanup.Register(() => _customerClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        RestResponse refusal = await _reportingServiceClient.ChangeQuantityAsync(order.Id, 9);

        OrderDto unchanged = await _reportingServiceClient.GetAsync(order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), refusal.Content);
            Assert.That(unchanged.Quantity, Is.EqualTo(5), "quantity after the refusal");
        });
    }
}
```

- Two identities are two clients. A test never switches the token of one.
- A fixture that can run for longer than the 60 s skew builds its clients in `[SetUp]`: the token is cached, so that costs
  nothing.
- `API_BASE_URL` is the API's address. `AUTH0_AUDIENCE` is an identifier that only looks like one: never call it.

### Seed the Playwright signed-in state from a token (skip the login UI)

This is the token variant of `assets/AuthSetup.cs` in `qa/dotnet/skills/ui-test-author/playwright`
(`references/lifecycle.md` §7). It keeps that file's class name, its root namespace and its `UserState` path, so
every signed-in fixture's `ContextOptions()` (`options.StorageStatePath = AuthSetup.UserState`) is unchanged; a
project uses one body or the other, never both. **Token in → state file out → reused by every test.**

```csharp
using System.Text.Json;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using Microsoft.Playwright.TestAdapter;
using NUnit.Framework;
using Tests.Support.Auth;
using static Microsoft.Playwright.Assertions;

namespace Example.UiTests;

[SetUpFixture]
public class AuthSetup
{
    private const string TokenStorageKey = "auth.accessToken";

    public static string UserState => Path.Combine(TestContext.CurrentContext.WorkDirectory, "auth-user.json");

    [OneTimeSetUp]
    public async Task SaveSignedInState()
    {
        string baseUrl = BaseTest.RequiredEnv("BASE_URL");
        string token = await Tokens.TestUser.GetAccessTokenAsync();
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright[PlaywrightSettingsProvider.BrowserName].LaunchAsync(PlaywrightSettingsProvider.LaunchOptions);
        IBrowserContext context = await browser.NewContextAsync(new() { BaseURL = baseUrl, StorageState = TokenState(baseUrl, token) });
        IPage page = await context.NewPageAsync();

        await page.GotoAsync("/");
        await Expect(new HomePage(page).Greeting, "greeting with the seeded token").ToBeVisibleAsync();

        await context.StorageStateAsync(new() { Path = UserState });
    }

    private static string TokenState(string baseUrl, string token) =>
        JsonSerializer.Serialize(new
        {
            cookies = Array.Empty<object>(),
            origins = new[]
            {
                new
                {
                    origin = new Uri(baseUrl).GetLeftPart(UriPartial.Authority),
                    localStorage = new[] { new { name = TokenStorageKey, value = token } },
                },
            },
        });
}
```

- **The origin is `BASE_URL`'s** — scheme, host and port — so the seeded entry applies to the app under test,
  wherever the run points. Storage is per origin: an entry for another origin is never read.
- **`TokenStorageKey` is the key your SPA reads** (its auth library's storage key, or the app's own). Look it up
  in the app; do not guess.
- **The greeting is checked before saving**, so a rejected or expired token fails here, once, with a message —
  not in every signed-in test. This `[SetUpFixture]` is plumbing, not a test class, so it navigates with
  `page.GotoAsync("/")` and borrows `HomePage` only for the assertion.
- **The state is saved after the app has loaded**, so whatever the app writes on start (a session cookie, a
  refreshed token) is in the file too.
- The file is `<WorkDirectory>/auth-user.json` — one path for both `AuthSetup` bodies, under `bin/`, never
  committed. From 1.59, `IBrowserContext.SetStorageStateAsync(path)` loads a saved file into an existing context;
  a fixture still points at the file through `ContextOptions()`.

### What a storage state carries

| Where the app keeps its session | In `StorageStateAsync`? | Seedable this way? |
|---|---|---|
| Cookies (incl. `HttpOnly`) | yes | yes — `cookies` |
| `localStorage` | yes | yes — `origins[].localStorage` |
| IndexedDB | only with `new() { Path = …, IndexedDB = true }` [1.51] | save after a real sign-in with the option on |
| `sessionStorage` | **never** | no — set it per test with `Context.AddInitScriptAsync` |
| In memory only (the Auth0 SPA SDK's default `cacheLocation: 'memory'`) | **never** | no — the app must use `cacheLocation: 'localstorage'` in test builds, or sign in through the UI (`AuthSetup`'s default body) |

### Device Authorization Flow — `Tests/Support/Auth/DeviceCodeProvider.cs`

Niche: input-constrained clients. Start the flow, surface `VerificationUriComplete` for approval, then **poll
the token endpoint at the server-dictated `Interval`** — `authorization_pending` means keep polling,
`slow_down` means add five seconds, anything else is a failure. The poll reads the JSON error field, so no
exception is caught and swallowed.

```csharp
using System.Text.Json;
using Auth0.AuthenticationApi;
using Auth0.AuthenticationApi.Models;
using NUnit.Framework;

namespace Tests.Support.Auth;

public sealed class DeviceCodeProvider(HttpClient http)
{
    public async Task<string> GetDeviceTokenAsync()
    {
        string clientId = Auth0Config.DeviceClientId();
        DeviceCodeResponse flow = await new AuthenticationApiClient(new Uri($"https://{Auth0Config.Domain}/")).StartDeviceFlowAsync(new DeviceCodeRequest
        {
            ClientId = clientId,
            Scope = "openid profile email",
            Audience = Auth0Config.Audience,
        });
        TestContext.Out.WriteLine("Approve the device at {0}", flow.VerificationUriComplete);
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(flow.ExpiresIn);
        TimeSpan interval = TimeSpan.FromSeconds(flow.Interval);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(interval);
            using HttpResponseMessage response = await http.PostAsync($"https://{Auth0Config.Domain}/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["device_code"] = flow.DeviceCode,
                ["client_id"] = clientId,
            }));
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (response.IsSuccessStatusCode)
            {
                return body.RootElement.GetProperty("access_token").GetString()
                    ?? throw new InvalidOperationException("The token response carries no access_token");
            }
            string? error = body.RootElement.GetProperty("error").GetString();
            if (error == "slow_down")
            {
                interval += TimeSpan.FromSeconds(5);
            }
            else if (error != "authorization_pending")
            {
                throw new InvalidOperationException($"Device authorization failed with {(int)response.StatusCode}: {body.RootElement}");
            }
        }
        throw new TimeoutException($"Device authorization was not approved within {flow.ExpiresIn} s");
    }
}
```

`Task.Delay(interval)` is the one sanctioned delay: the server dictates the interval, and polling faster earns
`slow_down`. It is never a wait for application state.
