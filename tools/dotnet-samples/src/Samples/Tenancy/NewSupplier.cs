using Samples.MoneyAndTime;

namespace Samples.Tenancy;

public sealed record NewSupplier(string Name, string Iban, int PaymentDays, Money CreditLimit);
