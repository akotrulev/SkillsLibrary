# Deep-dive details — `qa-dotnet:failure-injection-testing`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## The fault injector — `Support/Chaos/ChaosProxy.cs`

One fault injector owns the proxy handle and exposes **intent-named** fault operations and a **heal** for the lifecycle, so
tests read `Chaos.InjectLatencyAsync(...)`, `Chaos.CutConnectionAsync()`, `Chaos.HealAsync()` — never raw
`proxy.AddAsync(new TimeoutToxic { ... })` scattered across `[Test]` methods.

```csharp
using Toxiproxy.Net;
using Toxiproxy.Net.Toxics;

namespace Tests.Support.Chaos;

public sealed class ChaosProxy(Client client, Proxy proxy, string host, int port)
{
    public string Host => host;

    public int Port => port;

    public Task InjectLatencyAsync(int millis, int jitter = 0) =>
        proxy.AddAsync(new LatencyToxic
        {
            Name = "latency",
            Stream = ToxicDirection.DownStream,
            Attributes = { Latency = millis, Jitter = jitter },
        });

    public Task HangAsync() =>
        proxy.AddAsync(new TimeoutToxic { Name = "hang", Stream = ToxicDirection.UpStream, Attributes = { Timeout = 0 } });

    public Task CutConnectionAsync(double toxicity = 1.0) =>
        proxy.AddAsync(new ResetPeerToxic
        {
            Name = "reset",
            Stream = ToxicDirection.DownStream,
            Toxicity = toxicity,
            Attributes = { Timeout = 0 },
        });

    public Task ThrottleAsync(int kilobytesPerSecond) =>
        proxy.AddAsync(new BandwidthToxic
        {
            Name = "bandwidth",
            Stream = ToxicDirection.DownStream,
            Attributes = { Rate = kilobytesPerSecond },
        });

    public Task TruncateAfterAsync(long bytes) =>
        proxy.AddAsync(new LimitDataToxic { Name = "limit", Stream = ToxicDirection.DownStream, Attributes = { Bytes = bytes } });

    public Task HealAsync() => client.ResetAsync();
}
```

| Method | What the app sees |
|---|---|
| `InjectLatencyAsync` | every answer arrives late: the dependency is slow |
| `HangAsync` | the request disappears and the connection stays open. With `Timeout` above 0 Toxiproxy closes it after that many milliseconds |
| `CutConnectionAsync` | the connection is reset, the fault that exercises retries and the breaker; `toxicity` below 1.0 resets that share of connections |
| `ThrottleAsync` | the dependency is starved of bandwidth (server side: not device-network conditioning) |
| `TruncateAfterAsync` | the answer stops after that many bytes: a partial answer the app must not save |
| `HealAsync` | every toxic is gone (`POST /reset`, which also re-enables a disabled proxy) |

## The mechanism — proxy BETWEEN app and dependency (idea #2)

Stand the dependency and Toxiproxy up on a **shared Docker network** and create a proxy whose **upstream** is the
dependency (its network alias and internal port) and whose **listen** side is what the app connects to. Then **point the
app at the proxy's mapped port**, never at the dependency's own.

```csharp
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Npgsql;
using NUnit.Framework;
using Testcontainers.PostgreSql;
using Testcontainers.Toxiproxy;
using Toxiproxy.Net;

namespace Tests.Support.Chaos;

public abstract class BaseChaosTest
{
    private readonly INetwork _network = new NetworkBuilder().Build();
    private PostgreSqlContainer _database = null!;
    private ToxiproxyContainer _toxiproxy = null!;
    private Connection _controlApi = null!;

    protected ChaosProxy Chaos { get; private set; } = null!;

    protected string ProxiedConnectionString =>
        new NpgsqlConnectionStringBuilder(_database.GetConnectionString())
        {
            Host = Chaos.Host,
            Port = Chaos.Port,
            Pooling = false,
            SslMode = SslMode.Disable,
            GssEncryptionMode = GssEncryptionMode.Disable,
        }.ConnectionString;

    [OneTimeSetUp]
    public async Task StartInfrastructure()
    {
        _database = new PostgreSqlBuilder("postgres:17-alpine").WithNetwork(_network).WithNetworkAliases("db").Build();
        _toxiproxy = new ToxiproxyBuilder("ghcr.io/shopify/toxiproxy:2.12.0").WithNetwork(_network).Build();
        await Task.WhenAll(_database.StartAsync(), _toxiproxy.StartAsync());

        _controlApi = new Connection(_toxiproxy.Hostname, _toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.ToxiproxyControlPort));
        Client client = _controlApi.Client();
        Proxy proxy = await client.AddAsync(new Proxy
        {
            Name = "db",
            Listen = $"0.0.0.0:{ToxiproxyBuilder.FirstProxiedPort}",
            Upstream = "db:5432",
            Enabled = true,
        });
        Chaos = new ChaosProxy(client, proxy, _toxiproxy.Hostname, _toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.FirstProxiedPort));
    }

    [TearDown]
    public Task HealConnection() => Chaos.HealAsync();

    [OneTimeTearDown]
    public async Task StopInfrastructure()
    {
        _controlApi.Dispose();
        await _toxiproxy.DisposeAsync();
        await _database.DisposeAsync();
        await _network.DisposeAsync();
    }
}
```

- The app under test is configured with `ProxiedConnectionString` (for another dependency: the base URL or bootstrap server
  at `Chaos.Host:Chaos.Port`). That redirection *is* the chaos setup.
- One attempt of the app is one connection: no pool, and none of the reconnects Npgsql makes by itself when a connection
  with TLS or GSS encryption fails. Left on, they hide faults from the retry policy and change the odds of `toxicity`.
- The module opens ports 8666 to 8697 for proxies. A second dependency gets its own proxy on `FirstProxiedPort + 1`.
- The containers are fields of the fixture, not `static`: a static container is shared by every fixture and disposed by the
  first one that ends.
- An application that runs in its own container joins `_network` and connects to `toxiproxy:8666` through a network alias.

## Partial / garbled response — `Slicer` / `LimitData` (don't persist corruption)

The supplier's price list is longer than the limit, and the limit is above what the connection handshake needs: cut below
the handshake and the test proves a failed connection, not a truncated answer.

```csharp
[Test]
public async Task Should_KeepTheSavedPrices_When_TheNewListIsCutShort()
{
    await _priceImport.RunAsync();
    await _supplier.ChangeEveryPriceAsync(9.99m);
    await Chaos.TruncateAfterAsync(bytes: 20_000);

    ImportResult result = await _priceImport.RunAsync();

    decimal lowestSavedPrice = await _priceImport.LowestSavedPriceAsync();
    decimal highestSavedPrice = await _priceImport.HighestSavedPriceAsync();
    Assert.Multiple(() =>
    {
        Assert.That(result, Is.EqualTo(ImportResult.Failed), "import of a list that was cut short");
        Assert.That(lowestSavedPrice, Is.EqualTo(5.00m), "lowest saved price");
        Assert.That(highestSavedPrice, Is.EqualTo(5.00m), "highest saved price");
    });
}
```
