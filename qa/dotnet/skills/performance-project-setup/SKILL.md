---
name: performance-project-setup
description: Use when starting an NBomber load test project from zero in .NET (layout, package versions, run commands). Triggers "set up an NBomber suite". Not for writing load scenarios (load-testing).
disable-model-invocation: true
---

# Performance Test Project Scaffold (C# / .NET 10)

This skill stands up a **complete, runnable load-test solution from zero**: directory layout, exact tool/library versions, local setup, and the commands to create and run it. It is **standalone** and **composable** — one project in a flat solution sharing a `TestCore` library with the api / ui / mobile modules (see *Expanding into a multi-module solution*).

**Version rule:** new projects target **net10.0** (the library primary); net8 (LTS) / net9 (STS) are supported fallbacks — target them only to match an existing solution's `TargetFramework`, never up-level a down-level repo. Substitute your chosen TFM for `net10.0` everywhere below.

NBomber runs as a **console application**, not an NUnit test project — it has its own runner, scenario model, and HTML/CSV report output. In the flat solution it sits alongside the test projects but simply **does not reference NUnit / `Microsoft.NET.Test.Sdk`** (CPM lists those versions, but only the test projects reference them). Scenario design, thresholds, and the perf-suite review checklist are owned by the `qa-performance-dotnet` skills + `qa/_shared/performance` — this skill owns the **project shell**.

## Tooling & versions

Versions are pinned **once** in `Directory.Packages.props` (CPM); csprojs reference packages **without** a `Version` attribute.

| Concern | Package / tool | Version | Notes |
|---|---|---|---|
| SDK | .NET SDK | **10.0 (LTS)** | `global.json`, C# 14. On a down-level repo pin 8.0/9.0 to match. |
| Project type | console app | — | `dotnet new console`, **not** `nunit`. NBomber owns the runner. |
| Load engine | `NBomber` | **6.7.1** | Scenario/step model + HTML/CSV/markdown reports. 6.0.0 brings a `MessagePack` with known vulnerabilities and fails the restore (`NU1902`, `NU1903`). |
| HTTP plugin | `NBomber.Http` | **7.0.0** | Versioned apart from the engine: 7.0.0 needs `NBomber.Contracts` ≥ 6.4.1, which NBomber 6.7.1 brings. |
| HTTP client | `RestSharp` *(opt)* | **114.1.0** | Or `HttpClient`; reuse the API module's typed clients when composing (below). |
| Data plugin | `NBomber.Data` *(opt)* | **6.2.0** | Feed CSV/JSON datasets into steps. |
| Reporting | NBomber built-in + `Allure.Net.Commons` *(opt)* | **2.15.0** | NBomber emits its own report; Allure attachment owned by `qa-reporting-dotnet`. |

NBomber's HTML report is self-contained — you do not need the Allure CLI to read results, unlike the functional modules.

## Prerequisites & local setup

```bash
dotnet --version
# The target environment must be reachable and SAFE to load-test (a dedicated perf/staging env
# — never production without sign-off). Auth: a pre-fetched token or M2M client creds (test-login-tokens).
```

Performance has the lightest local toolchain (no browsers, no emulators) but the strictest **environment** discipline: confirm the target tolerates load and thresholds reflect a real SLA before running.

## Project layout (standalone)

```
<Product>/                              # git repo root = solution root (flat projects)
├── <Product>.sln
├── global.json                         ┐
├── Directory.Build.props               │ solution-scoped, shared by every project
├── Directory.Packages.props            │ (CPM version table)
├── .editorconfig · BannedSymbols.txt   │ (analyzer set)
├── nuget.config                        ┘
├── .gitignore
├── TestCore/                           # ← shared library (composition seam)
│   ├── Configuration/
│   ├── Http/                           # client/auth factory (shared with the API module)
│   ├── GlobalUsings.cs
│   └── TestCore.csproj
└── PerfTests/                          # CONSOLE app, not nunit — no test-host packages
    ├── Scenarios/                      # one file per scenario (OrdersAverage, etc.)
    ├── Datasets/                       # CSV/JSON feeders (NBomber.Data)
    ├── Thresholds/                     # SLA assertions / report-failure rules
    ├── Program.cs                      # NBomberRunner.RegisterScenarios(...).Run()
    ├── appsettings.json                # ┐ per-project config — base URL, virtual users,
    ├── appsettings.staging.json        # │ duration, SLA; independently dockerizable
    ├── Dockerfile                      # │
    ├── GlobalUsings.cs                 # │
    ├── README.md                       # ┘
    └── PerfTests.csproj                # references TestCore (no NUnit / Microsoft.NET.Test.Sdk)
```

## Create from zero

