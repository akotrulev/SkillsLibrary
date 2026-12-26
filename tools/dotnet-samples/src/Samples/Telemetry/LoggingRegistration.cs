using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using Serilog;

namespace Samples.Telemetry;

public static class LoggingRegistration
{
    public static IHostApplicationBuilder AddStructuredLogging(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty(
                "service.name", builder.Configuration["OTEL_SERVICE_NAME"] ?? builder.Environment.ApplicationName)
            .Destructure.ByTransforming<Customer>(customer => new { customer.Id })
            .WriteTo.Console(LogLine.Json)
            .WriteTo.OpenTelemetry(
                options => options.OnBeginSuppressInstrumentation = SuppressInstrumentationScope.Begin,
                name => builder.Configuration[name]));
        return builder;
    }
}
