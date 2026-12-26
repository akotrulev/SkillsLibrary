# Starting and driving a service that is not .NET

Read this when the service under test is a container image or a binary built from another language (the
backend agent says which: `be-go` for a Go service). The suite stays C#: NUnit, RestSharp, the typed clients and
`Env` are unchanged. What changes is the host. A .NET service is booted in-process by `WebApplicationFactory`;
a service in any other language runs as its own process, so the suite starts it, configures it, waits for
it, queries its database and stops it. Everything below is black-box: the only thing about the service that
appears here is its image (or binary), its port, its readiness path and its environment variables.

**Contents:**

- What the fixture does, step by step
- Packages
- The fixture
- Using it
- Without Docker: a prebuilt binary
- What a black-box suite cannot do, and who does it

## What the fixture does, step by step

| # | Step | How | Why |
|---|---|---|---|
| 1 | Stub the downstream in the test process | `WireMockServer.Start()`, then `TestcontainersSettings.ExposeHostPortsAsync(port)` **before any container is configured** | The container reaches the stub at `host.testcontainers.internal:<port>`; the URL goes in an environment variable |
| 2 | One network, the database on it | `NetworkBuilder`, `WithNetwork`, `WithNetworkAliases("db")` | The service reaches Postgres by alias; no port crosses the host |
| 3 | Configure by environment | `WithEnvironment(IReadOnlyDictionary<string, string>)`, one map for the migration and the service | The same variables production reads; no config file is copied in |
| 4 | Migrate before the service starts | a one-shot container from the service's own image (or its migration image) with the service's migrate verb as the command, waited on until it exits `0` | A red migration fails the setup with its logs, not a half-started service |
| 5 | Wait for readiness | `UntilHttpRequestIsSucceeded` on the readiness path | The request runs from the test process against the mapped port, so an image with no shell works |
| 6 | Publish the address | the mapped port becomes `API_BASE_URL`, which `Env.ApiBaseUrl` already reads | Typed clients and tests are untouched |
| 7 | Reach the database for verification | `Host.DatabaseConnectionString`, the Postgres container's own mapped port | `db-testing/verification-queries` and `db-verification.md` apply as written |
| 8 | Keep the logs on failure | `[TearDown]` attaches the service's stdout and stderr to Allure when the test failed | A red test names what the service said |
| 9 | Stop | `[OneTimeTearDown]` disposes service, migration, database, network and stub, in that order | Nothing outlives the fixture; Ryuk removes what a crash leaves |

Sources, all on dotnet.testcontainers.org: `api/create_docker_container` (`WithEnvironment`, `GetLogsAsync`),
`api/create_docker_network` (`NetworkBuilder`, `WithNetworkAliases`, exposing host ports, the
`host.testcontainers.internal` name) and `api/wait_strategies` (`UntilHttpRequestIsSucceeded`, the one-shot
mode, `IWaitUntil`). Checked against Testcontainers for .NET 4.16.0 on 2026-12-17.

## Packages

Pinned in `Directory.Packages.props` like every other package (`api-project-setup`):

| Package | Version | Notes |
|---|---|---|
| `Testcontainers` | 4.16.0 | Equal to `Testcontainers.PostgreSql`; move them together |
| `Testcontainers.PostgreSql` | 4.16.0 | The version `db-testing/testcontainers` pins |
| `WireMock.Net` | 2.36.0 | The downstream stub; compiled and run 2026-12-17 |

With these packages NuGet restores `Microsoft.Bcl.Cryptography` 10.0.2 transitively, and audit flags it
(`NU1903`, GHSA-jhxf-6qff-p2jg); `TreatWarningsAsErrors` makes that a failed restore. Pin the patched
package as a direct `PackageVersion` (10.0.16 restored clean); never turn the audit off.

## The fixture

Role names: `ServiceHost` starts and owns the containers, `ServiceHostFixture` is the NUnit base a test class
derives from, `ServiceHostOptions` is what differs per service, `ExitedSuccessfully` is the wait for the
one-shot migration. They live in `TestCore/Hosting/`. All five compile and ran against a fake service image on
2026-12-17: the happy path, a migration that exits `4` (fails at once with the exit code and logs, where a
log-message wait hung until the three-minute budget), and a failed test's log attachment. The test under "Using it" ran
against such an image on 2026-12-26.

`TestCore/Hosting/ServiceEndpoints.cs`

```csharp
namespace Example.TestCore.Hosting;

public sealed record ServiceEndpoints(string DatabaseUrl, string DownstreamUrl);
```

`TestCore/Hosting/ServiceHostOptions.cs`

```csharp
namespace Example.TestCore.Hosting;

public sealed record ServiceHostOptions(
    string ServiceImage,
    ushort ServicePort,
    string ReadinessPath,
    string DatabaseImage,
    IReadOnlyList<string> MigrateCommand,
    Func<ServiceEndpoints, IReadOnlyDictionary<string, string>> Environment);
```

