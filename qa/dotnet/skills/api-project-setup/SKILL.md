---
name: api-project-setup
description: Use when starting a RestSharp + NUnit API test project from zero in .NET (layout, package versions, run commands). Triggers "scaffold an API test project". Not for adding tests (api-tests).
disable-model-invocation: true
---

# API Test Project Scaffold (C# / .NET 10)

This skill stands up a **complete, runnable API test solution from zero**: directory layout, the exact tool and library versions, the local-machine setup, and the commands to create and run it. It is one project in a flat solution, sharing a `TestCore` class library with the UI / mobile / performance modules.

**Version rule:** new projects target **net10.0** (the library primary). net8 (LTS, supported to Nov 2026) and net9 (STS) are supported fallbacks — target them **only** to match an existing solution's `TargetFramework`; never up-level a down-level repo. When adding this suite into an existing solution, adopt that solution's TFM. Substitute your chosen TFM for `net10.0` everywhere below.

The structure follows the established dotnet layout: **flat projects at the solution root** (no `src/`/`tests/` nesting), **per-project config** so each suite is independently configurable/dockerizable, a shared **`TestCore`**, and **Central Package Management (CPM)** so versions are pinned once. Authoring conventions (DTOs, typed clients, test bodies, builders, deep verification) live in the `qa-api-dotnet` skills — this skill owns the **project shell**.

## Tooling & versions

Versions are pinned **once** in `Directory.Packages.props` (CPM) — each `.csproj` references packages **without** a `Version` attribute. Do not put `<PackageReference Version=…>` in project files (that triggers `NU1008` under CPM).

| Concern | Package / tool | Version | Notes |
|---|---|---|---|
| SDK | .NET SDK | **10.0 (LTS)** | Pin in `global.json` (`rollForward: latestFeature`). C# 14. On a down-level repo pin 8.0/9.0 to match. |
| Test runner | `NUnit` | **4.6.1** | Stay on 4.x (NUnit 5 changes `Assert.ThrowsAsync`). It is the assertion library too: `Assert.That` with a constraint. |
| Test adapter | `NUnit3TestAdapter` | **6.3.1** | Runs NUnit 4. Required for `dotnet test` discovery. |
| Test host | `Microsoft.NET.Test.Sdk` | **18.10.1** | |
| HTTP client | `RestSharp` | **114.1.0** | Post-v107 async-first fluent API (`RestClient` + `RestRequest`); no legacy `IRestResponse`. |
| Analyzers | StyleCop, banned APIs, threading, NUnit | the reference's | [`references/analyzers.md`](references/analyzers.md) holds the packages, their pins and the files. The build fails on `var`, a fixed wait or a style finding. |
| JSON | `System.Text.Json` | **matches TFM** | Ships in the shared framework — reference explicitly only if a transitive pin is needed (`10.0.0` on net10, `8.0.5` on net8). Default serializer; no Newtonsoft unless a spec forces it. |
| Reporting | `Allure.NUnit` | **2.15.0** | Wiring owned by `qa-reporting-dotnet`; this scaffold only leaves the per-project `allureConfig.json` hook. |
| Allure CLI | not a NuGet tool | — | Installed and pinned by `qa/reporting/dotnet/skills/test-reports`; this scaffold installs none. |

Optional, add only when the spec demands it: `Testcontainers.PostgreSql` 4.16.0 (real-DB verification), `PactNet` (contracts), gRPC (`Grpc.Net.Client` 2.66.0), GraphQL.

## Prerequisites & local setup

```bash
dotnet --version            # expect 10.0.x (or the repo's pinned 8.0.x / 9.0.x)
docker --version            # only if you add Testcontainers-backed DB verification
# Allure CLI: see qa/reporting/dotnet/skills/test-reports
```

A private package feed is the committed `nuget.config` of `qa/cicd/dotnet/skills/ci-pipelines`, "A private package feed", with its credential in the environment.

## Project layout (standalone)

```
<Product>/                              # git repo root = solution root (flat projects)
├── <Product>.slnx
├── global.json                         # pins SDK 10.0         ┐
├── Directory.Build.props               # settings, analyzers  │ solution-scoped,
├── .editorconfig                       # rule severities      │ shared by every project
├── BannedSymbols.txt                   # banned APIs          │
├── Directory.Packages.props            # CPM: every version   │
├── nuget.config                        # package sources      ┘
├── .gitignore
├── TestCore/                           # ← shared library (composition seam)
│   ├── Configuration/                  # Env.cs — the one config loader
│   ├── Http/                           # RestClient factory, auth/log handlers
│   ├── Reporting/                      # Allure steps and attachments
│   ├── Builders/                       # builder / ObjectMother base
│   ├── GlobalUsings.cs
│   └── TestCore.csproj                 # PackageReferences WITHOUT Version (CPM)
└── ApiTests/                           # this discipline's project
    ├── Clients/                        # one typed client per service
    ├── Models/                         # request/response DTOs (records)
    ├── TestData/                       # per-domain builders / fixtures
    ├── Auth/                           # token provider (qa-dotnet:test-login-tokens)
    ├── Tests/                          # grouped by service / feature
    ├── Specs/                          # stored OpenAPI assets: {service}-openapi-YYYY-MM-DD.json
    ├── Tools/                          # one-off scripts / spec downloaders
    ├── allureConfig.json               # ┐ per-project config — keeps the
    ├── appsettings.json                # │ suite independently configurable
    ├── .env.example                    # │ and dockerizable
    ├── Dockerfile                      # │ (CI shards this suite on its own)
    ├── GlobalUsings.cs                 # │
    ├── README.md                       # ┘ run instructions for this suite
    └── ApiTests.csproj                 # references TestCore
```

