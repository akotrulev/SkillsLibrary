---
name: opentelemetry
description: Use when instrumenting a .NET service with OpenTelemetry (traces, metrics, log correlation, OTLP). Triggers "instrument this with OTel", "add a custom span". Not for log shaping (structured-logging).
disable-model-invocation: true
---

# Observability — OpenTelemetry for .NET

Instruments a .NET service: traces through `Activity`, metrics through `System.Diagnostics.Metrics`, both exported over OTLP to an **OpenTelemetry Collector**, which forwards to Tempo and Prometheus. Logs are `observability/structured-logging-dotnet`; they go to the same Collector.

## Version detection

Read the `TargetFramework` first and key the code to it. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. One call here is version-bound: `Activity.AddException` needs .NET 9. On .NET 8 the OpenTelemetry extension that it replaced, now marked obsolete, is the only one there is.

## Inputs needed

1. **Service name, version and environment**
2. **Collector endpoint** per environment, usually `http://otel-collector:4317`
3. **Sampling** in production: 10% of new traces unless decided otherwise
4. **Database engine and other clients** in use, for the instrumentation below
5. **Domain operations** worth a span or a metric of their own: background work, message handlers, business events

## Setup

```bash
dotnet add package OpenTelemetry.Extensions.Hosting
dotnet add package OpenTelemetry.Exporter.OpenTelemetryProtocol
dotnet add package OpenTelemetry.Instrumentation.AspNetCore
dotnet add package OpenTelemetry.Instrumentation.Http
dotnet add package OpenTelemetry.Instrumentation.Runtime
dotnet add package Npgsql.OpenTelemetry
```

Keep the `OpenTelemetry.*` packages on one release (1.22 here): they are published together, and a mix can fail at runtime. `Npgsql.OpenTelemetry` follows the version of the Npgsql driver.

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .SetSampler(builder.Environment.IsProduction()
            ? new ParentBasedSampler(new TraceIdRatioBasedSampler(0.1))
            : new AlwaysOnSampler())
        .AddAspNetCoreInstrumentation(options =>
        {
            options.RecordException = true;
            options.Filter = context => !context.Request.Path.StartsWithSegments("/health");
        })
        .AddHttpClientInstrumentation(options => options.RecordException = true)
        .AddNpgsql()
        .AddSource("App.*"))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter("App.*"))
    .UseOtlpExporter();
```

The deployment describes the service, and the same variables serve the traces, the metrics and the logs:

```
OTEL_SERVICE_NAME=orders-api
OTEL_RESOURCE_ATTRIBUTES=service.version=1.4.2,deployment.environment=prod
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317
```

- **All three resource attributes are needed**: queries and dashboards join the stores on them. Without `OTEL_SERVICE_NAME` the service reports as `unknown_service`. Newer conventions rename the last one to `deployment.environment.name`; use the name the project's Collector and dashboards query.
- **`UseOtlpExporter`** exports every signal and can stand only once, never beside `AddOtlpExporter`. It also turns on the SDK's own log exporter. With Serilog as the logging stack that one receives nothing, unless Serilog is told to write to other providers; then each line arrives twice.
- **The Collector is the only destination.** Sampling, batching and routing then change without a deploy of the app, which never addresses Tempo or Prometheus itself.
- **`AddSource("App.*")` and `AddMeter("App.*")`** pick up every source and meter with the prefix. One that is named differently records nothing, without an error.
- **The filter leaves health checks out**: they would outnumber the real requests. Add the metrics and OpenAPI paths if the service has them.
- **`RecordException`** on the ASP.NET Core instrumentation sees only what leaves the pipeline. An exception that `UseExceptionHandler` turns into a response is not recorded: log it in the handler.

### Database and other clients

| The service uses | Add | Notes |
|---|---|---|
| PostgreSQL | `Npgsql.OpenTelemetry`, `.AddNpgsql()` | spans come from the driver, so EF Core, Dapper and raw commands all show |
| SQL Server | `OpenTelemetry.Instrumentation.SqlClient`, below | records the SQL text by default; parameter values are off and stay off, because they hold personal data |
| Redis | `OpenTelemetry.Instrumentation.StackExchangeRedis`, `.AddRedisInstrumentation()` | prerelease only on 2026-12-26 |

```csharp
tracing.AddSqlClientInstrumentation(options => options.RecordException = true);
```

**The choice is the driver, not EF Core.** `OpenTelemetry.Instrumentation.EntityFrameworkCore` is still a beta, and beside a driver's instrumentation it records every query twice. Use it only for a database whose driver has none, and then alone.

## Custom spans

```csharp
public sealed class OrderShipper(IShippingLabels labels, OrderMetrics metrics)
{
    private static readonly ActivitySource Source = new("App.Orders");

