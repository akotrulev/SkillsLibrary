---
name: load-testing
description: Use when designing or writing NBomber load/performance tests in .NET (average, spike, ramp). Triggers "write a NBomber test for endpoint X". Not for fault injection (failure-injection-testing).
disable-model-invocation: true
---

# QA — Performance Testing with NBomber (.NET 10)

Authors NBomber 6.x scenarios in C# against deployed services. NBomber is the right tool when the team strongly prefers writing perf tests in C# (shared DTOs / clients with the production code) and wants full .NET DSL access. For all other cases default to k6 (`qa/typescript/skills/load-testing`).

## Stack

- **Runtime**: .NET 10 (8/9 supported: match the project)
- **Package**: `NBomber` 6.x, `NBomber.Http` 7.x for HTTP, `NBomber.Sinks.InfluxDB` / `NBomber.Sinks.Timescale` for streaming metrics (optional)
- **Test host**: a standalone console app (`PerfTests/PerfTests.csproj`) — **not** an NUnit / xUnit fixture, NBomber is its own runner.

```
PerfTests/
├── PerfTests.csproj            ← <OutputType>Exe</OutputType>
├── Program.cs                  ← entry point — picks scenario from args
├── Env.cs                      ← BASE_URL / AUTH_TOKEN, required
├── OrderSeeder.cs              ← seed / cleanup
├── SloGate.cs                  ← the exit code
└── Scenarios/
    ├── OrderRequests.cs        ← the request the scenarios share
    ├── OrdersSmoke.cs
    ├── OrdersAverage.cs
    ├── OrdersSpike.cs
    └── OrdersSoak.cs
```

## Average-load scenario

The four order scenarios send the same request, so it has one home, `Scenarios/OrderRequests.cs`:

```csharp
using NBomber.Contracts;
using NBomber.Http.CSharp;

namespace PerfTests.Scenarios;

public static class OrderRequests
{
    public static async Task<IResponse> GetAnyAsync(HttpClient http, IScenarioContext ctx, IReadOnlyList<string> orderIds)
    {
        string orderId = orderIds[ctx.Random.Next(orderIds.Count)];
        HttpRequestMessage request = Http.CreateRequest("GET", $"{Env.BaseUrl}/orders/{orderId}")
            .WithHeader("Authorization", $"Bearer {Env.Token}");

        return await http.SendRequest(request);
    }
}
```

`Scenarios/OrdersAverage.cs` gives it a load profile and thresholds:

```csharp
using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Http.CSharp;

namespace PerfTests.Scenarios;

public static class OrdersAverage
{
    public static ScenarioProps Build(IReadOnlyList<string> orderIds)
    {
        HttpClient http = Http.CreateDefaultClient();

        return Scenario.Create("orders_average", ctx => OrderRequests.GetAnyAsync(http, ctx, orderIds))
            .WithLoadSimulations(
                Simulation.RampingInject(rate: 50, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(1)),
                Simulation.Inject(rate: 50, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(5)))
            .WithThresholds(
                Threshold.Create(stats => stats.Fail.Request.Percent < 1),
                Threshold.Create(stats => stats.Ok.Latency.Percent95 < 300),
                Threshold.Create(stats => stats.Ok.Request.RPS > 30, startCheckAfter: TimeSpan.FromSeconds(90)),
                Threshold.Create(stats => !stats.Fail.StatusCodes.Exists("ServiceUnavailable"), abortWhenErrorCount: 5));
    }
}
```

- `Simulation.Inject` / `RampingInject` are the **open-loop** simulations, the right default for "we want N RPS".
  `KeepConstant` / `RampingConstant` are closed-loop (concurrency-targeted).
- `SendRequest` counts a 2xx as OK and any other answer as failed, and records the status by its **name**: a threshold looks for
  `"ServiceUnavailable"`, and one that looks for `"503"` never matches.
- `NBomber.Http` 6.x spells the call `Http.Send(http, request)`; 7.x marks that obsolete.

## Entry point — pick scenario by argument