Each test project owns its `appsettings`, `allureConfig` and `Dockerfile`, so it runs and ships on its own. Versions, build settings and analyzers live in the root files. In an application's repository the suite's projects and these files go in `tests/`, so the style rules do not reach the application's code: `references/analyzers.md`, "Where the files go".

## Create from zero

```bash
mkdir <Product> && cd <Product>
git init
dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature
dotnet new sln -n <Product>

dotnet new classlib -o TestCore -f net10.0
dotnet new classlib -o ApiTests -f net10.0
rm TestCore/Class1.cs ApiTests/Class1.cs
dotnet sln add TestCore ApiTests
dotnet add ApiTests reference TestCore
```

Now create the four root files below, then add the packages, so that `dotnet add package` writes a versionless `<PackageReference>`.
`dotnet new nunit` is not used: its csproj carries inline versions, which fail restore under CPM (`NU1008`).

```bash
for p in Microsoft.NET.Test.Sdk NUnit NUnit3TestAdapter RestSharp Allure.NUnit; do
  dotnet add ApiTests package $p
done
dotnet build
```

The exit gate of the scaffold is that build with the files of *Configuration* and *The first client and test* in place: 0 errors, 0 warnings.

`Directory.Packages.props` — the single version table (CPM):

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.10.1" />
    <PackageVersion Include="NUnit" Version="4.6.1" />
    <PackageVersion Include="NUnit3TestAdapter" Version="6.3.1" />
    <PackageVersion Include="RestSharp" Version="114.1.0" />
    <PackageVersion Include="Allure.NUnit" Version="2.15.0" />
  </ItemGroup>
</Project>
```

The analyzer set is [`references/analyzers.md`](references/analyzers.md): add its four `PackageVersion` lines to the table above, and
create `Directory.Build.props`, `.editorconfig` and `BannedSymbols.txt` as it gives them. There is no `stylecop.json`. `Directory.Build.props`
holds settings and analyzer references, never a version; the target framework, implicit usings and nullable are already in each
`.csproj` that `dotnet new` wrote. Prove it once: change one local to `var` and the build fails with `IDE0008`. Then change it back.

Each project then references only what it needs, versionless, e.g. `ApiTests.csproj`. The `Content` line needs both files: `appsettings.json` below, `allureConfig.json` from `qa/reporting/dotnet/skills/test-reports`:

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.NET.Test.Sdk" />
  <PackageReference Include="NUnit" />
  <PackageReference Include="NUnit3TestAdapter" />
  <PackageReference Include="RestSharp" />
  <PackageReference Include="Allure.NUnit" />
</ItemGroup>
<ItemGroup>
  <Content Include="appsettings.json;allureConfig.json" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

## Configuration

**One loader, one precedence:** an environment variable overrides `appsettings.json`, which holds only committed, non-secret defaults. Secrets (the `AUTH0_*` variables of `test-login-tokens`) have no committed value: they come from the environment, and `.env.example` lists their names with empty values. `TestCore/Configuration/Env.cs` declares one name constant and one typed getter per key that code reads, and a missing key fails naming it:

```csharp
using System.Text.Json;

namespace Example.TestCore.Configuration;

public static class Env
{
    private const string ApiBaseUrlKey = "API_BASE_URL";

    private static readonly Dictionary<string, string> Defaults = LoadDefaults();

    public static Uri ApiBaseUrl => new(Required(ApiBaseUrlKey));

    private static string Required(string key)
    {
        string? value = Environment.GetEnvironmentVariable(key) ?? Defaults.GetValueOrDefault(key);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Configuration key {key} is not set: export it or add it to appsettings.json");
        }

        return value;
    }

    private static Dictionary<string, string> LoadDefaults()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
    }
}
```

`ApiTests/appsettings.json` keys are the variable names: `{ "API_BASE_URL": "https://api.staging.example.test" }`. Add a key only with the getter that reads it. The route walk brings `TEST_ENVIRONMENT`, whose getter `IsProduction` is in the `Env.cs` of `test-shapes`; it gets no default in `appsettings.json`.

When the service under test is not .NET (a container image or a prebuilt binary), the suite starts it and exports its mapped port as `API_BASE_URL`: see [`references/non-dotnet-service.md`](references/non-dotnet-service.md).

## The first client and test

Copy four files from [`test-shapes/assets/`](../test-shapes/SKILL.md) into the same folders of `ApiTests/`: `Clients/BaseApiClient.cs`,
`Models/ProblemDto.cs`, `Support/BaseApiTest.cs` and `Support/TeardownRegistry.cs`. In `BaseApiClient.cs`, `Example.ApiTests.Configuration`
becomes `Example.TestCore.Configuration`, and that `using` moves below `Example.ApiTests.Models` (`SA1210` keeps them sorted).

The one smoke test proves the wiring. `ApiTests/Clients/HealthClient.cs`, with the service's own health path:

```csharp
using RestSharp;

