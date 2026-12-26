using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Trace;
using Samples.Telemetry;

namespace Samples.Tests.Telemetry;

public sealed class TelemetryRegistrationTests
{
    private List<Activity> _exported = null!;
    private IHost _host = null!;

    [SetUp]
    public void SetUp()
    {
        _exported = [];
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Development" });
        builder.Configuration["OTEL_SERVICE_NAME"] = "orders-api";
        builder.Configuration["OTEL_RESOURCE_ATTRIBUTES"] = "service.version=1.4.2,deployment.environment=dev";
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1";
        builder.AddTelemetry();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(_exported));
        _host = builder.Build();
    }

    [TearDown]
    public void TearDown() => _host.Dispose();

    [Test]
    public void Should_NameTheService_When_TheEnvironmentDescribesIt()
    {
        var resource = _host.Services.GetRequiredService<TracerProvider>().GetResource();

        Assert.That(resource.Attributes, Is.SupersetOf(new Dictionary<string, object>
        {
            ["service.name"] = "orders-api",
            ["service.version"] = "1.4.2",
            ["deployment.environment"] = "dev",
        }));
    }

    [TestCase("App.Billing")]
    [TestCase("Npgsql")]
    public void Should_ExportTheSpan_When_ItsSourceIsRegistered(string sourceName)
    {
        var tracing = _host.Services.GetRequiredService<TracerProvider>();
        using var source = new ActivitySource(sourceName);

        source.StartActivity("work")?.Dispose();
        tracing.ForceFlush();

        Assert.That(_exported.Select(span => span.Source.Name), Is.EqualTo(new[] { sourceName }));
    }

    [TestCase("/health/live", false)]
    [TestCase("/orders", true)]
    public void Should_LeaveHealthChecksOut_When_ARequestIsTraced(string path, bool traced)
    {
        var context = new DefaultHttpContext { Request = { Path = path } };
        _ = _host.Services.GetRequiredService<TracerProvider>();

        var options = _host.Services.GetRequiredService<IOptionsMonitor<AspNetCoreTraceInstrumentationOptions>>()
            .Get(Options.DefaultName);

        Assert.That(options.Filter!(context), Is.EqualTo(traced));
    }

    [Test]
    public void Should_BuildTheTracer_When_SqlServerIsTraced()
    {
        var builder = Sdk.CreateTracerProviderBuilder();
        builder.AddSqlServer();
        using var tracing = builder.Build();

        Assert.That(tracing, Is.Not.Null);
    }
}
