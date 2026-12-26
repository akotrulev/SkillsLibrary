using System.Text.Json;
using System.Text.Json.Serialization;

namespace Example.ApiTests.Access;

public sealed record RouteAccessPolicy
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public required IReadOnlyList<RouteRule> Rules { get; init; }

    public required IReadOnlyList<OpenRoute> OpenByDesign { get; init; }

    public static RouteAccessPolicy Load()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "Access", "route-access.json");
        return JsonSerializer.Deserialize<RouteAccessPolicy>(File.ReadAllText(file), Json)
            ?? throw new InvalidOperationException($"{file} is empty");
    }

    public bool IsListed(ApiRoute route) => IsOpenByDesign(route) || RuleFor(route) is not null;

    public bool IsOpenByDesign(ApiRoute route) =>
        OpenByDesign.Any(open => open.Path == route.Path && open.Verb == route.VerbName);

    public bool Allows(ApiRoute route, string role) =>
        IsOpenByDesign(route) || (RuleFor(route)?.Roles.Contains(role) ?? false);

    private RouteRule? RuleFor(ApiRoute route) =>
        Rules.Where(rule => rule.Covers(route)).MaxBy(rule => rule.Prefix.Length);
}
