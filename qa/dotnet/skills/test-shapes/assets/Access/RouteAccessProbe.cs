using System.Globalization;
using System.Net;
using System.Text.Json;
using Example.ApiTests.Clients;
using Example.ApiTests.Configuration;
using RestSharp;

namespace Example.ApiTests.Access;

public sealed class RouteAccessProbe : BaseApiClient
{
    private const string OpenApiPath = "/openapi/v1.json";

    private static readonly Dictionary<string, Method> Verbs = new()
    {
        ["get"] = Method.Get,
        ["post"] = Method.Post,
        ["put"] = Method.Put,
        ["patch"] = Method.Patch,
        ["delete"] = Method.Delete,
    };

    private readonly RouteAccessPolicy _policy = RouteAccessPolicy.Load();

    /// <summary>Refuses production: a route left open would act on the request it is sent.</summary>
    public RouteAccessProbe(string token)
        : base(token)
    {
        if (Env.IsProduction)
        {
            throw new InvalidOperationException("The route walk never runs against production");
        }
    }

    public Task<RouteWalk> WalkWithoutTokenAsync() =>
        WalkAsync(route => !_policy.IsOpenByDesign(route), HttpStatusCode.Unauthorized);

    public Task<RouteWalk> WalkAsRoleAsync(string role) =>
        WalkAsync(route => !_policy.Allows(route, role), HttpStatusCode.Forbidden);

    public async Task<RouteWalk> FindUnlistedRoutesAsync()
    {
        IReadOnlyList<ApiRoute> routes = await ReadRoutesAsync();
        return new RouteWalk(routes.Count, [.. routes.Where(route => !_policy.IsListed(route)).Select(route => route.ToString())]);
    }

    private static IEnumerable<ApiRoute> RoutesOf(JsonProperty path) =>
        from operation in path.Value.EnumerateObject()
        where Verbs.ContainsKey(operation.Name)
        let parameters = ParametersOf(path.Value).Concat(ParametersOf(operation.Value))
        select new ApiRoute(path.Name, Verbs[operation.Name], UrlOf(path.Name, parameters));

    private static IEnumerable<JsonElement> ParametersOf(JsonElement owner) =>
        owner.TryGetProperty("parameters", out JsonElement parameters) ? parameters.EnumerateArray() : [];

    private static string UrlOf(string path, IEnumerable<JsonElement> parameters) =>
        parameters
            .Where(parameter => parameter.GetProperty("in").GetString() == "path")
            .Aggregate(path, (url, parameter) => url.Replace($"{{{parameter.GetProperty("name").GetString()}}}", RandomIdFor(parameter), StringComparison.Ordinal));

    private static string RandomIdFor(JsonElement parameter) =>
        parameter.GetProperty("schema").GetRawText().Contains("\"integer\"", StringComparison.Ordinal)
            ? Random.Shared.Next(1_000_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture)
            : Guid.NewGuid().ToString();

    private async Task<RouteWalk> WalkAsync(Func<ApiRoute, bool> isRefused, HttpStatusCode expected)
    {
        IReadOnlyList<ApiRoute> routes = await ReadRoutesAsync();
        ApiRoute[] refused = [.. routes.Where(isRefused)];
        List<string> findings = [];
        foreach (ApiRoute route in refused)
        {
            RestResponse response = await SendAsync(new RestRequest(route.Url, route.Verb));
            if (response.StatusCode != expected)
            {
                findings.Add($"{route} answered {(int)response.StatusCode} {response.StatusCode}");
            }
        }

        return new RouteWalk(refused.Length, findings);
    }

    private async Task<IReadOnlyList<ApiRoute>> ReadRoutesAsync()
    {
        RestResponse response = await SendAsync(new RestRequest(OpenApiPath));
        AssertStatus(response, HttpStatusCode.OK);
        using JsonDocument document = JsonDocument.Parse(response.Content!);
        return [.. document.RootElement.GetProperty("paths").EnumerateObject().SelectMany(RoutesOf)];
    }
}
