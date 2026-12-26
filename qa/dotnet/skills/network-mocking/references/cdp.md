# QA — Chrome DevTools Protocol Hooks (.NET 10 / Microsoft.Playwright 1.63 + NUnit)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- Decision matrix — the CDP calls
- 1. The CDP controls — Support/CdpControls.cs
- 2. Real throttling — Slow 3G
- 3. The HTTP cache — a reload goes to the network
- 4. CPU throttling
- 5. Performance budget
- Rules
- What NOT to do
- Generation steps
- Cross-references

Drives the raw **Chrome DevTools Protocol** from a Playwright for .NET test through
`Page.Context.NewCDPSessionAsync(Page)`, for the hooks that live **below the routing layer**: real bandwidth and
latency throttling, HTTP-cache disable, CPU throttling and `Performance` metrics. The session and every
command and event are wrapped in one `CdpControls` object with intent names (`ThrottleAsync`,
`DisableCacheAsync`, `CpuThrottleAsync`, `MetricsAsync`, `NextResponseAsync`) — never
`SendAsync("Domain.method", …)` in a test. Every sample derives from `Example.UiTests.Support.BaseTest`; there is
no `Task.Delay`, `Thread.Sleep` or `WaitForTimeoutAsync` in this file.

The .NET binding, checked against playwright-dotnet v1.63.0 (`ICDPSession.cs`, `ICDPSessionEvent.cs`):

| Member | Shape |
|---|---|
| `ICDPSession.SendAsync(string method, Dictionary<string, object>? args = null)` | Returns `Task<JsonElement?>` |
| `ICDPSession.Event(string eventName)` | Returns the one `ICDPSessionEvent` for that name |
| `ICDPSessionEvent.OnEvent` | `event EventHandler<JsonElement?>` — the payload is **nullable**: read it as `payload!.Value.GetProperty(...)`, never `payload.GetProperty(...)` (CS1061) |
| `ICDPSession.DetachAsync()` | Ends the session early; not needed when the context closes |

> **Chromium only.** `NewCDPSessionAsync` throws on Firefox and WebKit. That is the price of dropping below
> routing. Anything that must run cross-browser stays in `references/playwright-routes.md` — including security
> headers and TLS details, which `IResponse.AllHeadersAsync()` and `SecurityDetailsAsync()` cover there.

## When to use

- A **real** slow connection (Slow or Fast 3G throughput and latency) to hold a page to its load budget: the page
  must load *slowly*, not merely *not yet* (a held request covers that, `references/playwright-routes.md` §8).
- Every request must **miss the HTTP cache** (`Network.setCacheDisabled`), or a test must know whether a response
  **came from it** (`fromDiskCache`).
- **CPU throttling** (4×, 6×) to surface jank and long tasks on low-end devices.
- **Performance metrics** (`Performance.getMetrics` — `JSHeapUsedSize`, `LayoutCount`, `TaskDuration`) with a
  budget.

## When NOT to use

- Mock, abort, modify, hold, assert, HAR replay, offline, security headers, TLS → `references/playwright-routes.md`
- A client with no Playwright `IPage`, or cross-browser capture → `references/proxy.md`
- Writing the page objects themselves → `qa/dotnet/skills/ui-test-author/playwright`
- TypeScript and Java CDP → `qa-typescript:network-mocking`, `qa-java:network-mocking`

## Inputs needed

1. **Which hook** — a throttle preset, cache disable, a CPU rate, or metrics.
2. **Chromium-only is acceptable** for this class.
3. **The budget** — the ready signal to assert, and the time or count it has to stay within.

## Decision matrix — the CDP calls