`Program.cs` seeds the orders, runs one scenario, returns the exit code of the SLO gate (`references/details.md`) and deletes what it seeded:

```csharp
using System.Net.Http.Headers;
using NBomber.Contracts;
using NBomber.Contracts.Stats;
using NBomber.CSharp;
using PerfTests;
using PerfTests.Scenarios;

string name = args.Length > 0 ? args[0] : "average";
using HttpClient api = new() { BaseAddress = new Uri($"{Env.BaseUrl}/") };
api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Env.Token);
OrderSeeder seeder = new(api);
IReadOnlyList<string> orderIds = await seeder.SeedAsync(50);
try
{
    ScenarioProps scenario = name switch
    {
        "average" => OrdersAverage.Build(orderIds),
        "smoke" => OrdersSmoke.Build(orderIds),
        "spike" => OrdersSpike.Build(orderIds),
        "soak" => OrdersSoak.Build(orderIds),
        _ => throw new ArgumentException($"unknown scenario: {name}"),
    };

    NodeStats run = NBomberRunner
        .RegisterScenarios(scenario)
        .WithReportFolder("perf-reports")
        .WithReportFormats(ReportFormat.Html, ReportFormat.Csv, ReportFormat.Md)
        .WithReportingInterval(TimeSpan.FromSeconds(15))
        .WithTestSuite("orders")
        .WithTestName(name)
        .Run();

    return SloGate.ExitCode(run);
}
finally
{
    await seeder.DeleteAsync(orderIds);
}
```

Run: `dotnet run --project PerfTests -- average`. `Run()` returns normally when a threshold fails, so without the returned exit code the pipeline
stays green. The report folder is relative to the directory the command runs in, not to the project.

## Smoke (1-minute PR gate)

The other profiles are the same `Build` method with another simulation; `SloGate` judges every one of them:

```csharp
return Scenario.Create("orders_smoke", ctx => OrderRequests.GetAnyAsync(http, ctx, orderIds))
    .WithLoadSimulations(
        Simulation.Inject(rate: 5, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(1)));
```

## Spike

```csharp
return Scenario.Create("orders_spike", ctx => OrderRequests.GetAnyAsync(http, ctx, orderIds))
    .WithLoadSimulations(
        Simulation.Inject(rate: 10, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(1)),
        Simulation.RampingInject(rate: 500, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromSeconds(10)),
        Simulation.Inject(rate: 500, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(1)),
        Simulation.RampingInject(rate: 10, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(1)));
```

## Soak (4-hour endurance)

```csharp
return Scenario.Create("orders_soak", ctx => OrderRequests.GetAnyAsync(http, ctx, orderIds))
    .WithLoadSimulations(
        Simulation.Inject(rate: 100, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromHours(4)));
```

Watch the **slope** in the HTML report — latency drifting upward over the 4 hours is the leak the soak is meant to catch.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **SLO-shaped assertions (thresholds)** and **streaming metrics** (InfluxDB).

## Step types (multi-step scenarios)

For "log in → fetch → check" flows, each hop is a `Step.Run`:

```csharp
using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Http;
using NBomber.Http.CSharp;

namespace PerfTests.Scenarios;

public static class Checkout
{
    public static ScenarioProps Build()
    {
        HttpClient http = Http.CreateDefaultClient();

        return Scenario.Create("checkout", async ctx =>
        {
            Response<HttpResponse<LoginResponse>> login = await Step.Run("login", ctx, async () =>
                await http.SendRequest<LoginResponse>(
                    Http.CreateRequest("POST", $"{Env.BaseUrl}/auth/login")
                        .WithJsonBody(new { user = "perf-001", password = Env.LoadUserPassword })));

            string token = login.Payload.Value.Data.AccessToken;

            return await Step.Run("checkout", ctx, async () =>
                await http.SendRequest(
                    Http.CreateRequest("POST", $"{Env.BaseUrl}/checkout")
                        .WithHeader("Authorization", $"Bearer {token}")
                        .WithJsonBody(new { cartId = $"perf-{ctx.ScenarioInfo.InstanceNumber}-{ctx.InvocationNumber}" })));
        })
        .WithLoadSimulations(
            Simulation.Inject(rate: 5, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromMinutes(5)));
    }

    private sealed record LoginResponse(string AccessToken);
}
```

