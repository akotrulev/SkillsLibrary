using Serilog.Templates;

namespace Samples.Telemetry;

public static class LogLine
{
    private const string Levels =
        "{Verbose: 'trace', Debug: 'debug', Information: 'info', Warning: 'warn', Error: 'error', Fatal: 'fatal'}";

    public static ExpressionTemplate Json { get; } = new(
        "{ {@t, level: " + Levels + "[ToString(@l)], @m, @mt, @x, TraceId: @tr, SpanId: @sp, ..@p} }\n");
}
