namespace Samples.Queries;

public sealed class Contact
{
    public required Guid Id { get; init; }
    public Guid CustomerId { get; private set; }
    public required string Phone { get; init; }
}
