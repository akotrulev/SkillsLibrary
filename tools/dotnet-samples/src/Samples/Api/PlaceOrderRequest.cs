using System.ComponentModel.DataAnnotations;

namespace Samples.Api;

public sealed record PlaceOrderRequest(
    [Required, RegularExpression("^[A-Z]{3}$")] string Currency,
    [Required, Length(1, 100)] IReadOnlyList<PlaceOrderLine> Lines);
