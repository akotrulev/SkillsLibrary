using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Samples.Api;

public sealed class CallbackSender(HttpClient http, IOptions<CallbackOptions> options)
{
    public bool Accepts(Uri target) =>
        target is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && options.Value.AllowedHosts.Contains(target.IdnHost, StringComparer.OrdinalIgnoreCase);

    public async Task SendAsync(Uri target, PlacedOrder order, CancellationToken ct)
    {
        if (!Accepts(target))
            throw new InvalidOperationException($"{target.Host} is not an allowed callback host.");

        using var response = await http.PostAsJsonAsync(target, order, ct);
        response.EnsureSuccessStatusCode();
    }
}
