using Microsoft.AspNetCore.Http;
using Samples.Telemetry;
using Serilog.Events;

namespace Samples.Tests.Telemetry;

public sealed class RequestLoggingTests
{
    [TestCase("/orders", 200, LogEventLevel.Information)]
    [TestCase("/orders", 404, LogEventLevel.Information)]
    [TestCase("/orders", 500, LogEventLevel.Error)]
    [TestCase("/health/live", 200, LogEventLevel.Debug)]
    [TestCase("/health/ready", 503, LogEventLevel.Error)]
    public void Should_ChooseTheLevel_When_ARequestEnds(string path, int status, LogEventLevel expected)
    {
        var context = new DefaultHttpContext { Request = { Path = path }, Response = { StatusCode = status } };

        Assert.That(RequestLogging.LevelOf(context, 12.5, exception: null), Is.EqualTo(expected));
    }

    [Test]
    public void Should_LogAnError_When_TheRequestThrew()
    {
        var level = RequestLogging.LevelOf(new DefaultHttpContext(), 12.5, new InvalidOperationException());

        Assert.That(level, Is.EqualTo(LogEventLevel.Error));
    }
}
