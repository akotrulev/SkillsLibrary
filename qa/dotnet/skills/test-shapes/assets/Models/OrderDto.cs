using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record OrderDto
{
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    [JsonPropertyName("customer")]
    public string Customer { get; init; } = string.Empty;

    [JsonPropertyName("quantity")]
    public int Quantity { get; init; }

    [JsonPropertyName("deliveryNote")]
    public string DeliveryNote { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("total")]
    public decimal Total { get; init; }
}
