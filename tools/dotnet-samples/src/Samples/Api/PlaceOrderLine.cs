using System.ComponentModel.DataAnnotations;

namespace Samples.Api;

public sealed record PlaceOrderLine(Guid ProductId, [Range(1, 1000)] int Quantity);
