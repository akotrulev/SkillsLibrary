using Samples.Queries;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

public sealed class PaymentBuilder
{
    private Guid _customerId = Guid.CreateVersion7();
    private string _reference = Guid.CreateVersion7().ToString();
    private string _currency = "EUR";
    private long _amountMinor = 1050;
    private DateTimeOffset _dueAt = OrderBuilder.Noon;
    private PaymentStatus _status = PaymentStatus.Pending;

    public PaymentBuilder ForCustomer(Guid customerId)
    {
        _customerId = customerId;
        return this;
    }

    public PaymentBuilder WithReference(string reference)
    {
        _reference = reference;
        return this;
    }

    public PaymentBuilder Of(long amountMinor, string currency = "EUR")
    {
        _amountMinor = amountMinor;
        _currency = currency;
        return this;
    }

    public PaymentBuilder DueAt(DateTimeOffset dueAt)
    {
        _dueAt = dueAt;
        return this;
    }

    public PaymentBuilder Paid()
    {
        _status = PaymentStatus.Paid;
        return this;
    }

    public Payment Build() => new()
    {
        Id = Guid.CreateVersion7(),
        CustomerId = _customerId,
        Reference = _reference,
        Currency = _currency,
        AmountMinor = _amountMinor,
        DueAt = _dueAt,
        Status = _status,
    };
}
