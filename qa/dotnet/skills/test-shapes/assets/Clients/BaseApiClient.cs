using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Allure.Net.Commons;
using Example.ApiTests.Configuration;
using Example.ApiTests.Models;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Clients;

public abstract class BaseApiClient : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly RestClient _restClient;

    protected BaseApiClient(string token)
        : this("Authorization", token.Length > 0 ? $"Bearer {token}" : string.Empty)
    {
    }

    protected BaseApiClient(string headerName, string headerValue)
    {
        _restClient = new RestClient(new RestClientOptions(Env.ApiBaseUrl) { FollowRedirects = false });
        if (headerValue.Length > 0)
        {
            _restClient.AddDefaultHeader(headerName, headerValue);
        }
    }

    public ProblemDto ReadProblem(RestResponse response, HttpStatusCode expected) => Read<ProblemDto>(response, expected);

    public void Dispose()
    {
        _restClient.Dispose();
        GC.SuppressFinalize(this);
    }

    protected static T Read<T>(RestResponse response, HttpStatusCode expected)
    {
        AssertStatus(response, expected);
        return Deserialize<T>(response);
    }

    protected static void AssertStatus(RestResponse response, HttpStatusCode expected) =>
        Assert.That(response.StatusCode, Is.EqualTo(expected), $"{response.Request.Method} {response.Request.Resource}: {response.Content} {response.ErrorMessage}");

    protected static T Deserialize<T>(RestResponse response)
    {
        string body = response.Content ?? string.Empty;
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("the body is null");
        }
        catch (JsonException e)
        {
            AllureApi.AddAttachment("response body", "application/json", Encoding.UTF8.GetBytes(body));
            throw new InvalidOperationException($"{response.Request.Resource}: {e.Path} does not fit {typeof(T).Name} ({e.Message}). Body: {body}", e);
        }
    }

    protected Task<RestResponse> SendAsync(RestRequest request) => _restClient.ExecuteAsync(request);
}
