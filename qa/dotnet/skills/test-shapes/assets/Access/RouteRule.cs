namespace Example.ApiTests.Access;

public sealed record RouteRule
{
    public required string Prefix { get; init; }

    public required IReadOnlyList<string> Verbs { get; init; }

    public required IReadOnlyList<string> Roles { get; init; }

    public bool Covers(ApiRoute route) =>
        Verbs.Contains(route.VerbName) && (route.Path == Prefix || route.Path.StartsWith($"{Prefix}/", StringComparison.Ordinal));
}
