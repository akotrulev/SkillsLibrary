using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Samples.Auth.Auth0;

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