| Goal | Call | Notes |
|---|---|---|
| Network events on | `SendAsync("Network.enable")` | Before `responseReceived` fires or a throttle applies |
| Real bandwidth and latency | `SendAsync("Network.emulateNetworkConditions", args)` | Throughput in **bytes per second**, latency in **ms** |
| No HTTP cache | `SendAsync("Network.setCacheDisabled", new() { ["cacheDisabled"] = true })` | Every request goes to the network |
| CPU slowdown | `SendAsync("Emulation.setCPUThrottlingRate", new() { ["rate"] = 4 })` | `1` = none, `4` / `6` = low-end device |
| Response metadata | `Event("Network.responseReceived").OnEvent += (_, payload) => …` | `response.url`, `.status`, `.fromDiskCache` |
| Metrics | `Performance.enable`, then `Performance.getMetrics` | `{ metrics: [{ name, value }] }` |

DevTools' own profiles, encoded in `NetworkPreset` below:

| Preset | Download | Upload | Latency |
|---|---|---|---|
| Slow 3G | ~50 KB/s (500 kbit/s × 0.8 ÷ 8) | ~50 KB/s | 2000 ms (400 × 5) |
| Fast 3G | ~180 KB/s (1.6 Mbit/s × 0.9 ÷ 8) | ~84 KB/s (750 kbit/s × 0.9 ÷ 8) | ~562 ms (150 × 3.75) |

## 1. The CDP controls — `Support/CdpControls.cs`

```csharp
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Support;

public sealed class CdpControls
{
    private readonly ICDPSession _session;

    private CdpControls(ICDPSession session) => _session = session;

    public static async Task<CdpControls> AttachAsync(IPage page, string browserName)
    {
        Assume.That(browserName, Is.EqualTo("chromium"), "CDP is Chromium-only");
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        await session.SendAsync("Network.enable");
        await session.SendAsync("Performance.enable");
        return new CdpControls(session);
    }

    public Task ThrottleAsync(NetworkPreset preset) =>
        _session.SendAsync("Network.emulateNetworkConditions", new()
        {
            ["offline"] = false,
            ["downloadThroughput"] = preset.DownloadBytesPerSecond,
            ["uploadThroughput"] = preset.UploadBytesPerSecond,
            ["latency"] = preset.LatencyMs,
        });

    public Task DisableCacheAsync() =>
        _session.SendAsync("Network.setCacheDisabled", new() { ["cacheDisabled"] = true });

    public Task CpuThrottleAsync(int rate) =>
        _session.SendAsync("Emulation.setCPUThrottlingRate", new() { ["rate"] = rate });

    public async Task<IReadOnlyDictionary<string, double>> MetricsAsync()
    {
        JsonElement? result = await _session.SendAsync("Performance.getMetrics");
        return result!.Value.GetProperty("metrics").EnumerateArray()
            .ToDictionary(metric => metric.GetProperty("name").GetString()!, metric => metric.GetProperty("value").GetDouble());
    }

    public Task<CapturedResponse> NextResponseAsync(Func<string, bool> url)
    {
        TaskCompletionSource<CapturedResponse> next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _session.Event("Network.responseReceived").OnEvent += (_, payload) =>
        {
            CapturedResponse response = CapturedResponse.From(payload!.Value.GetProperty("response"));
            if (url(response.Url))
            {
                next.TrySetResult(response);
            }
        };
        return next.Task;
    }
}

public sealed record CapturedResponse(string Url, int Status, bool FromDiskCache)
{
    public static CapturedResponse From(JsonElement response) => new(
        response.GetProperty("url").GetString()!,
        response.GetProperty("status").GetInt32(),
        response.TryGetProperty("fromDiskCache", out JsonElement cached) && cached.GetBoolean());
}

public sealed record NetworkPreset(double DownloadBytesPerSecond, double UploadBytesPerSecond, double LatencyMs)
{
    public static readonly NetworkPreset Slow3G = new(500 * 1000 * 0.8 / 8, 500 * 1000 * 0.8 / 8, 400 * 5);

    public static readonly NetworkPreset Fast3G = new(1.6 * 1000 * 1000 * 0.9 / 8, 750 * 1000 * 0.9 / 8, 150 * 3.75);
}
```

- **The Chromium gate** is NUnit's `Assume.That` on `PlaywrightTest.BrowserName` (the runsettings
  `BrowserName`, or `BROWSER`): on another engine the test ends **inconclusive**, with the reason, instead of
  failing inside `NewCDPSessionAsync`. `BaseTest` runs Chromium by default; the gate keeps a CDP class honest
  when a run switches engines.
