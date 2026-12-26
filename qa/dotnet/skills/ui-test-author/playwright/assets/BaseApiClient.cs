using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Clients;

public abstract class BaseApiClient(IAPIRequestContext request)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    protected async Task<string> CreateAsync(string path, object body)
    {
        IAPIResponse response = await request.PostAsync(path, new() { DataObject = body });
        await AssertStatusAsync(response, HttpStatusCode.Created);
        return response.Headers["location"];
    }

    protected async Task<T> ReadAsync<T>(string location)
    {
        IAPIResponse response = await request.GetAsync(location);
        await AssertStatusAsync(response, HttpStatusCode.OK);
        return Deserialize<T>(location, await response.TextAsync());
    }

    protected async Task RemoveAsync(string location)
    {
        IAPIResponse response = await request.DeleteAsync(location);
        await AssertStatusAsync(response, HttpStatusCode.NoContent);
    }

    private static async Task AssertStatusAsync(IAPIResponse response, HttpStatusCode expected)
    {
        HttpStatusCode status = (HttpStatusCode)response.Status;
        Assert.That(status, Is.EqualTo(expected), $"{response.Url}: {await response.TextAsync()}");
    }

    private static T Deserialize<T>(string location, string body)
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