```bash
mkdir <Product> && cd <Product>
git init
dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature
dotnet new sln -n <Product>

dotnet new classlib -o TestCore  -f net10.0
dotnet new console  -o PerfTests -f net10.0
rm TestCore/Class1.cs
dotnet sln add TestCore PerfTests
dotnet add PerfTests reference TestCore

# Create the root files below FIRST, then add the packages versionlessly:
dotnet add PerfTests package NBomber
dotnet add PerfTests package NBomber.Http

dotnet build        # exit gate: 0 errors, 0 warnings
dotnet run --project PerfTests          # runs the scenarios, writes ./perf-reports
```

`Directory.Packages.props` holds the versions of the table above plus the four analyzer pins; it and the analyzer files (`Directory.Build.props`, `.editorconfig`, `BannedSymbols.txt`) come from [`api-project-setup/references/analyzers.md`](../api-project-setup/references/analyzers.md):

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="NBomber" Version="6.7.1" />
    <PackageVersion Include="NBomber.Http" Version="7.0.0" />
    <PackageVersion Include="StyleCop.Analyzers" Version="1.3.180" />
    <PackageVersion Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" Version="5.6.0" />
    <PackageVersion Include="Microsoft.VisualStudio.Threading.Analyzers" Version="18.13.4" />
    <PackageVersion Include="NUnit.Analyzers" Version="4.16.0" />
  </ItemGroup>
</Project>
```

**Key difference:** `PerfTests.csproj` references **only** NBomber packages — never `NUnit` / `Microsoft.NET.Test.Sdk`, even though CPM may list their versions for sibling test projects. The entry point runs a scenario and returns the exit code of the SLO gate; seeding, the scenarios and `SloGate` are `load-testing`'s:

```csharp
NodeStats run = NBomberRunner
    .RegisterScenarios(OrdersAverage.Build(orderIds))
    .WithReportFolder("perf-reports")
    .WithReportFormats(ReportFormat.Html, ReportFormat.Csv)
    .Run();

return SloGate.ExitCode(run);
```

## Run

```bash
dotnet run --project PerfTests
ASPNETCORE_ENVIRONMENT=staging dotnet run --project PerfTests
# The HTML report lands in ./perf-reports/ of the directory the command runs in
```

CI gates on the exit code `SloGate` returns: `Run()` alone leaves it at `0` when a threshold fails — owned by `qa-cicd-dotnet` (perf gate) and `qa/_shared/performance`.

## Conventions (the shell only)

The standards the shell must meet are the qa-dotnet rule files, not a list here: `performance.md`, `suite-config.md` and `analyzers.md`. Tell the user to install them with the shell (`/qa-dotnet:rules` copies them into `.claude/rules/qa-dotnet/`); until then read the plugin's copies in `qa/dotnet/skills/rules/`. Where they and this skill's recipes disagree, the rule files win.

Scenario shapes, injection profiles, threshold tuning, and the review checklist are owned by `qa-performance-dotnet` (`load-testing`) and `qa/_shared/performance`. Defer to them.

## Expanding into a multi-module solution

Flat solution + shared `TestCore` + CPM make this purely additive. The most common pairing is **performance + api** (reuse the typed clients to drive load):

1. Install `qa-api-dotnet` and run its scaffold **inside this repo**, skipping `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.config`, the `.sln`, and `TestCore` (already present).
2. Add the API test project (`dotnet new classlib -o ApiTests`, `dotnet sln add ApiTests`, `dotnet add ApiTests reference TestCore`) and its packages. The API project references NUnit/test-host; **`PerfTests` still must not** — that separation is per-project, so there is nothing to scope or merge.
3. Promote the typed clients + auth/config into `TestCore`; both the perf scenarios and the API tests consume them.
4. `dotnet run --project PerfTests` runs load; `dotnet test` runs the functional suites. Add `.slnf` filters per discipline. UI (`UiTests`) and mobile (`AppiumTests`) fold in the same way (each its own NUnit project with its own config).

## Setup checklist

- [ ] `global.json` pins SDK 10.0 (or the repo's 8.0/9.0); `Directory.Packages.props` (CPM) is the only version source; csprojs versionless
- [ ] `Directory.Build.props` carries settings only
- [ ] `TestCore` is a shared library; `PerfTests` references it
- [ ] `PerfTests` is a **console app** and references **no** NUnit / `Microsoft.NET.Test.Sdk` packages
- [ ] Target environment confirmed safe to load-test; auth token/creds sourced from config
- [ ] Every scenario has an explicit, SLA-derived threshold
- [ ] Load profile (VUs, ramp, duration, URL) read from per-project `appsettings.<env>.json`
- [ ] `dotnet build` clean; `dotnet run` produces an HTML report under `perf-reports/`.
