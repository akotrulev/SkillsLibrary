namespace Samples.Persistence;

public sealed record NewOrderLine(Guid ProductId, int Quantity, long UnitPriceMinor);
