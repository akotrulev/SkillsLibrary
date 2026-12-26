using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record DeliveryNoteDto
{
    [JsonPropertyName("deliveryNote")]
    public string DeliveryNote { get; init; } = string.Empty;
}
