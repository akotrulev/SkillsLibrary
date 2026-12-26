---
name: realtime-stream-testing
description: Use when testing WebSocket or SSE streams in .NET/NUnit with protocol clients or Playwright, asserting frames without sleeps. Triggers "test our WebSocket endpoint". Not for plain HTTP (api-tests).
disable-model-invocation: true
---

# WebSocket & SSE Testing (.NET 10 / NUnit) — **canonical stack**

The **canonical** stack of the `realtime-stream-testing` family: .NET has the richest first-party real-time
story — `ClientWebSocket`, SignalR's `HubConnection`, `SseParser`. The siblings port the disciplines, not the
code; the Playwright browser surface is near-identical in all three. This skill owns **WebSocket
mocking and browser SSE**; plain HTTP mocking is `qa/dotnet/skills/network-mocking`. A real-time test
asserts on a **continuously-open stream** — a connection with no single synchronous return to assert on the
next line.

> **The discipline this skill encodes — four ideas, identical across all three stacks:**
>
> 1. **Real-time = await a message on a CONDITION, never a sleep.** Drain frames into a buffer (`Channel<T>`)
>    or complete a `TaskCompletionSource` from the frame event, and **await it with a bounded timeout** —
>    never `Task.Delay(2000)` standing in for "it probably arrived". The eventual-consistency lineage of
>    `qa-dotnet:messaging-testing`.
> 2. **Drain BEFORE you act.** Start the receive loop / subscribe the frame event **before** the action that
>    triggers the first frames, or you race the server and lose them.
> 3. **Assert the whole lifecycle, not just a payload.** The open handshake (HTTP **101** for WS), the frames,
>    **and** the clean close (`WebSocketCloseStatus.NormalClosure` = **1000**, or the contract's code). "Emits
>    N then closes" = read until the **server** closes, *then* assert the count and the close.
> 4. **Two transports × two surfaces — choose deliberately.** WebSocket vs SSE; **protocol-client** (connect
>    from test code — backend/contract verification) vs **browser** (the app's UI opens the stream —
>    Playwright OBSERVE or MOCK). Pick the narrowest surface that proves the behaviour.

## Decision matrix — which transport, which surface, which tool

| Situation | Transport | Surface / Tool |
|-----------|-----------|----------------|
| Backend WS endpoint, no browser involved | WebSocket | **protocol-client** — `ClientWebSocket` |
| The endpoint is a **SignalR hub** | WebSocket | **protocol-client** — SignalR `HubConnection` |
| Server pushes a one-way feed (notifications, progress) | SSE | **protocol-client** — `SseParser` over a streamed `HttpClient` |
| The app's **UI** opens a WS; assert what crosses the wire | WebSocket | **browser** — `Page.WebSocket` + `FrameReceived` + `TaskCompletionSource` (OBSERVE) |
| The UI opens a WS and you want **deterministic** frames | WebSocket | **browser** — `Page.RouteWebSocketAsync` (MOCK) |
| The UI renders an SSE feed and you want it deterministic | SSE | **browser** — a fixed event set: a `Times = 1` route over a route answering `204` |
| SSE timing, reconnect or `Last-Event-ID` resume in the browser | SSE | **browser** against a **real SSE test server** — a route cannot stream |
| Async **queue/topic** (a message lands, a consumer reacts) | — | **not this skill** → `qa-dotnet:messaging-testing` |

## Stack

- .NET 10 (8/9 supported — match the TFM), C# with nullable on, NUnit 4 — **async all the way**
- `System.Net.WebSockets.ClientWebSocket` — the raw protocol client
- `Microsoft.AspNetCore.SignalR.Client` (`HubConnection`) — only when the endpoint is a SignalR hub
- `System.Net.ServerSentEvents` `SseParser` (.NET 9+; `SseItem<T>.EventId` from .NET 10); on .NET 8 a line
  parser over the streamed response
- `System.Threading.Channels` (`Channel<T>`) — the frame buffer; `CancellationTokenSource(timeout)` and
  `Task.WaitAsync(timeout)` — the bounded condition-waits
- `WebApplicationFactory` **on a real Kestrel port** for in-process WS/SSE integration tests (the in-memory
  `TestServer` cannot do the WS upgrade — aspnetcore#31911)
- Browser surface: **Microsoft.Playwright.NUnit** at the pins in the **Versions** table of
  `qa/dotnet/skills/ui-test-author/playwright/SKILL.md` (this skill pins nothing; `RouteWebSocketAsync` needs
  ≥ 1.48). Every browser fixture **derives from that skill's `BaseTest`**; tests reach the page through page
  objects and the `SocketWatch` probe / `MockStreams` stub, never raw `Page` calls.
- The SUT's stream client is **constructor-injected** with its URL / `HttpClient`

## WebSocket vs SSE — what changes in the test

| | **WebSocket** | **SSE** |
|---|---|---|
| Shape | Bidirectional, text or binary, HTTP **upgrade** (101) | Server → client, UTF-8 `data:` lines over plain HTTP |
| Reconnect | **None built-in** — you implement/assert it | **Built-in** — `retry:`, `Last-Event-ID`; a `204` stops it |
| Browser | Playwright observes **and** mocks it | `EventSource`; a route answers it once |

## The bounded condition-wait — the heart of every real-time test

A frame arrives whenever the server sends it. The test **awaits the condition** with a **timeout**, returning
the instant it holds and *failing* when it never does — a failure that names what was missing, never a silent
pass. Two primitives, and nothing else:

| Surface | Primitive | Fails with |
|---|---|---|
| Protocol client | Frames drained into a `Channel<T>`; `AwaitFrame.NextAsync` / `ReadToEndAsync` read under a `CancellationTokenSource` deadline | `TimeoutException` listing the frames that did arrive |
| Browser (Playwright) and SignalR | A `TaskCompletionSource` completed from the frame event or `On<T>` handler, awaited with `.WaitAsync(timeout)` | `TimeoutException` at the await |

## Deep-dive reference

[`references/details.md`](references/details.md) holds **0. `AwaitFrame`** (the channel reads, the one wait condition
with a `catch`) and the protocol-client surfaces — **1. raw WebSocket (`WebSocketProbe`)**, **2. SignalR hub
(`HubConnection`)**, **3. SSE (`SseProbe`)** — plus **Disciplines & gotchas** (auth on the socket,
reconnection, heartbeat, fragmentation, the Kestrel port), the project layout and **Examples**. Read it when
the task touches them.

## Browser surface 1 — OBSERVE WebSocket frames (Playwright)

When the **app's UI** opens the socket and the real backend is fine, observe the frames the page receives.
`IWebSocket` has events (`FrameReceived`, `FrameSent`, `Close`, `SocketError`) and two properties, `IsClosed`
and `Url` — **there is no `WaitForEventAsync` on it**. So `SocketWatch` subscribes `Page.WebSocket` **before**
the action, hooks each matching socket's `FrameReceived`, and completes a `TaskCompletionSource` when a frame
matches; the test awaits it with `WaitAsync(timeout)`.

```csharp
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Example.UiTests.Support;

public sealed class SocketWatch(IPage page)
{
    public Task<IWebSocketFrame> FrameAsync(Regex url, Func<string, bool> matches)
    {
        TaskCompletionSource<IWebSocketFrame> frame = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.WebSocket += (_, socket) =>
        {
            if (url.IsMatch(socket.Url))
            {
                socket.FrameReceived += (_, received) =>
                {
                    if (received.Text is { } text && matches(text))
                    {
                        frame.TrySetResult(received);
                    }
                };
            }
        };
        return frame.Task;
    }

    public Task<IWebSocket> ClosedAsync(Regex url)
    {
        TaskCompletionSource<IWebSocket> closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.WebSocket += (_, socket) =>
        {
            if (url.IsMatch(socket.Url))
            {
                socket.Close += (_, closedSocket) => closed.TrySetResult(closedSocket);
            }
        };
        return closed.Task;
    }
}
```

```csharp
using System.Text.RegularExpressions;
using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Live prices")]
public class LiveFeedBrowserTests : BaseTest
{
    private static readonly Regex PricesSocket = new("/ws/prices$");
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(10);

    private SocketWatch _sockets = null!;
    private MockStreams _streams = null!;
    private PricesClient _pricesClient = null!;
    private TradingPage _tradingPage = null!;
    private AlertsPage _alertsPage = null!;

    [SetUp]
    public void CreateProbesAndPages()
    {
        _sockets = new SocketWatch(Page);
        _streams = new MockStreams(Page);
        _pricesClient = new PricesClient(Page.APIRequest);
        _tradingPage = new TradingPage(Page);
        _alertsPage = new AlertsPage(Page);
    }

    [Test]
    [Category("critical")]
    public async Task Should_ShowTheNewPrice_When_ItChangesOnAnOpenPage()
    {
        Task<IWebSocketFrame> newPrice = _sockets.FrameAsync(PricesSocket, text => text.Contains("101.50"));
        await _tradingPage.OpenAsync();

        await _pricesClient.SetPriceAsync("ACME", 101.50m);

        IWebSocketFrame frame = await newPrice.WaitAsync(FrameTimeout);
        await Expect(_tradingPage.AcmePrice, $"ACME price after frame {frame.Text}").ToHaveTextAsync("101.50");
    }

    [Test]
    [Category("critical")]
    public async Task Should_StopThePriceFeed_When_TheUserSignsOut()
    {
        Task<IWebSocket> closed = _sockets.ClosedAsync(PricesSocket);
        await _tradingPage.OpenAsync();

        await _tradingPage.SignOutAsync();

        IWebSocket socket = await closed.WaitAsync(FrameTimeout);
        Assert.That(socket.IsClosed, Is.True, $"{socket.Url} after sign-out");
    }
}
```

- `FrameAsync` and `ClosedAsync` are called **before** the page opens the socket; the returned task is awaited after the action.
- `TradingPage.OpenAsync()` returns once the ticker says `Live`. A price set earlier is pushed to nobody.
- The price is staged through `PricesClient`, so the screen is compared with a literal. `ACME` is a symbol only this class changes.
- The frame's payload is `IWebSocketFrame.Text` (or `.Binary`), never the frame itself as a string;
  `IsClosed` is a property, not a method.
- A missed frame fails at the `WaitAsync` line; `BaseTest` keeps the trace.

## Browser surface 2 — MOCK WebSocket frames (`RouteWebSocketAsync`)

When you need **deterministic** frames, mock the socket with `Page.RouteWebSocketAsync` (≥ 1.48). By default
the routed socket does **not** connect to the server — you script both directions. Register it **before** the
page opens the socket.

```csharp
using System.Net;
using System.Text.Json;
using Microsoft.Playwright;

namespace Example.UiTests.Support;

public sealed record AlertEvent(string Id, string Text);

public sealed class MockStreams(IPage page)
{
    public Task HaltTradingOnSubscribeAsync(string symbol) =>
        page.RouteWebSocketAsync("**/ws/market-status", socket =>
            socket.OnMessage(frame =>
            {
                if (frame.Text == "subscribe")
                {
                    socket.Send(JsonSerializer.Serialize(new { type = "halt", symbol }));
                }
            }));

    public async Task ServeAlertsAsync(params AlertEvent[] alerts)
    {
        await page.RouteAsync("**/api/alerts/stream", route => route.FulfillAsync(new() { Status = (int)HttpStatusCode.NoContent }));
        await page.RouteAsync("**/api/alerts/stream", route => route.FulfillAsync(new()
        {
            Status = (int)HttpStatusCode.OK,
            ContentType = "text/event-stream",
            Body = string.Concat(alerts.Select(alert => $"id: {alert.Id}\ndata: {alert.Text}\n\n")),
        }), new() { Times = 1 });
    }
}
```

```csharp
[Test]
[Category("critical")]
public async Task Should_BlockNewOrders_When_TradingIsHalted()
{
    await _streams.HaltTradingOnSubscribeAsync("ACME");

    await _tradingPage.OpenAsync();

    await Expect(_tradingPage.BuyButton, "buy button of a halted symbol").ToBeDisabledAsync();
}
```

- `OnMessage` receives an `IWebSocketFrame`; compare `frame.Text`, never the frame.
- **Pass-through / rewrite:** `socket.ConnectToServer()` inside the handler returns the server side — forward
  most frames, rewrite the one under test. For "the server spontaneously emits" scenarios, an OBSERVE test
  against a real test server is more reliable than driving the route on demand (Playwright #33370).

## Browser surface 3 — SSE in the browser: a fixed event set, then `204`

`EventSource` is a plain HTTP `GET`. A route **cannot stream**: `FulfillAsync` sends one body and ends the
response, so the page reads every event at once — and then `EventSource` **reconnects and fetches them again**.
A "chunked `text/event-stream`" route body is that defect. `MockStreams.ServeAlertsAsync` serves the
events once (`Times = 1`) over a route answering `204`, which the SSE spec defines as "stop reconnecting";
routes match newest first, so the `Times = 1` route answers the first request and the `204` every one after.

```csharp
[Test]
[Category("regression")]
public async Task Should_WarnOnce_When_TheSameAlertIsPushedTwice()
{
    await _streams.ServeAlertsAsync(
        new AlertEvent("42", "Margin call on ACME"),
        new AlertEvent("42", "Margin call on ACME"),
        new AlertEvent("43", "Trading resumes at 14:00"));

    await _alertsPage.OpenAsync();

    await Expect(_alertsPage.Items, "alerts listed").ToHaveTextAsync(["Margin call on ACME", "Trading resumes at 14:00"]);
}
```

- Routed events prove what the page does with them, here that a repeated id is one alert. Timing between events, the reconnect after a drop, `retry:` and the
  `Last-Event-ID` resume need a **real SSE test server** — or the protocol-client `SseProbe`
  (`references/details.md` §3) for the server's own sequence.
- Chromium and WebKit stop on the routed `204`; Firefox has not been run.

## Anti-patterns

- **`await Task.Delay(2000)` then read one frame.** Races the server. *Fix:* `AwaitFrame.NextAsync` /
  `TaskCompletionSource` + `WaitAsync(timeout)`.
- **`ws.WaitForEventAsync(...)`, `ws.IsClosed()`, `OnMessage(message => message.Contains(...))`.** None compiles
  against `IWebSocket` / `IWebSocketRoute`. *Fix:* `FrameReceived` + a `TaskCompletionSource`; `IsClosed` is a
  property; `frame.Text`.
- **A "chunked" `text/event-stream` route body for browser SSE.** It arrives at once and replays on reconnect.
  *Fix:* the fixed event set + `204`; a real server for timing.
- **Subscribing after the action.** The first frames fire before you listen. *Fix:* arm first, act, then await.
- Protocol-client mistakes — one `ReceiveAsync` per message, a buffered SSE response, a socket never closed,
  `ClientWebSocket` against a SignalR hub — are listed in `references/details.md`.

## Rules (hard constraints)

- **Real-time = await a condition, never a sleep.** `AwaitFrame` channel reads,
  `TaskCompletionSource.WaitAsync(timeout)`; no `Task.Delay`/`Thread.Sleep`/`WaitForTimeoutAsync` as a wait.
- **Drain before you act** — start the pump / subscribe `Page.WebSocket` / register `On<T>` / route the socket
  **before** the trigger.
- **Assert the whole lifecycle** — the 101 upgrade (`ConnectAsync` throwing is the negative assertion), the
  frames, **and** the clean close, made by the server and not by the test's own dispose.
- **Browser SSE is a fixed event set + `204`**; timing, reconnect and `Last-Event-ID` go to a real server.
- **Browser fixtures derive from `BaseTest`** and reach the page through page objects, probes and stubs built in
  `[SetUp]`; no `Playwright.CreateAsync()`, no `try`/`catch`/`finally` in a test.
- **Auth tokens from env, never logged**; async all the way; `Should_X_When_Y` names; PascalCase test ids.
