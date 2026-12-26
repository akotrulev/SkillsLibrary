# Deep-dive details — `qa-dotnet:load-testing`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## SLO-shaped assertions (thresholds)

NBomber has **two** ways to turn a run into a pass/fail gate. Use both: runtime thresholds for early-abort + report visibility, and a post-run stats check for the deterministic CI exit code.

### Runtime thresholds — `.WithThresholds` (NBomber ≥ 5.8)

Runtime thresholds are evaluated **every 5 seconds during the test**, surface in the HTML report, and can abort a doomed run early. They sit on
the scenario; `OrdersAverage` in `SKILL.md` carries these four:

```csharp
ScenarioProps scenario = Scenario.Create("orders_average", ctx => OrderRequests.GetAnyAsync(http, ctx, orderIds))
    .WithLoadSimulations(
        Simulation.Inject(rate: 50, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(5)))
    .WithThresholds(
        Threshold.Create(stats => stats.Fail.Request.Percent < 1),
        Threshold.Create(stats => stats.Ok.Latency.Percent95 < 300),
        Threshold.Create(stats => stats.Ok.Request.RPS > 30, startCheckAfter: TimeSpan.FromSeconds(90)),
        Threshold.Create(stats => !stats.Fail.StatusCodes.Exists("ServiceUnavailable"), abortWhenErrorCount: 5));
```

| Threshold | Fails when |
|---|---|
| `Fail.Request.Percent < 1` | failures reach 1%. `Percent` is a whole number, so a finer rate such as 0.5% belongs to the post-run check |
| `Ok.Latency.Percent95 < 300` | p95 of the successful requests reaches 300 ms |
| `Ok.Request.RPS > 30` | throughput is not above the floor; `startCheckAfter` skips the ramp-up |
| `!…StatusCodes.Exists("ServiceUnavailable")` | the service answered `503`; `abortWhenErrorCount: 5` stops the whole run at the fifth failed check |

A scenario's own counter is created with `Metric.CreateCounter`, registered in `WithInit` and read by its own `Threshold.Create` overload:

```csharp
ICounter retries = Metric.CreateCounter("retries", unitOfMeasure: "requests");

ScenarioProps scenario = Scenario.Create("orders_average", async ctx =>
{
    Response<HttpResponseMessage> response = await http.SendRequest(Http.CreateRequest("GET", $"{Env.BaseUrl}/orders"));
    if (response.IsError)
    {
        retries.Add(1);
    }

    return response;
})
.WithInit(ctx =>
{
    ctx.RegisterMetric(retries);
    return Task.CompletedTask;
})
.WithThresholds(Threshold.Create(metrics => metrics.Counters.Get("retries").Value < 100));
```

### Post-run stats check — the CI exit code

A failed threshold marks the report and leaves the exit code at `0`. The **build gate** is a check of the final stats in `SloGate.cs`, whose
result `Program.cs` returns:

```csharp
using NBomber.Contracts.Stats;

namespace PerfTests;

public static class SloGate
{
    private const double MaxP95Ms = 300;
    private const double MaxFailureRate = 0.005;

    public static int ExitCode(NodeStats run)
    {
        IEnumerable<ScenarioStats> breaches = run.ScenarioStats.Where(IsBreached);
        return breaches.Any() || run.Thresholds.Any(threshold => threshold.IsFailed) ? 1 : 0;
    }

    private static bool IsBreached(ScenarioStats scenario)
    {
        double requests = scenario.Ok.Request.Count + scenario.Fail.Request.Count;
        return requests == 0
            || scenario.Ok.Latency.Percent95 > MaxP95Ms
            || scenario.Fail.Request.Count / requests > MaxFailureRate;
    }
}
```

- 300 ms is the p95 SLO and 0.005 the error-rate SLO (0.5%). A run that sent nothing is a breach, not a pass.
- It is explicit and unit-testable; keep the runtime thresholds for fail-fast and for the report.

## Streaming metrics

For live correlation with the service's own metrics during a long run:

```csharp
InfluxDBClientOptions options = new(Env.InfluxUrl) { Token = Env.InfluxToken, Org = "qa", Bucket = "nbomber" };

NBomberRunner
    .RegisterScenarios(scenario)
    .WithReportingSinks(new InfluxDBSink(new InfluxDBClient(options)))
    .Run();
```

Grafana dashboards (`observability/dashboards`) then show client and server metrics on one chart.
