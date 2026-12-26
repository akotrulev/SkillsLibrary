# Deep-dive details — `qa-dotnet:realtime-stream-testing`

**Contents:**

- Layout
- 0. AwaitFrame — bounded reads off a frame channel
- 1. Protocol client — raw WebSocket (ClientWebSocket)
- 2. Protocol client — SignalR hub (HubConnection)
- 3. Protocol client — SSE (SseProbe)
- Browser page objects
- Disciplines & gotchas
- Anti-patterns (protocol client)
- Examples

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Layout

```
IntegrationTests/                       UiTests/
├── Realtime/                           ├── Support/SocketWatch.cs   (OBSERVE)
│   ├── AwaitFrame.cs                   ├── Support/MockStreams.cs   (MOCK: WebSocket + the SSE event set)
│   ├── WebSocketProbe.cs               ├── Pages/TradingPage.cs, AlertsPage.cs
│   ├── ChatHubProbe.cs                 └── Tests/LiveFeedBrowserTests.cs
│   └── SseProbe.cs
├── Fixtures/AppFixture.cs
├── ChatWebSocketTests.cs
├── ChatHubTests.cs
└── ExportProgressTests.cs
```

`AppFixture` hosts the app with `WebApplicationFactory` on a **real Kestrel port** and exposes `BaseUri`,
`BaseWsUri` and `CreateClient()`; the in-memory `TestServer` cannot perform the WebSocket upgrade
(aspnetcore#31911). The `UiTests/` side is the Playwright project from `qa/dotnet/skills/ui-test-author/playwright`.

## 0. `AwaitFrame` — bounded reads off a frame channel

```csharp
using System.Threading.Channels;

namespace IntegrationTests.Realtime;

public static class AwaitFrame
{
    public static async Task<T> NextAsync<T>(ChannelReader<T> frames, TimeSpan timeout)
    {
        using CancellationTokenSource deadline = new(timeout);
        try
        {
            return await frames.ReadAsync(deadline.Token);
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException($"No frame arrived within {timeout}.", e);
        }
    }

    public static async Task<IReadOnlyList<T>> ReadToEndAsync<T>(ChannelReader<T> frames, TimeSpan timeout)
    {
        using CancellationTokenSource deadline = new(timeout);
        List<T> seen = [];
        try
        {
            await foreach (T frame in frames.ReadAllAsync(deadline.Token))
            {
                seen.Add(frame);
            }

            return seen;
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException($"The stream did not end within {timeout}. {seen.Count} frames arrived: {string.Join(" | ", seen)}", e);
        }
    }
}
```

- The deadline lives **inside** the `CancellationTokenSource`; the read returns the moment a frame is queued.
- `ReadToEndAsync` returns once the probe completes the channel, which is when the server ended the stream. A stream that
  never ends is read with `NextAsync`, once per frame the test needs.
- This wait condition is the one place a `catch` sits in the skill: it turns the deadline into a `TimeoutException`
  carrying what did arrive. The filter catches only the deadline's own cancellation; a channel completed with
  an error throws `ChannelClosedException`, which passes through with the probe's failure inside it.

## 1. Protocol client — raw WebSocket (`ClientWebSocket`)

The test **is** a WebSocket client. `ClientWebSocket` does **not** reassemble fragments — a logical message
can span several frames — so the pump loops on `ReceiveAsync` until `EndOfMessage`. The pump starts inside
`ConnectAsync`, before the caller sends anything, so the server's reply cannot arrive unheard.

```csharp
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace IntegrationTests.Realtime;

public sealed class WebSocketProbe : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly ClientWebSocket _socket = new();
    private readonly Channel<string> _frames = Channel.CreateUnbounded<string>();
    private Task _pump = Task.CompletedTask;

    public WebSocketCloseStatus? CloseStatus => _socket.CloseStatus;

    public async Task ConnectAsync(Uri uri, Action<ClientWebSocketOptions>? configure = null)
    {
        configure?.Invoke(_socket.Options);
        await _socket.ConnectAsync(uri, CancellationToken.None);
        _pump = PumpAsync().ContinueWith(
            pump => _frames.Writer.TryComplete(pump.Exception?.GetBaseException()), TaskScheduler.Default);
    }

    public Task SendAsync<T>(T message) =>
        _socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    public async Task<T> NextAsync<T>()
    {
        string frame = await AwaitFrame.NextAsync(_frames.Reader, Timeout);
        return JsonSerializer.Deserialize<T>(frame, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException($"The frame is null, not a {typeof(T).Name}");
    }

    public Task<IReadOnlyList<string>> ReadUntilServerClosesAsync() => AwaitFrame.ReadToEndAsync(_frames.Reader, Timeout);

    public async ValueTask DisposeAsync()
    {
        if (_socket.State == WebSocketState.Open)
        {
            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
        }

        await _pump;
        _socket.Dispose();
    }

    private async Task PumpAsync()
    {
        byte[] buffer = new byte[8 * 1024];
        using MemoryStream message = new();
        while (_socket.State == WebSocketState.Open)
        {
            WebSocketReceiveResult result = await _socket.ReceiveAsync(buffer, CancellationToken.None);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await AcknowledgeServerCloseAsync();
                return;
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                _frames.Writer.TryWrite(Encoding.UTF8.GetString(message.ToArray()));
                message.SetLength(0);
            }
        }
    }

    private async Task AcknowledgeServerCloseAsync()
    {
        if (_socket.State == WebSocketState.CloseReceived)
        {
            await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "ack", CancellationToken.None);
        }
    }
}
```

- **`ConnectAsync` throwing is the failed-handshake assertion** — a non-101 upgrade throws `WebSocketException`.
- **The pump's failure reaches the test.** `ContinueWith` completes the channel with the pump's exception, so
  the next `AwaitFrame` read throws `ChannelClosedException` wrapping it instead of timing out silently.
- **Only a server-initiated close is acknowledged.** When the test closes first, `CloseAsync` completes the
  handshake and the pump's pending receive returns the close; echoing it again would throw.
- **The probe reads until the server closes.** A test that takes three frames and then closes the socket itself always sees
  `NormalClosure`, and never sees a fourth frame.
- `?member=` stands for the test sign-in of the hosted app; the ways to send a real token are under Disciplines.

```csharp
using System.Net.WebSockets;
using IntegrationTests.Realtime;
using NUnit.Framework;

namespace IntegrationTests;

public sealed record NewChatMessage(string Text);

public sealed record ChatMessage(string From, string Text);

public class ChatWebSocketTests : AppFixture
{
    [Test]
    [Category("critical")]
    public async Task Should_ReachTheOtherMember_When_AMessageIsSaid()
    {
        await using WebSocketProbe ana = new();
        await using WebSocketProbe boris = new();
        await ana.ConnectAsync(new Uri(BaseWsUri, "/ws/chat?member=ana"));
        await boris.ConnectAsync(new Uri(BaseWsUri, "/ws/chat?member=boris"));

        await ana.SendAsync(new NewChatMessage("hello"));

        ChatMessage received = await boris.NextAsync<ChatMessage>();
        Assert.That(received, Is.EqualTo(new ChatMessage("ana", "hello")), "message Boris received");
    }

    [Test]
    [Category("critical")]
    public async Task Should_EndTheTrialFeed_When_ItsThreeQuotesAreSent()
    {
        await using WebSocketProbe trial = new();
        await trial.ConnectAsync(new Uri(BaseWsUri, "/ws/quotes/trial"));

        IReadOnlyList<string> quotes = await trial.ReadUntilServerClosesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(quotes, Has.Count.EqualTo(3), "quotes before the close");
            Assert.That(trial.CloseStatus, Is.EqualTo(WebSocketCloseStatus.NormalClosure), "close status");
        });
    }
}
```

## 2. Protocol client — SignalR hub (`HubConnection`)

When the endpoint is a **SignalR hub**, use the **real client**: `HubConnection` reassembles messages, handles
the heartbeat and, with `WithAutomaticReconnect`, reconnects, so you assert at the *hub* level. The await
primitive is a `TaskCompletionSource<T>` completed inside the `On<T>` handler — registered **before**
`StartAsync` — and awaited with `WaitAsync(timeout)`.

```csharp
using Microsoft.AspNetCore.SignalR.Client;

namespace IntegrationTests.Realtime;

public sealed class ChatHubProbe : IAsyncDisposable
{
    private readonly HubConnection _connection;
    private readonly TaskCompletionSource<ChatMessage> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ChatHubProbe(Uri hub)
    {
        _connection = new HubConnectionBuilder().WithUrl(hub).WithAutomaticReconnect().Build();
        _connection.On<string, string>("ReceiveMessage", (from, text) => _received.TrySetResult(new ChatMessage(from, text)));
    }

    public async Task JoinAsync(string room)
    {
        await _connection.StartAsync();
        await _connection.InvokeAsync("Join", room);
    }

    public Task SayAsync(string room, string text) => _connection.InvokeAsync("Say", room, text);

    public Task<ChatMessage> FirstMessageAsync() => _received.Task.WaitAsync(TimeSpan.FromSeconds(5));

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
```

```csharp
[Test]
[Category("critical")]
public async Task Should_ReachTheRoom_When_AMemberSpeaksInIt()
{
    await using ChatHubProbe ana = new(new Uri(BaseUri, "/hubs/chat?member=ana"));
    await using ChatHubProbe boris = new(new Uri(BaseUri, "/hubs/chat?member=boris"));
    await ana.JoinAsync("general");
    await boris.JoinAsync("general");

    await ana.SayAsync("general", "hi");

    ChatMessage received = await boris.FirstMessageAsync();
    Assert.That(received, Is.EqualTo(new ChatMessage("ana", "hi")), "message Boris received");
}
```

Both members have joined before either speaks, or the message is sent to an empty room. `StartAsync()` *is* the condition-wait for "connected" — never sleep after it. Reconnect and keep-alive
(`KeepAliveInterval` / `ServerTimeout`) are asserted as behaviour (`connection.State`, the next message after a
drop), not re-implemented.

## 3. Protocol client — SSE (`SseProbe`)

SSE is **plain HTTP**: a `GET` whose body streams `text/event-stream`. `SseParser` (.NET 9+) parses it;
`SseItem<T>.EventId` is there from .NET 10. On .NET 8, read the stream line by line — accumulate `data:`, take
`event:` and `id:`, dispatch on a blank line — inside the probe. **`HttpCompletionOption.ResponseHeadersRead`**
is essential: without it `HttpClient` buffers the open-ended response and the test hangs.

```csharp
using System.Net;
using System.Net.ServerSentEvents;
using System.Threading.Channels;

namespace IntegrationTests.Realtime;

public sealed record SseEvent(string Type, string Data, string? Id);

public sealed class SseProbe(HttpClient http) : IAsyncDisposable
{
    private readonly Channel<SseEvent> _events = Channel.CreateUnbounded<SseEvent>();
    private readonly CancellationTokenSource _stop = new();
    private Task _pump = Task.CompletedTask;

    public async Task SubscribeAsync(string url, string? lastEventId = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Add("Last-Event-ID", lastEventId);
        HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _stop.Token);
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (response.StatusCode != HttpStatusCode.OK || mediaType != "text/event-stream")
        {
            throw new InvalidOperationException(
                $"GET {url} answered {(int)response.StatusCode} {mediaType}: {await response.Content.ReadAsStringAsync()}");
        }

        Stream stream = await response.Content.ReadAsStreamAsync(_stop.Token);
        _pump = PumpAsync(stream).ContinueWith(
            pump => _events.Writer.TryComplete(pump.IsCanceled ? null : pump.Exception?.GetBaseException()),
            TaskScheduler.Default);
    }

    public async Task<IReadOnlyList<string>> EventTypesUntilTheEndAsync()
    {
        IReadOnlyList<SseEvent> events = await AwaitFrame.ReadToEndAsync(_events.Reader, TimeSpan.FromSeconds(5));
        return events.Select(received => received.Type).ToList();
    }

    public async Task<string?> NextEventIdAsync()
    {
        SseEvent next = await AwaitFrame.NextAsync(_events.Reader, TimeSpan.FromSeconds(5));
        return next.Id;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _pump;
        _stop.Dispose();
    }

    private async Task PumpAsync(Stream stream)
    {
        await foreach (SseItem<string> item in SseParser.Create(stream).EnumerateAsync(_stop.Token))
        {
            _events.Writer.TryWrite(new SseEvent(item.EventType, item.Data, item.EventId));
        }
    }
}
```

```csharp
[Test]
[Category("critical")]
public async Task Should_ReportDoneLast_When_AnExportFinishes()
{
    await using SseProbe progress = new(CreateClient());

    await progress.SubscribeAsync("/sse/exports/42");

    IReadOnlyList<string> eventTypes = await progress.EventTypesUntilTheEndAsync();
    Assert.That(eventTypes, Is.EqualTo(new[] { "progress", "progress", "progress", "done" }), "events of export 42");
}

[Test]
[Category("critical")]
public async Task Should_SendOnlyTheMissedEvents_When_TheClientResumes()
{
    await using SseProbe progress = new(CreateClient());

    await progress.SubscribeAsync("/sse/exports/42", lastEventId: "2");

    string? firstEventId = await progress.NextEventIdAsync();
    Assert.That(firstEventId, Is.EqualTo("3"), "first event after the resume");
}
```

- A wrong status or content type fails `SubscribeAsync` with the body, before any event is awaited.
- Dispose cancels the read; the continuation completes the channel and never throws, so teardown is quiet
  and an earlier stream failure has already reached the test through the channel.
- **Resume:** `lastEventId` goes out as `Last-Event-ID`, and the first event is the next id — the protocol's replay contract.
- Export 42 is a finished export of three steps in the hosted app's seed.

## Browser page objects

The page objects `LiveFeedBrowserTests` builds in `[SetUp]` (SKILL.md, browser surfaces 1–3):

```csharp
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Example.UiTests.Pages;

public sealed class TradingPage(IPage page)
{
    public ILocator AcmePrice { get; } = page.GetByTestId("Ticker.AcmePrice").Describe("ACME price");

    public ILocator BuyButton { get; } = page.GetByTestId("Trade.Buy").Describe("Buy button");

    public async Task OpenAsync()
    {
        await page.GotoAsync("/trading");
        await Expect(page.GetByTestId("Ticker.Status"), "price feed status").ToHaveTextAsync("Live");
    }

    public async Task SignOutAsync() => await page.GetByTestId("Nav.SignOut").ClickAsync();
}

public sealed class AlertsPage(IPage page)
{
    public ILocator Items { get; } = page.GetByTestId("Alerts.Item").Describe("Alerts");

    public async Task OpenAsync() => await page.GotoAsync("/alerts");
}
```

One type per file in a project; they share a block here only to keep the reference short.

## Disciplines & gotchas

- **Lifecycle:** `ConnectAsync` throwing *is* the failed-handshake assertion; close in teardown (`await using`)
  and assert the close code where the contract specifies one.
- **Server emits N then closes:** `ReadUntilServerClosesAsync()`, then assert the count and the close status.
- **Reconnection / backoff:** drop the server and assert the client reconnects with increasing intervals
  (SignalR `WithAutomaticReconnect`). SSE reconnects natively, honouring `retry:` and resending
  `Last-Event-ID` — assert the missed events are replayed from that id, against a real server.
- **Fragmentation:** raw `ClientWebSocket` delivers frames, not messages — the `EndOfMessage` loop is mandatory;
  send a message that spans frames and assert it reassembles. SignalR reassembles for you.
- **Auth on the socket** — whichever the contract uses: the **query string** (`?access_token=…`, what SignalR
  uses because browsers cannot set WS headers), a **subprotocol** (`options.AddSubProtocol(token)` →
  `Sec-WebSocket-Protocol`), or the **first frame**. Read the token from env, lazily, never logged
  (`qa-dotnet:test-login-tokens`). A server-side `HttpClient` can set `Authorization` on SSE; a browser
  `EventSource` cannot set headers — query or cookie auth.
- **Heartbeat (ping/pong):** control frames are handled below the pump; assert the application-level heartbeat
  if the app sends one, and SignalR's `KeepAliveInterval` / `ServerTimeout` behaviour.
- **WS upgrade in integration tests** needs a real Kestrel port (aspnetcore#31911).

## Anti-patterns (protocol client)

- **Reading `ReceiveAsync` once and assuming a whole message.** *Fix:* loop until `EndOfMessage`.
- **Buffering the SSE response** (`GetAsync` without `ResponseHeadersRead`). *Fix:* stream the body.
- **Never closing the socket**, or asserting only the payload. *Fix:* `await using`; assert `CloseStatus`.
- **`ClientWebSocket` against a SignalR hub.** *Fix:* the real `HubConnection`.
- **An empty `catch` in a probe's pump or dispose.** It hides why the stream died. *Fix:* complete the channel
  with the pump's exception, as `WebSocketProbe` and `SseProbe` do.

## Examples

**Auth via subprotocol (token on the handshake, from env, never logged):**

```csharp
string token = await Tokens.TestUser.GetAccessTokenAsync();
await probe.ConnectAsync(new Uri(BaseWsUri, "/ws/secure"), options => options.AddSubProtocol(token));
```

**A builder for a 4+-field frame payload** (`qa-dotnet:test-data-builder`):

```csharp
ChatMessageDto message = ChatMessages.Standard().WithText("hello").WithRoom("general").Build();
await probe.SendAsync(message);
```
