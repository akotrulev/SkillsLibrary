namespace Samples.Queries;

public sealed class Address
{
    public required Guid Id { get; init; }
    public Guid CustomerId { get; private set; }
    public required string City { get; init; }
}
