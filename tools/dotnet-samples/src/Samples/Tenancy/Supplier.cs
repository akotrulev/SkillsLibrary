using Samples.MoneyAndTime;

namespace Samples.Tenancy;

public sealed class Supplier : ITenantOwned
{
    private Supplier() { }

    public required Guid Id { get; init; }
    public required Guid TenantId { get; init; }
    public required string Name { get; init; }
    public string Iban { get; private set; } = "";
    public int PaymentDays { get; private set; }
    public Money CreditLimit { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public uint Version { get; private set; }

    public static Supplier Register(Guid tenantId, NewSupplier supplier, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        TenantId = tenantId,
        Name = supplier.Name,
        Iban = supplier.Iban,
        PaymentDays = supplier.PaymentDays,
        CreditLimit = supplier.CreditLimit,
    };

    public void Agree(SupplierTerms terms) =>
        (Iban, PaymentDays, CreditLimit) = (terms.Iban, terms.PaymentDays, terms.CreditLimit);

    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;
}
