using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Samples.Telemetry;

namespace Samples.Tests.Telemetry;

public sealed class TraceHeadersTests
{
    [Test]
    public void Should_ContinueTheTrace_When_TheHeadersAreReadBack()
    {
        using var sdk = Sdk.CreateTracerProviderBuilder().Build();
        using var activity = new Activity("publish").Start();
        var headers = new Dictionary<string, string>();

        TraceHeaders.Write(headers);
        var parent = TraceHeaders.Read(headers);

        Assert.That((parent.TraceId, parent.SpanId), Is.EqualTo((activity.TraceId, activity.SpanId)));
    }

    [Test]
    public void Should_StartANewTrace_When_TheMessageCarriesNoHeaders()
    {
        using var sdk = Sdk.CreateTracerProviderBuilder().Build();

        var parent = TraceHeaders.Read(new Dictionary<string, string>());

        Assert.That(parent, Is.EqualTo(default(ActivityContext)));
    }
}