    public async Task ShipAsync(Guid orderId, string carrier, CancellationToken ct)
    {
        using var activity = Source.StartActivity("order.ship");
        activity?.SetTag("order.id", orderId);

        try
        {
            await labels.PrintAsync(orderId, ct);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }

        metrics.OrderShipped(carrier);
    }
}
```

- **One `ActivitySource` per subsystem**, `static readonly`, named `App.<Area>`. A source created per call is never collected by anything else and costs an allocation each time.
- **The name is the operation** (`order.ship`), never data (`order.ship.42`), so that Tempo can group it. The id goes in a tag, in `dot.case`.
- **The failure path sets the status and adds the exception.** Without them the span of a failed operation looks successful.
- A span wraps an operation that can be slow or can fail. A method that only computes gets none. HTTP and database calls have theirs already.
- Code never decides anything by reading `Activity.Current`: the span is absent when the trace is not sampled.

## Custom metrics

```csharp
public sealed class OrderMetrics
{
    private readonly Counter<long> _shipped;

    public OrderMetrics(IMeterFactory meters) =>
        _shipped = meters.Create("App.Orders").CreateCounter<long>("orders.shipped", "{order}", "Orders shipped");

    public void OrderShipped(string carrier) =>
        _shipped.Add(1, new KeyValuePair<string, object?>("carrier", carrier));
}
```

- **The meter comes from `IMeterFactory`**, which owns its lifetime and lets a test read it alone. Register the class as a singleton. One meter per subsystem, named like its `ActivitySource`.
- `Counter` for a total, `Histogram` for a duration in seconds, `UpDownCounter` for a level such as work in flight. The unit is a parameter and not part of the name; Prometheus shows `orders.shipped` as `orders_shipped_total`.
- **A metric tag has a bounded set of values** (carrier, status, route; at most a few hundred). Each combination is a time series of its own, so an order or user id as a tag exhausts Prometheus. Ids belong on the span.

## Messages and queues

`HttpClient` passes the trace on by itself. A message does not, so the sender writes the context into its headers and the receiver reads it back:

```csharp
public static class TraceHeaders
{
    public static void Write(IDictionary<string, string> headers) =>
        Propagators.DefaultTextMapPropagator.Inject(
            new PropagationContext(Activity.Current?.Context ?? default, Baggage.Current),
            headers,
            (carrier, name, value) => carrier[name] = value);

    public static ActivityContext Read(IReadOnlyDictionary<string, string> headers) =>
        Propagators.DefaultTextMapPropagator.Extract(
            default,
            headers,
            (carrier, name) => carrier.TryGetValue(name, out var value) ? [value] : []).ActivityContext;
}
```

The receiver starts its span with that parent: `Source.StartActivity("order.receive", ActivityKind.Consumer, parent)`. Baggage travels to every service downstream, in clear text: put in it only a field each of them needs, such as a tenant id.

## Sampling

- **Development:** every trace.
- **Production:** 10% of new traces, and always the caller's decision for a trace that is already sampled. That is the `ParentBasedSampler` above; without it, traces break in the middle.
- **"All errors and 1% of the rest"** is tail sampling. It needs the whole trace, so it lives in the Collector, and the app then sends everything.

## Tests

In a unit test: the resource carries the configured name; a source with the prefix is exported (`AddInMemoryExporter`); the health path is filtered out; a failed operation marks its span (`ActivityListener`); a business event counts once with its tags (`MetricCollector<T>` from `Microsoft.Extensions.Diagnostics.Testing`); headers written are read back as the same trace. That a signal arrives in Tempo or Prometheus is not covered by these: report it as unverified.

## Generation steps

1. Settle the five inputs.
2. Add the packages for the clients in use, on one release, and the registration.
3. Set the three `OTEL_` variables in each environment's deployment.
4. Add one source and one meter per subsystem, and instrument the operations from input 5.
5. Pass the context through message headers where the service publishes or consumes.
6. Write the tests above. The Collector's own pipelines are `observability/logs-traces-setup` and `observability/metrics-setup`.
