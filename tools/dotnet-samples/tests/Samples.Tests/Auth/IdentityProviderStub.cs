using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Samples.Tests.Auth;

internal sealed class IdentityProviderStub : HttpMessageHandler
{
    private readonly TaskCompletionSource _answers = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _tokenRequests;

    public int TokenRequests => Volatile.Read(ref _tokenRequests);

    public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;

    public ConcurrentQueue<string> TokenBodies { get; } = [];

    public ConcurrentQueue<string?> TokenCredentials { get; } = [];

    public ConcurrentQueue<string?> StockCredentials { get; } = [];

    public void Answer() => _answers.TrySetResult();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri!.Host == "inventory.test")
        {
            StockCredentials.Enqueue(request.Headers.Authorization?.ToString());
            return new HttpResponseMessage { Content = JsonContent.Create(7) };
        }

        var number = Interlocked.Increment(ref _tokenRequests);
        TokenCredentials.Enqueue(request.Headers.Authorization?.ToString());
        TokenBodies.Enqueue($"{request.RequestUri} {await request.Content!.ReadAsStringAsync(ct)}");
        await _answers.Task.WaitAsync(ct);
        return new HttpResponseMessage(TokenStatus)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { access_token = $"token-{number}", expires_in = 3600 })),
        };
    }
}
