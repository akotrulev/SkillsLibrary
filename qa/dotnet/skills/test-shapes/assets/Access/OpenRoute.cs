namespace Example.ApiTests.Access;

public sealed record OpenRoute
{
    public required string Path { get; init; }

    public required string Verb { get; init; }

    public required string Reason { get; init; }
}
