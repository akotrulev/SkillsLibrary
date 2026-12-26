using System.Text.Json;
using Samples.Telemetry;
using Serilog.Core;
using Serilog.Events;

namespace Samples.Tests.Telemetry;

internal sealed class CapturedLines : ILogEventSink
{
    public List<JsonElement> JsonLines { get; } = [];

    public void Emit(LogEvent logEvent)
    {
        using var line = new StringWriter();
        LogLine.Json.Format(logEvent, line);
        JsonLines.Add(JsonSerializer.Deserialize<JsonElement>(line.ToString()));
    }
}
