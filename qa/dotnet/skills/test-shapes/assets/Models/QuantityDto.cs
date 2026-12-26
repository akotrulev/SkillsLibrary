using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record QuantityDto
{
    [JsonPropertyName("quantity")]
    public int Quantity { get; init; }
}
