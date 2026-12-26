namespace Samples.Persistence.SqlServer;

public sealed record InvoiceCursor(DateTimeOffset IssuedAt, Guid Id);
