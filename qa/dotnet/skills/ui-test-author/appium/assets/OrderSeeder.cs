using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NUnit.Framework;

namespace AppiumTests.Seeders;

public sealed class OrderSeeder : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly List<SeededOrder> _created = [];

    public OrderSeeder(Uri apiUrl, string token)
    {
        _http = new HttpClient { BaseAddress = apiUrl };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task<SeededOrder> CreateAsync(string title)
    {
        using HttpResponseMessage response = await _http.PostAsJsonAsync("api/orders", new { title }, JsonOptions);
        string body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);
        SeededOrder order = JsonSerializer.Deserialize<SeededOrder>(body, JsonOptions)
            ?? throw new InvalidOperationException($"POST api/orders returned no {nameof(SeededOrder)}: {body}");
        _created.Add(order);
        return order;
    }

    public async Task DeleteCreatedAsync()
    {
        SeededOrder[] orders = [.. _created];
        _created.Clear();
        foreach (SeededOrder order in orders)
        {
            await DeleteAsync(order);
        }
    }

    public void Dispose() => _http.Dispose();

    private async Task DeleteAsync(SeededOrder order)
    {
        using HttpResponseMessage response = await _http.DeleteAsync($"api/orders/{order.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await response.Content.ReadAsStringAsync());
    }
}
