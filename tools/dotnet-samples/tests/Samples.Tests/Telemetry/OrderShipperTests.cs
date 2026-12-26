using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Samples.Telemetry;

namespace Samples.Tests.Telemetry;

public sealed class OrderShipperTests
{
    private static readonly Guid OrderId = Guid.Parse("0198c0de-0000-7000-8000-000000000001");

    private IShippingLabels _labels = null!;
    private ServiceProvider _provider = null!;
    private MetricCollector<long> _shipped = null!;
    private SpanRecorder _recorder = null!;
    private OrderShipper _shipper = null!;

    [SetUp]
    public void SetUp()
    {
        _labels = Substitute.For<IShippingLabels>();
        _provider = new ServiceCollection().AddMetrics().AddSingleton<OrderMetrics>().BuildServiceProvider();
        _shipped = new MetricCollector<long>(
            _provider.GetRequiredService<IMeterFactory>(), "App.Orders", "orders.shipped");
        _recorder = new SpanRecorder("App.Orders");
        _shipper = new OrderShipper(_labels, _provider.GetRequiredService<OrderMetrics>());
    }

    [TearDown]
    public void TearDown()
    {
        _recorder.Dispose();
        _shipped.Dispose();
        _provider.Dispose();
    }

    [Test]
    public async Task Should_CountTheOrderByCarrier_When_ItShips()
    {
        await _shipper.ShipAsync(OrderId, "dhl", CancellationToken.None);

        var measurement = _shipped.GetMeasurementSnapshot().Single();
        Assert.That((measurement.Value, measurement.Tags["carrier"]), Is.EqualTo((1L, "dhl")));
        Assert.That(measurement.Tags, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_PutTheOrderOnTheSpan_When_ItShips()
    {
        await _shipper.ShipAsync(OrderId, "dhl", CancellationToken.None);

        var span = _recorder.Spans.Single();
        Assert.That(
            (span.OperationName, span.GetTagItem("order.id"), span.Status),
            Is.EqualTo(("order.ship", (object)OrderId, ActivityStatusCode.Unset)));
    }

    [Test]
    public async Task Should_MarkTheSpanAsFailed_When_TheLabelIsNotPrinted()
    {
        _labels.PrintAsync(OrderId, CancellationToken.None).ThrowsAsync(new TimeoutException("printer"));

        await Assert.ThrowsAsync<TimeoutException>(() => _shipper.ShipAsync(OrderId, "dhl", CancellationToken.None));

        var span = _recorder.Spans.Single();
        Assert.That(
            (span.Status, span.StatusDescription, span.Events.Single().Name),
            Is.EqualTo((ActivityStatusCode.Error, "printer", "exception")));
        Assert.That(_shipped.GetMeasurementSnapshot(), Is.Empty);
    }
}