- **`NextResponseAsync` is registered before the action** and completes on the first matching
  `responseReceived` after it. The payload is `JsonElement?`, hence `payload!.Value`. The task completes with
  `RunContinuationsAsynchronously`, so the test's continuation never runs on Playwright's dispatch thread.
- **No detach hook.** The session belongs to the test's page; `BaseTest` closes the context after every test,
  which ends the session and its event handlers with it.
- Offline is `Context.SetOfflineAsync(true)` at the routing layer, so there is no offline preset here.

## 2. Real throttling — Slow 3G

```csharp
using Allure.NUnit.Attributes;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Slow devices")]
public class SlowDeviceTests : BaseTest
{
    private CdpControls _cdp = null!;
    private OrdersPage _ordersPage = null!;
    private CataloguePage _cataloguePage = null!;
    private DashboardPage _dashboardPage = null!;

    [SetUp]
    public async Task AttachCdp()
    {
        _cdp = await CdpControls.AttachAsync(Page, BrowserName);
        _ordersPage = new OrdersPage(Page);
        _cataloguePage = new CataloguePage(Page);
        _dashboardPage = new DashboardPage(Page);
    }

    [Test]
    [Category("regression")]
    public async Task Should_ListTheOrdersWithinItsBudget_When_TheNetworkIsSlow3G()
    {
        await _cdp.DisableCacheAsync();
        await _cdp.ThrottleAsync(NetworkPreset.Slow3G);

        await _ordersPage.NavigateAsync();

        await Expect(_ordersPage.List, "orders list on Slow 3G").ToBeVisibleAsync(new() { Timeout = 30_000 });
    }
}
```

Apply the profile **before** the navigation that should feel it. The `Timeout` is the budget the product agreed, as a
deadline for a web-first assertion, not a sleep. `DisableCacheAsync()` makes the load a cold one: without it, scripts cached
by a page opened earlier in the test make the slow network look fast. The skeleton shown meanwhile is one screen's
rendering, which stays a manual case.

§3–§5 are further methods of `SlowDeviceTests`.

## 3. The HTTP cache — a reload goes to the network

The rule: a customer who reloads never sees a stale price. The cache stays **on** here, or the test could not fail.

```csharp
[Test]
[Category("regression")]
public async Task Should_FetchThePricesAgain_When_TheCatalogueIsReloaded()
{
    await _cataloguePage.OpenAsync();
    Task<CapturedResponse> nextPrices = _cdp.NextResponseAsync(url => url.EndsWith("/api/prices", StringComparison.Ordinal));

    await _cataloguePage.ReloadAsync();

    CapturedResponse prices = await nextPrices.WaitAsync(TimeSpan.FromSeconds(10));
    Assert.That(prices.FromDiskCache, Is.False, $"{prices.Url} (status {prices.Status}) came from the browser's cache");
}
```

- The listener starts **after** the first load and **before** the reload, so the response it returns is the
  reload's — the one the test is about. Reading the first captured prices instead would read the response from
  before the reload, and the test could never fail.
- `WaitAsync(TimeSpan)` is a deadline: if no prices response arrives, it throws `TimeoutException` at that line
  and the test fails.
- The message carries the URL and status of the response it judged.

## 4. CPU throttling

```csharp
[Test]
[Category("regression")]
public async Task Should_ShowTheDashboardWithinItsBudget_When_TheCpuIs4xSlower()
{
    await _cdp.CpuThrottleAsync(4);

    await _dashboardPage.NavigateAsync();

    await Expect(_dashboardPage.Ready, "dashboard ready marker at 4x CPU slowdown").ToBeVisibleAsync(new() { Timeout = 15_000 });
}
```

Each test gets a fresh session on a fresh page, so the rate never needs resetting.

## 5. Performance budget