namespace Example.ApiTests.Clients;

public sealed class HealthClient() : BaseApiClient(token: string.Empty)
{
    private const string HealthPath = "/health";

    public Task<RestResponse> GetAsync() => SendAsync(new RestRequest(HealthPath));
}
```

`ApiTests/Tests/SmokeTests.cs`:

```csharp
using System.Net;
using Example.ApiTests.Clients;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Tests;

public sealed class SmokeTests : BaseApiTest
{
    private HealthClient _healthClient = null!;

    [OneTimeSetUp]
    public void OpenClient() => _healthClient = new HealthClient();

    [OneTimeTearDown]
    public void CloseClient() => _healthClient.Dispose();

    [Test]
    [Category("smoke")]
    public async Task Should_AnswerOk_When_HealthIsRequested()
    {
        RestResponse response = await _healthClient.GetAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), response.Content);
    }
}
```

Rename the `Example` namespace to `<Product>`. The next clients come from `api-client-writer`; the next tests, each for a rule or an
access decision, from `api-test-author/writer`.

## Run

```bash
dotnet test                                   # all API tests
dotnet test --filter "FullyQualifiedName~Orders"
dotnet test --filter "TestCategory=smoke"
API_BASE_URL=https://api.dev.example.test dotnet test   # the environment overrides appsettings.json
```

## Container

`ApiTests/Dockerfile`, built from the solution root so it sees `Directory.Packages.props` and `TestCore`. The base tag equals the SDK `global.json` pins:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0.100-noble
WORKDIR /src
COPY . .
RUN dotnet build ApiTests/ApiTests.csproj -c Release
ENTRYPOINT ["dotnet", "test", "ApiTests/ApiTests.csproj", "-c", "Release", "--no-build"]
```

```bash
docker build -f ApiTests/Dockerfile -t api-tests .
docker run --rm --init -e API_BASE_URL \
  -v "$PWD/allure-results:/src/ApiTests/bin/Release/net10.0/allure-results" api-tests
```

- Built from the working tree (`COPY`), never by cloning the repository inside the image, so a pull-request build tests the pull request. Packages restore at the versions `Directory.Packages.props` pins.
- The exec-form `ENTRYPOINT` makes `dotnet test` the container's command, and `docker run` returns its exit code: no shell wrapper, no `|| true`.
- Secrets arrive only as `-e` at run time (add one `-e` per secret the token provider reads), never `ARG`, `ENV` or a copied file. `.dockerignore` excludes `**/bin`, `**/obj` and `.env*`.
- `allure-results/` lands in the mounted host folder, where the report is generated (`qa/reporting/dotnet/skills/test-reports`).

## Conventions (the shell only)

The standards the shell must meet are the qa-dotnet rule files, not a list here: `automation.md`, `api.md`, `suite-config.md` and `analyzers.md`. Tell the user to install them with the shell (`/qa-dotnet:rules` copies them into `.claude/rules/qa-dotnet/`); until then read the plugin's copies in `qa/dotnet/skills/rules/`. Where they and this skill's recipes disagree, the rule files win.

- **Auth**: token acquisition lives in `ApiTests/Auth` (Auth0 M2M / ROPG per `test-login-tokens`), injected into the `RestClient` factory — never inline in tests.
- **Allure hook**: leave the per-project `allureConfig.json` + the `Allure.NUnit` reference; `qa-reporting-dotnet` owns the decorators and CI publish.

DTO shapes, typed-client structure, test naming, builders, and deep verification are owned by the `qa-api-dotnet` skills. Defer to them.

## Expanding into a multi-module solution

Adding a UI, mobile or performance project beside this one is additive: [`references/multi-module.md`](references/multi-module.md).

## Setup checklist

- [ ] `global.json` pins SDK 10.0 (or the repo's 8.0/9.0); `dotnet --version` agrees
- [ ] `Directory.Packages.props` (CPM on) is the only version source; csprojs are versionless
- [ ] `Directory.Build.props`, `.editorconfig` and `BannedSymbols.txt` are the files of `references/analyzers.md`; an added `var` fails the build with `IDE0008`
- [ ] No FluentAssertions and no `stylecop.json`
- [ ] `TestCore` exists as a shared library; `ApiTests` references it
- [ ] Per-project `appsettings.json`/`.env.example`/`allureConfig.json`/`Dockerfile`/`README.md` present
- [ ] `Env` is the one config loader: environment over `appsettings.json`, a missing key fails naming it, no key declared that nothing reads
- [ ] No secrets in `appsettings*.json`; secrets via env vars
- [ ] `dotnet build` → 0 errors / 0 warnings; the smoke test is green against a reachable service.
