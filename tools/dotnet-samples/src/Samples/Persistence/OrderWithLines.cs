namespace Samples.Persistence;

public sealed record OrderWithLines(Guid Id, IReadOnlyList<OrderLineItem> Lines);