```csharp
[Test]
[Category("regression")]
public async Task Should_StayWithinLayoutAndHeapBudget_When_DashboardRenders()
{
    await _dashboardPage.OpenAsync();

    IReadOnlyDictionary<string, double> metrics = await _cdp.MetricsAsync();

    Assert.Multiple(() =>
    {
        Assert.That(metrics["LayoutCount"], Is.LessThan(60), "layout count");
        Assert.That(metrics["JSHeapUsedSize"], Is.LessThan(50_000_000), "JS heap bytes");
    });
}
```

`OpenAsync()` returns once the dashboard's ready marker is visible; sampling before that passes only because
the page had not finished rendering. The two assertions are one behaviour, "renders within budget", and
`Assert.Multiple` reports both. A missing metric throws `KeyNotFoundException` naming the key. `LayoutCount` counts from
`Performance.enable` on, so `AttachAsync` sends it before the page opens: enabled after the render, it reads near zero and
the budget can never fail.

## Rules

### Session lifecycle

- `CdpControls.AttachAsync(Page, BrowserName)` in the class's own `[SetUp]` — one session per test's page. It
  ends with the context `BaseTest` closes.
- `Network.enable` before subscribing to `Network.responseReceived` or throttling; `Performance.enable` before
  the page opens, or the counts start too late.

### Chromium only

- `AttachAsync` gates on `BrowserName` with `Assume.That(..., Is.EqualTo("chromium"), ...)`.
- A test that must run cross-browser does not belong here — `references/playwright-routes.md` or
  `references/proxy.md`.

### Throttling and emulation

- Throughput is **bytes per second**, latency **milliseconds** — use `NetworkPreset`, not raw numbers per test.
- Apply throttle, cache disable and CPU rate **before** the navigation or action that should feel them.

### Assertions and waits

- Every wait is a web-first assertion with a deadline on a real loading or ready signal, or a
  `NextResponseAsync` task registered before the action and awaited with `WaitAsync(timeout)`.
- Sample metrics after a user-visible ready signal.

### Hygiene

- Protocol method and event names are strings — a typo fails at runtime. Keep every `SendAsync` and `Event`
  inside `CdpControls`.
- The event payload and the `SendAsync` result are `JsonElement?`: unwrap with `!.Value` (or check
  `HasValue`), then read with `GetProperty` / `TryGetProperty`.

## What NOT to do

- No `SendAsync(...)` or `Event(...)` in a `[Test]` method.
- No `payload.GetProperty(...)` on the event payload — it is `JsonElement?`.
- No CDP class without the Chromium gate.
- No `Task.Delay`, `WaitForTimeoutAsync` or polling loop to "wait for the slow load".
- No `emulateNetworkConditions` before `Network.enable`; no `Performance.enable` after the page has rendered.
- No raw throughput numbers per test.
- No listener registered after the action it should observe.
- No security-header or TLS audit here — routing covers both, cross-browser.
- No `ContextOptions()` override returning `new()`, and no `CdpBaseTest` beside `BaseTest` — `CdpControls` is
  enough.
- No CDP where `Page.RouteAsync` expresses the test just as well.

## Generation steps

1. Confirm the hook, that Chromium-only is acceptable, and the signal.
2. Extend `CdpControls` with an intent method; build it and the page objects in the class's `[SetUp]`.
3. Apply the hook before the navigation; assert on a real loading or ready signal with a deadline.
4. For captured responses, register `NextResponseAsync` before the action and await it with a deadline.
5. Read a failure's trace (`qa/dotnet/skills/evidence-capture`, "Reading a failure"): the network view shows the
   throttled timings.

## Cross-references

- `references/playwright-routes.md` — the layer above; reach for it first.
- `references/proxy.md` — capture for a client with no Playwright `IPage`.
- `qa/dotnet/skills/ui-test-author/playwright` — `BaseTest`, page objects, `references/assertions.md` §5.
- `qa/dotnet/skills/evidence-capture` — traces and reading a failure.
- `qa/cicd/dotnet/skills/ci-pipelines` — the UI job (Chromium).
- `qa-typescript:network-mocking`, `qa-java:network-mocking` — the sibling lanes.
