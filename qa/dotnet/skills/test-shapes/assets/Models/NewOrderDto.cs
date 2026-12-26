using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record NewOrderDto
{
    [JsonPropertyName("quantity")]
    public int Quantity { get; init; }

    [JsonPropertyName("deliveryNote")]
    public string DeliveryNote { get; init; } = string.Empty;
}
