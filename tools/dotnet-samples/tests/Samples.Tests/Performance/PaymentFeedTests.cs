using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Samples.Performance;
using Samples.Queries;

namespace Samples.Tests.Performance;

public sealed class PaymentFeedTests
{
    private static readonly PaymentItem Rent = new(
        new Guid("0198c0de-0000-7000-8000-000000000001"), 120050, "EUR",
        new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

    private static readonly PaymentItem Refund = new(
        new Guid("0198c0de-0000-7000-8000-000000000002"), -999, "USD",
        new DateTimeOffset(2026, 12, 2, 8, 30, 0, TimeSpan.Zero));

    private FakeLogger<PaymentFeed> _logger = null!;
    private MemoryStream _output = null!;

    [SetUp]
    public void SetUp()
    {
        _logger = new FakeLogger<PaymentFeed>();
        _output = new MemoryStream();
    }

    [TearDown]
    public void TearDown() => _output.Dispose();

    [Test]
    public async Task Should_WriteOneJsonLinePerPayment_When_ThereAreSeveral()
    {
        await new PaymentFeed(_logger).WriteAsync([Rent, Refund], _output, CancellationToken.None);

        Assert.That(Encoding.UTF8.GetString(_output.ToArray()), Is.EqualTo("""
            {"id":"0198c0de-0000-7000-8000-000000000001","amountMinor":120050,"currency":"EUR","dueAt":"2026-12-01T00:00:00+00:00"}
            {"id":"0198c0de-0000-7000-8000-000000000002","amountMinor":-999,"currency":"USD","dueAt":"2026-12-02T08:30:00+00:00"}

            """));
    }

    [Test]
    public async Task Should_WriteNothing_When_ThereAreNoPayments()
    {
        await new PaymentFeed(_logger).WriteAsync([], _output, CancellationToken.None);

        Assert.That(_output.Length, Is.Zero);
    }

    [Test]
    public async Task Should_LogThePaymentIdAsAProperty_When_APaymentIsWritten()
    {
        await new PaymentFeed(_logger).WriteAsync([Rent], _output, CancellationToken.None);

        var line = _logger.LatestRecord;
        Assert.That(line.Level, Is.EqualTo(LogLevel.Debug));
        Assert.That(line.GetStructuredStateValue("PaymentId"), Is.EqualTo("0198c0de-0000-7000-8000-000000000001"));
    }
}
