using RestSharp;

namespace Example.ApiTests.Access;

public sealed record ApiRoute(string Path, Method Verb, string Url)
{
    public string VerbName => Verb.ToString().ToUpperInvariant();

    public override string ToString() => $"{VerbName} {Path}";
}