`TestCore/Hosting/ExitedSuccessfully.cs`

```csharp
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace Example.TestCore.Hosting;

public sealed class ExitedSuccessfully : IWaitUntil
{
    public async Task<bool> UntilAsync(IContainer container)
    {
        if (container.State != TestcontainersStates.Exited)
        {
            return false;
        }

        long exitCode = await container.GetExitCodeAsync();
        if (exitCode != 0)
        {
            (string Stdout, string Stderr) logs = await container.GetLogsAsync();
            throw new InvalidOperationException(
                $"The one-shot container exited with code {exitCode}.{Environment.NewLine}{logs.Stdout}{Environment.NewLine}{logs.Stderr}");
        }

        return true;
    }
}
```

`TestCore/Hosting/ServiceHost.cs`

```csharp
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Testcontainers.PostgreSql;
using WireMock.Server;

namespace Example.TestCore.Hosting;

public sealed class ServiceHost : IAsyncDisposable
{
    private const string DatabaseAlias = "db";
    private const string DatabaseName = "app";
    private const string DatabaseUser = "app";
    private const ushort DatabasePort = 5432;
    private const string TestHostFromContainer = "host.testcontainers.internal";

    private readonly ushort _servicePort;
    private readonly WireMockServer _downstream;
    private readonly INetwork _network;
    private readonly PostgreSqlContainer _database;
    private readonly IContainer _migration;
    private readonly IContainer _service;

    private ServiceHost(
        ushort servicePort,
        WireMockServer downstream,
        INetwork network,
        PostgreSqlContainer database,
        IContainer migration,
        IContainer service)
    {
        _servicePort = servicePort;
        _downstream = downstream;
        _network = network;
        _database = database;
        _migration = migration;
        _service = service;
    }

    public WireMockServer Downstream => _downstream;

    public Uri BaseUrl => new UriBuilder("http", _service.Hostname, _service.GetMappedPublicPort(_servicePort)).Uri;

    public string DatabaseConnectionString => _database.GetConnectionString();

    public static async Task<ServiceHost> CreateAsync(ServiceHostOptions options, CancellationToken cancellationToken)
    {
        WireMockServer downstream = WireMockServer.Start();
        await TestcontainersSettings.ExposeHostPortsAsync((ushort)downstream.Port, cancellationToken);

        string password = Guid.NewGuid().ToString("N");
        INetwork network = new NetworkBuilder().WithName(Guid.NewGuid().ToString("D")).Build();

        PostgreSqlContainer database = new PostgreSqlBuilder(options.DatabaseImage)
            .WithDatabase(DatabaseName)
            .WithUsername(DatabaseUser)
            .WithPassword(password)
            .WithNetwork(network)
            .WithNetworkAliases(DatabaseAlias)
            .Build();

        IReadOnlyDictionary<string, string> environment = options.Environment(new ServiceEndpoints(
            $"postgres://{DatabaseUser}:{password}@{DatabaseAlias}:{DatabasePort}/{DatabaseName}",
            $"http://{TestHostFromContainer}:{downstream.Port}"));

        IContainer migration = new ContainerBuilder(options.ServiceImage)
            .WithNetwork(network)
            .WithEnvironment(environment)
            .WithCommand(options.MigrateCommand.ToArray())
            .WithWaitStrategy(Wait.ForUnixContainer()
                .AddCustomWaitStrategy(new ExitedSuccessfully(), o => o.WithMode(WaitStrategyMode.OneShot)))
            .Build();

        IContainer service = new ContainerBuilder(options.ServiceImage)
            .WithNetwork(network)
            .WithEnvironment(environment)
            .WithPortBinding(options.ServicePort, true)
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilHttpRequestIsSucceeded(request => request
                    .ForPort(options.ServicePort)
                    .ForPath(options.ReadinessPath)))
            .Build();

        return new ServiceHost(options.ServicePort, downstream, network, database, migration, service);
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _network.CreateAsync(cancellationToken);
        await _database.StartAsync(cancellationToken);
        await _migration.StartAsync(cancellationToken);
        await _service.StartAsync(cancellationToken);
    }

    public Task<(string Stdout, string Stderr)> ServiceLogsAsync() => _service.GetLogsAsync();

    public Task<(string Stdout, string Stderr)> MigrationLogsAsync() => _migration.GetLogsAsync();

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        await _migration.DisposeAsync();
        await _database.DisposeAsync();
        await _network.DisposeAsync();
        _downstream.Dispose();
    }
}
```

`TestCore/Hosting/ServiceHostFixture.cs`

