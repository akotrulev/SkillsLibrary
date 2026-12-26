namespace Samples.Queries;

public sealed record CustomerCard(string Email, IReadOnlyList<string> Cities, IReadOnlyList<string> Phones);
