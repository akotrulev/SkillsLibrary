using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Clients;

public sealed record NewSession(string Title, int Credits, int Seats, int SeatsTaken);

public sealed record Session(string Title, int Seats, int SeatsTaken);

public sealed class SessionsClient(IAPIRequestContext request)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<string> CreateAsync(NewSession session)
    {
        var response = await request.PostAsync("/api/sessions", new() { DataObject = session });
        Assert.That(response.Status, Is.EqualTo(201), await response.TextAsync());
        return response.Headers["location"];
    }

    public async Task<Session> GetAsync(string location)
    {
        var response = await request.GetAsync(location);
        var body = await response.TextAsync();
        Assert.That(response.Status, Is.EqualTo(200), body);
        return Read<Session>(location, body);
    }

    public async Task DeleteAsync(string location)
    {
        var response = await request.DeleteAsync(location);
        Assert.That(response.Status, Is.EqualTo(204), await response.TextAsync());
    }

    private static T Read<T>(string location, string body)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"{location}: {e.Path} does not fit {typeof(T).Name} ({e.Message}). Body: {body}", e);
        }
    }
}
