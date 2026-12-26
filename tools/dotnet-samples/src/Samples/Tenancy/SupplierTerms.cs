using Samples.MoneyAndTime;

namespace Samples.Tenancy;

public sealed record SupplierTerms(string Iban, int PaymentDays, Money CreditLimit);
