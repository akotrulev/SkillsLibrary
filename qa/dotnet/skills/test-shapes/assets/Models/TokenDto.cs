using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record TokenDto
{
    [JsonPropertyName("token")]
    public string Token { get; init; } = string.Empty;
}