- Per-step latencies appear in the HTML report, so you see where the time goes.
- `SendRequest<T>` deserializes the body into `Payload.Value.Data`; a 2xx that is not the expected JSON counts as failed.
- A failed `login` step ends the iteration there (see *Conventions*), so the next step never runs without a token.

## Seeded data

`OrderSeeder.cs` creates the orders through the application's API and deletes them. Where the suite shares a typed client with the production
code, the seeder takes that client instead of an `HttpClient`:

```csharp
using System.Net.Http.Json;

namespace PerfTests;

public sealed class OrderSeeder(HttpClient api)
{
    public async Task<IReadOnlyList<string>> SeedAsync(int count)
    {
        List<string> ids = [];
        foreach (int number in Enumerable.Range(1, count))
        {
            string id = $"perf-{Guid.NewGuid():N}";
            using HttpResponseMessage response = await api.PostAsJsonAsync("orders", new { id, number });
            response.EnsureSuccessStatusCode();
            ids.Add(id);
        }

        return ids;
    }

    public async Task DeleteAsync(IEnumerable<string> ids)
    {
        foreach (string id in ids)
        {
            using HttpResponseMessage response = await api.DeleteAsync($"orders/{id}");
            response.EnsureSuccessStatusCode();
        }
    }
}
```

`Program.cs` above calls it around the run. Namespace fixture ids per run (`perf-<guid>`) so parallel runs don't collide.

## Data feeders

When each iteration needs different input — a unique user, a different product id, a randomized payload — use `DataFeed`. The source can be a CSV/JSON file (via the `NBomber.Data` package), an in-memory collection, or anything `IEnumerable<T>`.

```csharp
using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Data;
using NBomber.Http.CSharp;

namespace PerfTests.Scenarios;

public static class UserOrders
{
    public static ScenarioProps Build()
    {
        HttpClient http = Http.CreateDefaultClient();
        IDataFeed<PerfUser> users = DataFeed.Constant(Data.LoadCsv<PerfUser>("test-data/users.csv"));

        return Scenario.Create("user_orders", async ctx =>
        {
            PerfUser user = users.GetNextItem(ctx.ScenarioInfo);
            HttpRequestMessage request = Http.CreateRequest("GET", $"{Env.BaseUrl}/users/{user.Id}/orders")
                .WithHeader("Authorization", $"Bearer {user.Token}");

            return await http.SendRequest(request);
        })
        .WithLoadSimulations(
            Simulation.KeepConstant(copies: 3, during: TimeSpan.FromMinutes(5)));
    }

    public sealed record PerfUser(int Id, string Email, string Token);
}
```

`LoadCsv` takes a local path, relative to the directory the run starts in, or an `https://` URL. A file with tokens is written by the job, never committed.

Three feed types — picking the right one matters more than people expect:

| Feed | Semantics | Use when |
|------|-----------|----------|
| `DataFeed.Random(items)` | random pick per call | data needn't be unique per iteration (product ids, search terms) |
| `DataFeed.Constant(items)` | **one item per virtual user**, stable for that VU's whole life | each VU needs a stable identity — the login case. VU #5 always logs in as `users[5]`. **Need ≥ as many items as `copies`** or NBomber recycles. |
| `DataFeed.Circular(items)` | round-robin, restarts at the end | predictable ordered replay; every datum gets exercised |

`Constant` is the trap: if you `Random` the user on every iteration of a stateful API you thrash session state and get unrealistic numbers. For a per-VU stable session, use `Constant` and read once at the top of the lambda.

**Per-iteration uniqueness without a file** — combine the VU index and the per-VU iteration counter:

