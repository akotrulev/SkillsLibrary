namespace Example.ApiTests.Access;

public sealed record RouteWalk(int RoutesChecked, IReadOnlyList<string> Findings)
{
    public string Report => string.Join(Environment.NewLine, Findings);
}
