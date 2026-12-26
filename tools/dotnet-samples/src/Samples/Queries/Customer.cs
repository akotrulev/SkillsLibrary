namespace Samples.Queries;

public sealed class Customer
{
    private readonly List<Address> _addresses = [];
    private readonly List<Contact> _contacts = [];

    private Customer() { }

    public required Guid Id { get; init; }
    public required string Email { get; init; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public IReadOnlyList<Address> Addresses => _addresses;
    public IReadOnlyList<Contact> Contacts => _contacts;

    public static Customer Register(
        string email, IEnumerable<string> cities, IEnumerable<string> phones, DateTimeOffset now)
    {
        var customer = new Customer { Id = Guid.CreateVersion7(now), Email = email };
        customer._addresses.AddRange(cities.Select(city => new Address { Id = Guid.CreateVersion7(now), City = city }));
        customer._contacts.AddRange(phones.Select(phone => new Contact { Id = Guid.CreateVersion7(now), Phone = phone }));
        return customer;
    }

    public void Delete(DateTimeOffset now) => DeletedAt = now;
}