```csharp
using System.Text;
using Allure.Net.Commons;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using WireMock.Server;

namespace Example.TestCore.Hosting;

public abstract class ServiceHostFixture
{
    private const string ApiBaseUrlKey = "API_BASE_URL";
    private static readonly TimeSpan StartBudget = TimeSpan.FromMinutes(3);

    private ServiceHost? _host;

    protected abstract ServiceHostOptions Options { get; }

    protected ServiceHost Host => _host ?? throw new InvalidOperationException("The service host was not created");

    [OneTimeSetUp]
    public async Task StartServiceHostAsync()
    {
        using CancellationTokenSource budget = new(StartBudget);
        _host = await ServiceHost.CreateAsync(Options, budget.Token);
        StubStartupCalls(_host.Downstream);
        await _host.StartAsync(budget.Token);
        Environment.SetEnvironmentVariable(ApiBaseUrlKey, _host.BaseUrl.ToString());
    }

    [TearDown]
    public async Task AttachServiceLogsOnFailureAsync()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
        {
            return;
        }

        (string Stdout, string Stderr) logs = await Host.ServiceLogsAsync();
        AllureApi.AddAttachment("service.stdout.log", "text/plain", Encoding.UTF8.GetBytes(logs.Stdout), ".log");
        AllureApi.AddAttachment("service.stderr.log", "text/plain", Encoding.UTF8.GetBytes(logs.Stderr), ".log");
    }

    [OneTimeTearDown]
    public async Task StopServiceHostAsync()
    {
        Environment.SetEnvironmentVariable(ApiBaseUrlKey, null);
        await (_host?.DisposeAsync() ?? ValueTask.CompletedTask);
    }

    protected virtual void StubStartupCalls(WireMockServer downstream)
    {
    }
}
```

Notes on the code, each a decision rather than a default:

- `ServiceHost` is created, then started, as two calls, so the fixture holds it before anything starts and
  `[OneTimeTearDown]` disposes a half-started host. A single `StartAsync` that returns the host leaks every
  container when the service fails its wait.
- The migration waits on the container's exit code, not on a log line. A message wait under the one-shot mode
  never completes when the migration fails before printing it.
- The service's own wait is `UntilHttpRequestIsSucceeded`. `UntilInternalTcpPortIsAvailable` and
  `UntilCommandIsCompleted` run a command inside the container and fail on an image with no shell.
- `DatabaseConnectionString` carries the generated password and is never logged or attached
  (`db-verification.md`). The password is per run and never leaves the process.
- Pin `ServiceImage` and `DatabaseImage` to the tags production runs, never `latest`. Bump the tag in a change
  of its own, as `db-testing/testcontainers` says.
- `API_BASE_URL` is set once per fixture and cleared at its end, so fixtures that use it run serially
  (`[assembly: LevelOfParallelism(1)]`, the `db-testing/testcontainers` default). One host for the whole run
  is the same three calls in a `[SetUpFixture]` that exports the same variables.

## Using it

A test class derives from the base and names its service. Stubs the service needs at startup go in
`StubStartupCalls`; a stub a test needs goes in that test, and a `[TearDown]` clears it. The test below is what this
fixture makes possible: the downstream's answer is staged, so the rule that depends on it can be proven.

```csharp
using System.Net;
using Allure.NUnit;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.TestCore.Hosting;
using NUnit.Framework;
using RestSharp;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Example.ApiTests.Tests;

[AllureNUnit]
[AllureFeature("Orders")]
public sealed class OrderPaymentTests : ServiceHostFixture
{
    private OrderClient _orderClient = null!;

    protected override ServiceHostOptions Options { get; } = new(
        ServiceImage: "registry.example.test/orders:1.8.2",
        ServicePort: 8080,
        ReadinessPath: "/health/ready",
        DatabaseImage: "postgres:18",
        MigrateCommand: ["migrate", "up"],
        Environment: endpoints => new Dictionary<string, string>
        {
            ["DATABASE_URL"] = endpoints.DatabaseUrl,
            ["PAYMENTS_URL"] = endpoints.DownstreamUrl,
            ["LOG_LEVEL"] = "info",
        });

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _orderClient = new OrderClient(await tokens.GetTokenAsync(TokenProvider.Ana));
    }

    [OneTimeTearDown]
    public void SignOut() => _orderClient.Dispose();

    [TearDown]
    public void ClearStubs() => Host.Downstream.Reset();

    [Test]
    [Category("critical")]
    public async Task Should_RefuseTheOrder_When_ThePaymentIsDeclined()
    {
        Host.Downstream
            .Given(Request.Create().WithPath("/charges").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.PaymentRequired));

        RestResponse refusal = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 2 });

        ProblemDto problem = _orderClient.ReadProblem(refusal, HttpStatusCode.UnprocessableEntity);
        Assert.That(problem.Type, Is.EqualTo("payment-declined"), "reason of the refusal");
    }
}
```

