# Programmatic path — `qa-dotnet:passive-scan`

Docker via `Process`, then parse the JSON report.

To drive the scan from an NUnit test (gate on parsed counts, attach to Allure), run the image as a one-shot container and parse
the JSON report.

```csharp
using System.Diagnostics;
using System.Text.Json;

public sealed record ZapAlert(string PluginId, string Alert, string RiskCode, string RiskDesc, string Count);
public sealed record ZapSite(IReadOnlyList<ZapAlert> Alerts);
public sealed record ZapReport(IReadOnlyList<ZapSite> Site);

public sealed record ZapResult(int ExitCode, IReadOnlyList<ZapAlert> Alerts, string ReportHtmlPath)
{
    private const string HighRisk = "3";

    public IReadOnlyList<string> HighRiskAlerts() =>
        [.. Alerts.Where(alert => alert.RiskCode == HighRisk).Select(alert => $"{alert.Alert} (rule {alert.PluginId})")];
}

public static class ZapBaseline
{
    private const string Image = "ghcr.io/zaproxy/zaproxy:stable";

    public static async Task<ZapResult> RunAsync(string targetUrl, string network, string rulesPath)
    {
        string work = CreateWorkFolder(rulesPath);
        ProcessStartInfo command = new("docker",
        [
            "run", "--rm", "--network", network, "-v", $"{work}:/zap/wrk:rw", Image,
            "zap-baseline.py", "-t", targetUrl, "-c", "rules.tsv", "-J", "report.json", "-r", "report.html", "-I",
        ])
        {
            RedirectStandardOutput = true,
        };
        using Process scan = Process.Start(command) ?? throw new InvalidOperationException("Could not start `docker run`");
        string output = await scan.StandardOutput.ReadToEndAsync();
        await scan.WaitForExitAsync();

        string reportPath = Path.Combine(work, "report.json");
        ZapReport report = File.Exists(reportPath)
            ? JsonSerializer.Deserialize<ZapReport>(await File.ReadAllTextAsync(reportPath), JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"ZAP wrote no report for {targetUrl} (exit {scan.ExitCode}): {output}");
        return new ZapResult(scan.ExitCode, [.. report.Site.SelectMany(site => site.Alerts)], Path.Combine(work, "report.html"));
    }

    private static string CreateWorkFolder(string rulesPath)
    {
        string work = Directory.CreateTempSubdirectory("zap-").FullName;
        File.Copy(rulesPath, Path.Combine(work, "rules.tsv"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(work, (UnixFileMode)Convert.ToInt32("777", 8));
        }

        return work;
    }
}
```

- `-I` makes warnings exit `0`, so the gate has one passing value: `1` is a rule promoted to `FAIL`, `3` a scan that did not run.
- The folder is opened to every user because the image runs as its own user (`zap`, uid 1000), which cannot write a runner's
  private temp folder on Linux. ZAP then writes no report.
- `riskcode` is a string in ZAP's JSON: `"0"` informational, `"3"` high.

The scan runs once for the fixture, and the report is attached before any assertion, so a failure always carries it. App and
scanner share a Docker network: the target is the app's alias, the same on a Mac and on a Linux runner.

```csharp
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using NUnit.Framework;

[Category("security")]
public sealed class ZapBaselineTests
{
    private INetwork _network = null!;
    private IContainer _app = null!;
    private ZapResult _scan = null!;

    [OneTimeSetUp]
    public async Task ScanTheApp()
    {
        _network = new NetworkBuilder().Build();
        _app = new ContainerBuilder("myorg/web:latest")
            .WithNetwork(_network)
            .WithNetworkAliases("web")
            .WithPortBinding(5000, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPath("/health").ForPort(5000)))
            .Build();
        await _app.StartAsync();

        _scan = await ZapBaseline.RunAsync("http://web:5000", _network.Name, Path.GetFullPath(".zap/rules.tsv", TestContext.CurrentContext.TestDirectory));
        await ZapReportAttachment.AttachAsync(_scan);
    }

    [OneTimeTearDown]
    public async Task StopTheApp()
    {
        await _app.DisposeAsync();
        await _network.DisposeAsync();
    }

    [Test]
    public void Should_BreakNoBlockingRule_When_TheAppIsScanned() =>
        Assert.That(_scan.ExitCode, Is.EqualTo(0), "exit code of the ZAP baseline scan");

    [Test]
    public void Should_HaveNoHighRiskAlerts_When_TheAppIsScanned() =>
        Assert.That(_scan.HighRiskAlerts(), Is.Empty, "high-risk alerts");
}
```

Copy `.zap/rules.tsv` to the output folder (`<Content Include=".zap/**" CopyToOutputDirectory="PreserveNewest" />`).

Two complementary gates: the **exit-code gate** (which rules block is decided in one ticketed file) and the **parsed-report gate** (a
test-level assertion independent of the rules file). The TS canonical / Java sibling parse the same `site[].alerts[]` shape.
