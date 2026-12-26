using OpenTelemetry.Trace;

namespace Samples.Telemetry;

public static class SqlServerTracing
{
    public static TracerProviderBuilder AddSqlServer(this TracerProviderBuilder tracing) =>
        tracing.AddSqlClientInstrumentation(options => options.RecordException = true);
}