`OrderClient`, `TokenProvider` and the DTOs are those of [`test-shapes`](../../test-shapes/SKILL.md).

The environment variable names, the migrate verb, the readiness path and the port are the service's own, from
its README or deployment manifest; copy them, do not guess. The typed client reads `Env.ApiBaseUrl`. Rows are
reset between tests with Respawn through `Host.DatabaseConnectionString`, over the schema the migration
built, never `EnsureCreated()`. `Host.Downstream.Reset()` clears the stub's mappings and its request log, which is also
where a test asserts the service called the downstream. It clears the startup stubs too: a fixture that has some calls
`StubStartupCalls(Host.Downstream)` after it.

## Without Docker: a prebuilt binary

On a CI host with no Docker daemon, run the service as a process. The database is the CI system's own
Postgres service, its URL a variable the pipeline provides; migrations run by the same verb, as a process,
before the service starts. The binary is built by the pipeline and its path is configuration.

`TestCore/Hosting/ServiceProcess.cs`

```csharp
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Example.TestCore.Hosting;

public sealed class ServiceProcess : IAsyncDisposable
{
    private readonly Process _process;
    private readonly StringBuilder _output = new();
    private readonly string _readinessPath;
    private string _lastProbeFailure = "none";

    private ServiceProcess(Process process, Uri baseUrl, string readinessPath)
    {
        _process = process;
        _readinessPath = readinessPath;
        BaseUrl = baseUrl;
    }

    public Uri BaseUrl { get; }

    public static ServiceProcess Start(
        string binaryPath,
        Func<ushort, IReadOnlyList<string>> arguments,
        IReadOnlyDictionary<string, string> environment,
        string readinessPath)
    {
        ushort port = FreePort();
        ProcessStartInfo startInfo = new(binaryPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments(port))
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach ((string name, string value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        Process process = new() { StartInfo = startInfo };
        ServiceProcess service = new(process, new Uri($"http://127.0.0.1:{port}"), readinessPath);
        process.OutputDataReceived += (_, e) => service.Append(e.Data);
        process.ErrorDataReceived += (_, e) => service.Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return service;
    }

    public async Task WaitUntilReadyAsync(TimeSpan budget, CancellationToken cancellationToken)
    {
        using HttpClient http = new() { BaseAddress = BaseUrl };
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(200));
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < budget)
        {
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"The service exited with code {_process.ExitCode}.{Environment.NewLine}{Logs()}");
            }

            if (await IsReadyAsync(http, cancellationToken))
            {
                return;
            }

            await timer.WaitForNextTickAsync(cancellationToken);
        }

        throw new TimeoutException($"{_readinessPath} was not ready within {budget}. Last probe: {_lastProbeFailure}{Environment.NewLine}{Logs()}");
    }

    public string Logs()
    {
        lock (_output)
        {
            return _output.ToString();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
        }

        await _process.WaitForExitAsync();
        _process.Dispose();
    }

    private static ushort FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private async Task<bool> IsReadyAsync(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(_readinessPath, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException exception)
        {
            _lastProbeFailure = exception.Message;
            return false;
        }
    }

    private void Append(string? line)
    {
        lock (_output)
        {
            _output.AppendLine(line);
        }
    }
}
```

Start it in `[OneTimeSetUp]`, wait with `WaitUntilReadyAsync`, set `API_BASE_URL` from `BaseUrl`, and dispose it
in `[OneTimeTearDown]`. It waits on the readiness endpoint, never a fixed delay; on a timeout or an early exit
the exception carries the process output. The catch converts the one named connection exception into "not
ready yet" and keeps its message for that timeout report. Attach `Logs()` on failure as the container
fixture does.

## What a black-box suite cannot do, and who does it

A C# test sees the running service through its HTTP surface and its database. Anything that needs the service's
code or its process is the backend agent's, in the service's own language:

| Need | Why this suite cannot | Who |
|---|---|---|
| Replace the clock | The service reads its own clock | A test-clock endpoint the service exposes, driven as `time-and-concurrency-testing`'s deployed seam; with none, the service's own unit tests (`be-go`: `unit-testing`, `synctest`) |
| Call a private function or a package-internal type | Not reachable over HTTP | The backend agent's unit tests |
| Tests of the transaction helper, a row-level-security policy or the constraint mapping against a real database | They need the service's internals and a database | The backend agent's integration lane (`be-go`: `persistence`) |
| Measure the service's code (coverage, benchmarks, profiles) | The suite measures requests, not the service's functions | The backend agent (`be-go`: `performance`, `unit-testing`) |
| Fuzz a parser, mutate the service's code | Needs the service's source and toolchain | The backend agent |

A case that needs one of these is mapped to a deferral naming the missing hook, as every missing seam is,
and the report hands it to the backend agent. QA does not change product code.
