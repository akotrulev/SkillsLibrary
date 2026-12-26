using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record ProblemDto
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public int Status { get; init; }
}
