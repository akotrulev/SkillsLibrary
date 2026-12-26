---
name: structured-logging
description: Use when setting up structured logging in a .NET service with Serilog (JSON, correlation IDs, Loki, redaction). Triggers "set up Serilog". Not for traces or metrics (opentelemetry).
disable-model-invocation: true
---

# Observability — Structured logging with Serilog

Sets up Serilog as the only logging stack of a .NET service. Code logs through `ILogger<T>` with message templates; each line is JSON, carries the trace it belongs to, and reaches Loki through the OpenTelemetry Collector.

## Version detection

Read the `TargetFramework` first. **.NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10:** match the project's framework, report it as a finding, never start new work on it, and never raise it unasked. Nothing here is bound to a framework version. `Serilog.AspNetCore` is: take the major that matches the project's framework.

## Inputs needed

1. **Collector endpoint** per environment, and whether a forwarder already ships the container's output to Loki
2. **Service name, version and environment**, the `OTEL_` variables of `observability/opentelemetry-dotnet`
3. **Types and fields that hold personal or secret data**
4. **Namespaces** that are too talkative

## Setup

```bash
dotnet add package Serilog.AspNetCore
dotnet add package Serilog.Expressions
dotnet add package Serilog.Sinks.OpenTelemetry
```

```csharp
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
```

`AddSerilog` replaces the framework's logger factory, so no console provider has to be removed and no second stack runs beside it.

### One route to Loki

- **The Collector over OTLP is the default.** The sink reads the same `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_SERVICE_NAME` and `OTEL_RESOURCE_ATTRIBUTES` as the traces, and sends the trace id with each record. The Collector needs a `logs` pipeline to Loki.
- **Where a forwarder such as Alloy already ships the container's output**, leave the OpenTelemetry sink out. Both together store every line twice.
- **Fallback: a direct Loki sink** (`Serilog.Sinks.Grafana.Loki`), only where there is neither a Collector nor a forwarder. The app then holds Loki's address and credentials, and a change of backend is a deploy. Its labels are `service`, `environment` and `level`, nothing else.
- `OnBeginSuppressInstrumentation` keeps the sink's own calls out of the traces.

### The JSON line

```csharp
private const string Levels =
    "{Verbose: 'trace', Debug: 'debug', Information: 'info', Warning: 'warn', Error: 'error', Fatal: 'fatal'}";

public static ExpressionTemplate Json { get; } = new(
    "{ {@t, level: " + Levels + "[ToString(@l)], @m, @mt, @x, TraceId: @tr, SpanId: @sp, ..@p} }\n");
```

`TraceId` and `level` are a contract with the rest of the stack: the "jump to trace" link in `observability/logs-traces-setup` looks for `TraceId`, and the queries filter on `level="error"`. Do not rename them. The trace and span ids come from Serilog itself; `Serilog.Enrichers.Span`, which used to add them, is deprecated.

### Levels per namespace

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft.AspNetCore": "Warning",
        "Microsoft.EntityFrameworkCore": "Warning",
        "System.Net.Http.HttpClient": "Warning"
      }
    }
  }
}
```

Without the overrides, the framework writes several lines for each request and hides the service's own. One line per request replaces them:

```csharp
public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app) =>
    app.UseSerilogRequestLogging(options => options.GetLevel = LevelOf);

public static LogEventLevel LevelOf(HttpContext context, double elapsedMs, Exception? exception)
{
    if (exception is not null || context.Response.StatusCode >= 500)
        return LogEventLevel.Error;
    return context.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Debug : LogEventLevel.Information;
}
```

Call `app.UseRequestLogging()` before the endpoints. Health checks drop to `Debug`, unless they fail.

## Writing logs

```csharp
public sealed class InvoiceRun(IInvoiceSender sender, ILogger<InvoiceRun> logger)
{
    public async Task SendAllAsync(Guid tenantId, IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["TenantId"] = tenantId });
        var sent = 0;
        foreach (var orderId in orderIds)
        {
            try
            {
                await sender.SendAsync(orderId, ct);
                sent++;
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Invoice for order {OrderId} was not sent", orderId);
            }
        }

        logger.LogInformation("Sent {SentCount} of {OrderCount} invoices", sent, orderIds.Count);
    }
}
```

- **A message template, never an interpolated string.** The template keeps `OrderId` as a field that Loki can filter on. Interpolation leaves one flat text, a new one for each order.
- **Placeholders in PascalCase, the same name everywhere**: `{OrderId}`, never `{orderId}` or `{id}`. The name is the JSON field.
- **The exception is the first argument.** It keeps its type and stack in a field of its own. `ex.ToString()` in the message loses both.
- **A scope** puts a field that belongs to all the lines, such as the tenant, on each of them.
- **A loop logs its failures and one summary**, not a line per item.
- **Log an exception or rethrow it, not both.** The same failure otherwise appears once per layer.
- `ILogger<T>` everywhere. The static `Log` class and `Console.WriteLine` skip the scopes and cannot be replaced in a test.

```csharp bad
logger.LogInformation($"Order {order.Id} shipped by {carrier}");
logger.LogError("Order {OrderId} failed: {Error}", order.Id, ex.ToString());
```

## Levels

| Level | When |
|---|---|
| `Debug` | detail for one request; off in staging and production |
| `Information` | a domain event worth keeping: an order placed, a job finished |
| `Warning` | recovered: a retry succeeded, a fallback was used |
| `Error` | an operation failed in a way the user or the caller notices |
| `Critical` | the process cannot go on |

**Loki labels are not log fields.** A label value opens a stream of its own, so labels stay coarse: `service`, `environment`, `level`. `OrderId` and `UserId` stay in the line; as labels they slow Loki to a stop.

## Personal and secret data

- **Log the id, not the object.** That needs no masking.
- **The transformation in the setup is the second barrier**: `{@Customer}` then writes only the id. It works only with the `@`. Without it Serilog calls `ToString()`, and a record's prints every property, the email included.
- Never log a request or response body on an authentication, payment or personal-data endpoint, nor a token, password or card number. A pattern that masks them afterwards misses the next format.

## Tests

In a unit test, register an `ILogEventSink` that keeps the lines (`ReadFrom.Services` picks it up) and assert: a line inside a span carries its `TraceId`; a logged customer carries only its id; an overridden namespace is silent; a failed item is logged with its exception. That a line arrives in Loki is not covered by these: report it as unverified.

## Generation steps

1. Settle the four inputs, the route to Loki first.
2. Add the packages and the registration; delete the old `builder.Logging` calls.
3. Add the `Serilog:MinimumLevel` block with its overrides, and `UseRequestLogging`.
4. Add a transformation for each type from input 3.
5. Replace interpolated log calls and `ex.ToString()` in messages. `CA2254` as an error finds the first kind.
6. Write the tests above.
