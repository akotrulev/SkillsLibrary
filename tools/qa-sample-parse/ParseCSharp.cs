#:package Microsoft.CodeAnalysis.CSharp@5.13.0
#:property PublishAot=false

using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

while (Console.In.ReadLine() is { } line)
{
    string[] fields = line.Split('\t');
    IEnumerable<Failure> failures = fields[1..].Select(encoded => FirstError(Encoding.UTF8.GetString(Convert.FromBase64String(encoded))));
    Failure[] all = failures.ToArray();
    if (all.All(failure => failure.Errors > 0))
    {
        Failure closest = all.MinBy(failure => failure.Errors)!;
        Console.Out.WriteLine($"{fields[0]}\t{closest.Line}\t{closest.Message}");
    }
}

static Failure FirstError(string text)
{
    SyntaxTree tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest));
    Diagnostic[] errors = tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length == 0)
    {
        return new Failure(0, 0, "");
    }
    LinePosition start = errors[0].Location.GetLineSpan().StartLinePosition;
    return new Failure(errors.Length, start.Line + 1, $"{errors[0].Id} {errors[0].GetMessage()}");
}

internal sealed record Failure(int Errors, int Line, string Message);
