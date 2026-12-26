namespace Samples.Persistence.SqlServer;

public sealed class Invoice
{
    public Guid Id { get; private set; }
    public required Guid CustomerId { get; init; }
    public required DateTimeOffset IssuedAt { get; init; }
    public byte[] Version { get; private set; } = [];
}