```csharp
string email = $"loadtest+{ctx.ScenarioInfo.InstanceNumber}-{ctx.InvocationNumber}@example.com";
```

`InstanceNumber` is the VU index, `InvocationNumber` the per-VU iteration count — together they're unique with no shared state. For realistic synthetic data, `Bogus` works inside a scenario (`new Faker<NewUser>().RuleFor(...)`). Use `ctx.Random` for random values, never `Random.Shared`.

## Tool version pinning

Pin every NuGet reference to an exact version, in `Directory.Packages.props` where the solution has one (read on NuGet on 2026-12-26):

```xml
<PackageReference Include="NBomber"      Version="6.7.1" />
<PackageReference Include="NBomber.Http" Version="7.0.0" />
<PackageReference Include="NBomber.Data" Version="6.2.0" />  <!-- only if using DataFeed -->
```

Never use a floating version (`6.*`). NBomber 6.0.0 brings a `MessagePack` with known vulnerabilities, which fails the restore where warnings are errors (`NU1902`, `NU1903`); 6.7.1 has none. Note: runtime `.WithThresholds` requires NBomber **≥ 5.8** — 6.x covers it.

## CI integration

### GitHub Actions

```yaml
perf-smoke:
  runs-on: ubuntu-latest
  if: github.event_name == 'pull_request'
  steps:
    - uses: actions/checkout@v4
    - uses: actions/setup-dotnet@v4
      with: { dotnet-version: '10.0.x' }
    - name: NBomber smoke
      env:
        BASE_URL:   ${{ secrets.STAGING_URL }}
        AUTH_TOKEN: ${{ secrets.STAGING_TOKEN }}
      run: dotnet run --project PerfTests -- smoke
    - uses: actions/upload-artifact@v4
      if: always()
      with:
        name: nbomber-report
        path: perf-reports
```

### Azure Pipelines

```yaml
- task: UseDotNet@2
  inputs: { version: '10.0.x' }

- script: dotnet run --project PerfTests -- smoke
  displayName: NBomber smoke
  env:
    BASE_URL:   $(STAGING_URL)
    AUTH_TOKEN: $(STAGING_TOKEN)

- task: PublishBuildArtifacts@1
  condition: always()
  inputs:
    PathtoPublish: perf-reports
    ArtifactName: nbomber-report
```

For the HTML report, use the `PublishHtmlReport@1` task pointing at `perf-reports/nbomber_report_*.html`.

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `performance.md` and `suite-config.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- Per-step latency via `Step.Run` when a scenario has several HTTP hops; a single-call scenario does without it.
- Pair the post-run stats check with runtime `.WithThresholds` for fail-fast and report annotations.
- `ctx.ScenarioInfo.InstanceNumber` + `ctx.InvocationNumber` for per-iteration uniqueness without shared state.
- Setup calls live in `OrderSeeder.cs`, never inline in a scenario. `Env.*` loads settings from environment variables.
- A failing `Step.Run` restarts the whole iteration by default; set `.WithRestartIterationOnFail(false)` when failed iterations must be counted and the run continue.
- `.WithoutWarmUp()` only for fast local iteration; reports under `WithReportFolder(...)`, published as a CI artifact.

## Generation steps

1. Confirm tool (NBomber chosen over k6 because team prefers C#), workload model, SLO targets, target environment. (See `_shared`.)
2. Create `PerfTests/PerfTests.csproj` as `<OutputType>Exe</OutputType>`; add `NBomber` + `NBomber.Http` pinned.
3. Author `Env.cs` (env-var loader), `OrderSeeder.cs` (seed + cleanup via the production client), `Scenarios/<Name>.cs`.
4. Wire `Program.cs` to pick a scenario by CLI arg, run NBomberRunner, then exit non-zero on threshold breach.
5. Add CI step (smoke on PR; full on release). Publish `perf-reports/` as a CI artifact.
6. Run locally; review per-step latencies; confirm the test fails when an SLO is breached.
7. Add the report to the release / change notes (see `_shared` template).
