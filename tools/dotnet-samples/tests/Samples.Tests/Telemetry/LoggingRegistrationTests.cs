using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Samples.Telemetry;
using Serilog.Core;

namespace Samples.Tests.Telemetry;

public sealed class LoggingRegistrationTests
{
    private static readonly Guid Id = Guid.Parse("0198c0de-0000-7000-8000-000000000001");

    private CapturedLines _captured = null!;
    private IHost _host = null!;

    [SetUp]
    public void SetUp()
    {
        _captured = new CapturedLines();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["OTEL_SERVICE_NAME"] = "orders-api";
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1";
        builder.Configuration["Serilog:MinimumLevel:Override:Microsoft"] = "Warning";
        builder.Services.AddSingleton<ILogEventSink>(_captured);
        builder.AddStructuredLogging();
        _host = builder.Build();
    }

    [TearDown]
    public void TearDown() => _host.Dispose();

    [Test]
    public void Should_CarryTheTrace_When_ALineIsLoggedInsideASpan()
    {
        using var activity = new Activity("work").Start();

        Logger("App").LogError("Order {OrderId} failed", Id);

        var line = _captured.JsonLines.Single();
        Assert.That(
            (Text(line, "TraceId"), Text(line, "SpanId")),
            Is.EqualTo((activity.TraceId.ToHexString(), activity.SpanId.ToHexString())));
    }

    [Test]
    public void Should_WriteStructuredFields_When_ALineIsLogged()
    {
        Logger("App").LogError("Order {OrderId} failed", Id);

        var line = _captured.JsonLines.Single();
        Assert.That(
            (Text(line, "level"), Text(line, "service.name"), Text(line, "OrderId"), Text(line, "@mt")),
            Is.EqualTo(("error", "orders-api", Id.ToString(), "Order {OrderId} failed")));
    }

    [Test]
    public void Should_KeepOnlyTheId_When_ACustomerIsLogged()
    {
        Logger("App").LogInformation("Registered {@Customer}", new Customer(Id, "ada@example.com", "+46700000000"));

        var line = _captured.JsonLines.Single();
        Assert.That(line.GetProperty("Customer").ToString(), Is.EqualTo($$"""{"Id":"{{Id}}"}"""));
    }

    [Test]
    public void Should_DropTheLine_When_TheNamespaceIsOverridden()
    {
        Logger("Microsoft.AspNetCore.Routing").LogInformation("Request matched {Route}", "/orders");

        Assert.That(_captured.JsonLines, Is.Empty);
    }

    [Test]
    public async Task Should_LogTheFailureAndOneSummary_When_AnInvoiceIsNotSent()
    {
        var sender = Substitute.For<IInvoiceSender>();
        var failing = Guid.Parse("0198c0de-0000-7000-8000-000000000002");
        sender.SendAsync(failing, CancellationToken.None).ThrowsAsync(new HttpRequestException("refused"));
        var run = new InvoiceRun(sender, _host.Services.GetRequiredService<ILogger<InvoiceRun>>());

        await run.SendAllAsync(tenantId: Id, [Guid.Parse("0198c0de-0000-7000-8000-000000000003"), failing], CancellationToken.None);

        var lines = _captured.JsonLines;
        Assert.That(
            lines.Select(line => (Text(line, "level"), Text(line, "@m"), Text(line, "TenantId"))),
            Is.EqualTo(new[]
            {
                ("error", $"Invoice for order {failing} was not sent", Id.ToString()),
                ("info", "Sent 1 of 2 invoices", Id.ToString()),
            }));
        Assert.That(Text(lines[0], "@x"), Does.StartWith("System.Net.Http.HttpRequestException: refused"));
    }

    private Microsoft.Extensions.Logging.ILogger Logger(string category) =>
        _host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(category);

    private static string? Text(JsonElement line, string field) => line.GetProperty(field).GetString();
}
