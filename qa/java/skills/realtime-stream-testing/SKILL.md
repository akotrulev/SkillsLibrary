---
name: realtime-stream-testing
description: Use when testing WebSocket or SSE streams in Java/TestNG with protocol clients or Playwright, asserting frames without sleeps. Triggers "test our WebSocket endpoint". Not for plain HTTP (api-tests).
disable-model-invocation: true
---

# WebSocket & SSE Testing (Java 21 / TestNG / Playwright 1.63)

The Java expression of the family the .NET sibling leads (`qa-dotnet:realtime-stream-testing`): the four ideas
and the section order are the same; the protocol clients are OkHttp / Spring, the await primitive is Awaitility /
`BlockingQueue.poll`, and the browser surface is Playwright for Java on the suite's `BaseTest`.

Real-time tests assert one of two things about a **continuously-open stream** — a connection with no single
synchronous return you can assert on the next line:

- **A WebSocket** — a *bidirectional*, full-duplex channel (text **or** binary), no built-in reconnect. Used
  for chat, collaboration, live trading. You assert frames **in both directions** plus the open/close lifecycle.
- **An SSE stream** — a *server→client-only*, text/UTF-8 channel over **plain HTTP** (no upgrade handshake),
  with **auto-reconnect + `Last-Event-ID`** built into the protocol. Used for notification feeds, progress,
  server-pushed dashboards. You assert the event sequence and that the client resumes from `Last-Event-ID`.

> **The discipline this skill encodes — four ideas, identical across all three stacks:**
>
> 1. **Real-time = await a message on a CONDITION, never a sleep.** A stream delivers "soon", on the server's
>    schedule. Drain frames into a `BlockingQueue` and **await the expected frame / count with a bounded
>    timeout** (Awaitility `await().atMost(...).until(...)` or `queue.poll(5, SECONDS)`) — never
>    `Thread.sleep(2000)` standing in for "it probably arrived".
> 2. **Drain BEFORE you act.** Register the `WebSocketListener` / arm `page.waitForWebSocket` **before** the
>    action that triggers the first frames, or you race the server and lose them.
> 3. **Assert the whole lifecycle, not just a payload.** The open handshake (HTTP **101 Switching Protocols**
>    for WS — surfaced in `onOpen`), the frames, **and** the clean close (close code **1000**, or the
>    contract's documented close code), made by the server and not by the test's own `close()`. "Server emits N then
>    closes" = read until the server closes, *then* assert the count and the code.
> 4. **Two transports × two surfaces — choose deliberately.** **Transport:** WebSocket (bidirectional) vs SSE
>    (server→client, auto-reconnect). **Surface:** protocol-client (connect from test code, no browser —
>    backend/contract verification) vs browser (the app's UI opens the stream — Playwright **observe** or
>    **mock**). Pick the narrowest surface that proves the behaviour.

## Decision matrix — which transport, which surface, which tool

| Situation | Transport | Surface / Tool |
|-----------|-----------|----------------|
| Backend WS endpoint, no browser involved (chat, trading feed) | WebSocket | **protocol-client** — OkHttp `WebSocket` |
| The endpoint speaks **STOMP-over-WS** (Spring messaging) | WebSocket | **protocol-client** — Spring `WebSocketStompClient` |
| Server pushes a one-way feed (notifications, progress, live dashboard) | SSE | **protocol-client** — OkHttp-SSE / `WebClient` `Flux<ServerSentEvent>` |
| The app's **UI** opens a WS and you assert what crosses the wire | WebSocket | **browser** — `waitForWebSocket` + `waitForFrameReceived` (observe) |
| The UI opens a WS and you want **deterministic** frames (no real server) | WebSocket | **browser** — `routeWebSocket` (mock) |
| What the UI does with a fixed set of SSE events | SSE | **browser** — a one-time `text/event-stream` route over a `204` route |
| SSE **timing**, reconnect or `Last-Event-ID` resume | SSE | a **real SSE server** — the protocol client, or the browser against it |
| Async **queue/topic** (OrderPlaced lands on a queue, a consumer reacts) | — | **not this skill** → `qa-java:messaging-testing` etc. |

## Stack

- Java 21, TestNG, Gradle (Kotlin DSL) — async handled via listeners + `BlockingQueue`; tests are synchronous
- `com.squareup.okhttp3:okhttp` — the raw WebSocket client (`newWebSocket` + `WebSocketListener`)
- `com.squareup.okhttp3:okhttp-sse` — the SSE client (`EventSources` + `EventSourceListener`); **or**
  `org.springframework:spring-webflux` `WebClient` returning `Flux<ServerSentEvent<T>>` + `reactor-test`
  `StepVerifier` when the SUT is reactive
- `org.springframework:spring-websocket` `WebSocketStompClient` only when the endpoint speaks **STOMP**
- `org.awaitility:awaitility` — `await().atMost(...).until(...)` is the **bounded condition-wait**;
  `BlockingQueue.poll(timeout)` is the simpler form
- `org.springframework.boot:spring-boot-starter-test` `@SpringBootTest(webEnvironment = RANDOM_PORT)` — a
  **real port** so the WS upgrade works (an in-memory mock servlet can't upgrade)
- Browser surface: Playwright for Java at the pin in the **Versions** table of
  `qa/java/skills/ui-test-author/playwright/SKILL.md` (this skill pins nothing; `routeWebSocket` needs ≥ 1.48).
  Browser classes **extend `BaseTest`** (`qa/java/skills/ui-test-author/playwright`) and reach the page through page objects and one `MockStreams` stub
- The SUT's stream client is **constructor-injected** with its URL / an `OkHttpClient` — never a hard-coded
  URL read inside an `@Test`. Test-side clients: `WebSocketProbe`, `SseProbe` (`references/details.md`)

## WebSocket vs SSE — when each, and what changes in the test

| | **WebSocket** | **SSE (Server-Sent Events)** |
|---|---|---|
| Direction | Bidirectional (client ↔ server) | Server → client only |
| Payload | Text **or** binary | Text/UTF-8 only (`data:` lines) |
| Transport | HTTP **upgrade** (101 Switching Protocols) | Plain HTTP streaming `text/event-stream` |
| Reconnect | **None built-in** — you implement/assert it | **Built-in** — auto-reconnect honoring `retry:` + `Last-Event-ID` |
| Browser API | `WebSocket` (Playwright can observe **and** mock) | `EventSource` (just HTTP — no Playwright stream API) |
| Test focus | Full-duplex frames + open/close lifecycle | Event sequence + resume-from-`Last-Event-ID` |

## The bounded condition-wait — the heart of every real-time test

A frame arrives whenever the server sends it. The listener pushes frames into a `BlockingQueue` and completes a
`CompletableFuture` when the stream ends; the test polls for the next frame, or waits for the end and reads them all.

```java
package com.example.apitests.support.realtime;

import java.time.Duration;
import java.util.List;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;

public final class AwaitFrame {
    public static final Duration TIMEOUT = Duration.ofSeconds(5);

    private AwaitFrame() {
    }

    public static <T> T next(BlockingQueue<T> frames, CompletableFuture<?> ended) throws InterruptedException {
        T frame = frames.poll(TIMEOUT.toMillis(), TimeUnit.MILLISECONDS);
        if (frame == null) {
            throw new AssertionError("No frame arrived within " + TIMEOUT + "; end of the stream: " + ended);
        }
        return frame;
    }

    public static <T> List<T> untilTheEnd(BlockingQueue<T> frames, CompletableFuture<?> ended)
            throws InterruptedException, ExecutionException {
        try {
            ended.get(TIMEOUT.toMillis(), TimeUnit.MILLISECONDS);
            return List.copyOf(frames);
        } catch (TimeoutException e) {
            throw new AssertionError("The stream did not end within " + TIMEOUT + "; frames that arrived: " + frames, e);
        }
    }
}
```

Both return the instant the condition holds and *fail* if it never does, with what did arrive; a stream that broke reports its own
exception. A fixed sleep races the server — slow when the frame is fast, flaky when it's slow.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **Protocol-client 1 —
raw WebSocket (OkHttp)**; **Protocol-client 2 — STOMP-over-WebSocket (Spring)**; **Protocol-client 3 — SSE
(OkHttp-SSE / `WebClient`)**; **Browser page objects and `MockStreams`**; **Disciplines & gotchas** (lifecycle,
reconnect, fragmentation, socket auth, heartbeat, the real-port rule) — every real-time test applies them.

## The browser page objects and fixture

Browser tests extend `BaseTest` and build these in their own `@BeforeMethod` (`references/details.md` §
Browser page objects and `MockStreams`):

| Call | Gives the test |
|---|---|
| `tradingPage.open()` | navigates, waits until the ticker says `Live`, and returns the Playwright `WebSocket` it armed **before** navigating |
| `tradingPage.acmePrice()` / `tradingPage.buyButton()` / `alertsPage.items()` | the locators the stream drives |
| `pricesClient.setPrice(symbol, price)` | stages a price through the API, so the screen is compared with a literal |
| `mockStreams.haltTradingOnSubscribe(symbol)` | a `routeWebSocket` mock answering the page's subscribe frame |
| `mockStreams.serveAlerts(alerts)` | a one-time `text/event-stream` body, then `204` for every reconnect |

## Browser surface 1 — OBSERVE WebSocket frames

When the **app's UI** opens the socket and the real backend is fine, **observe** the frames. The page object arms
`waitForWebSocket` before it navigates; the test awaits a frame on a predicate, with the action inside the wait, never a sleep.

```java
@Test(groups = {"prices", "critical"})
public void Should_ShowTheNewPrice_When_ItChangesOnAnOpenPage() {
    WebSocket prices = tradingPage.open();

    prices.waitForFrameReceived(
            new WebSocket.WaitForFrameReceivedOptions().setPredicate(frame -> frame.text().contains("101.50")),
            () -> pricesClient.setPrice("ACME", new BigDecimal("101.50")));

    assertThat(tradingPage.acmePrice()).hasText("101.50");
}

@Test(groups = {"prices", "critical"})
public void Should_StopThePriceFeed_When_TheUserSignsOut() {
    WebSocket prices = tradingPage.open();

    tradingPage.signOutAndWaitForClose(prices);

    Assert.assertTrue(prices.isClosed(), "price socket " + prices.url() + " closed after the sign-out");
}
```

`ACME` is a symbol only this class changes. A price set before the ticker says `Live` is pushed to nobody.

`WebSocket` exposes `onFrameSent` / `onFrameReceived` (`WebSocketFrame.text()` / `.binary()`), `onClose`,
`isClosed()` and the `waitForFrame…` methods; Java has no wait for the close, so the page object waits on `isClosed()` — enough to assert direction, payload and lifecycle of what the page
actually sends and receives. A failed observe test's trace records the WebSocket traffic
(`qa/java/skills/evidence-capture`).

## Browser surface 2 — MOCK WebSocket frames (`routeWebSocket`, ≥ 1.48)

When you need **deterministic** frames, **mock** the socket. By default the routed socket does **not** connect
to the real server — `MockStreams.haltTradingOnSubscribe` answers the page's subscribe frame with a canned halt
frame. The route's handler is a `Consumer<WebSocketFrame>`: it reads the page's message with `frame.text()`.
Register it **before** the page opens the socket.

```java
@Test(groups = {"trading", "critical"})
public void Should_BlockNewOrders_When_TradingIsHalted() {
    mockStreams.haltTradingOnSubscribe("ACME");

    tradingPage.open();

    assertThat(tradingPage.buyButton()).isDisabled();
}
```

- **Pass-through / intercept-and-modify:** `ws.connectToServer()` inside the handler returns the *server-side*
  route — forward most frames to the real backend and rewrite only the one under test.
- **Caveat (Playwright #33370):** driving server-initiated frames *on demand* from the route (outside a message
  handler) has had quirks — for "server spontaneously emits" scenarios, observe a real test server instead.

## Browser surface 3 — SSE in the browser

Playwright has **no stream API for SSE** — `EventSource` is a streaming HTTP `GET`, and `route.fulfill` answers it
with **one whole body, then ends the response**. The page's `EventSource` reads every event in that body at once,
fires `error`, and **reconnects** after `retry:` ms — fetching the same events again. A "chunked"
`text/event-stream` body is therefore not a stream: it cannot model events arriving over time, a slow stream or
a mid-stream drop, and it replays on every reconnect. What it can model is a fixed set of events, to prove what the page does
with them: `MockStreams.serveAlerts` answers the first request with the events (`setTimes(1)`) and every
reconnect with **`204`**, which tells `EventSource` to stop reconnecting.

```java
@Test(groups = {"alerts", "regression"})
public void Should_WarnOnce_When_TheSameAlertIsPushedTwice() {
    mockStreams.serveAlerts(List.of(
            new AlertEvent("42", "Margin call on ACME"),
            new AlertEvent("42", "Margin call on ACME"),
            new AlertEvent("43", "Trading resumes at 14:00")));

    alertsPage.open();

    assertThat(alertsPage.items()).hasText(new String[] {"Margin call on ACME", "Trading resumes at 14:00"});
}
```

For timing, reconnect and `Last-Event-ID` resume, run a real SSE endpoint (the app's, or a small test server) and
assert through the protocol client (`references/details.md`), or drive the browser against it.

## Anti-patterns

- **`Thread.sleep(2000)` then read one frame.** Races the server. *Fix:* `AwaitFrame.next(frames, ended)`.
- **Buffering the SSE response with a read timeout.** A finite `readTimeout` aborts an open-ended stream
  mid-flight. *Fix:* `readTimeout(Duration.ZERO)` on the OkHttp-SSE client (or `WebClient` + `StepVerifier`).
- **Wiring the listener / subscribing *after* the action.** *Fix:* `newWebSocket` / `session.subscribe(...)` /
  `waitForWebSocket` **before** the trigger.
- **Never closing the socket** (or asserting only the payload). *Fix:* close in `@AfterMethod(alwaysRun = true)`;
  assert the server's `closeCode()`.
- **Closing the socket in the test, then asserting code 1000.** The server only echoes the test's own close. *Fix:* read until
  the server closes.
- **A `route.fulfill` "chunked" `text/event-stream` body as an SSE stream.** It arrives at once and replays on
  every reconnect. *Fix:* a fixed event set over a `204` route; a real SSE server for timing.
- **`ws.onMessage(message -> message.contains(...))` on a `WebSocketRoute`.** The handler receives a
  `WebSocketFrame`, not a `String`. *Fix:* `frame.text()`.
- **Raw `page.` calls in a browser test.** *Fix:* page objects and `MockStreams`.
- **Using OkHttp raw `WebSocket` for a STOMP endpoint.** *Fix:* `WebSocketStompClient`.

## Rules (hard constraints)

- **Real-time = await a condition, never a sleep.** `poll(timeout)` / Awaitility / Playwright
  `waitForFrameReceived(predicate)`. No `Thread.sleep` / `page.waitForTimeout` as a wait.
- **Drain before you act** — wire the listener / `subscribe` / arm `waitForWebSocket` **before** the trigger.
- **Assert the whole lifecycle** — the 101 upgrade, the frames, **and** the clean close (code **1000** / the
  contract's close code), made by the server. "N then close" = read until the server closes, *then* assert both.
- **Use the right client** — OkHttp `WebSocket` (raw, reassembles), `WebSocketStompClient` (STOMP), OkHttp-SSE /
  `WebClient` `Flux` (SSE, no read timeout).
- **Browser SSE is mocked only as a fixed event set followed by `204`**; anything about time goes to a real server.
- **Browser tests extend `BaseTest`** and reach the page through page objects and `MockStreams`; probes and
  sockets close in `@AfterMethod(alwaysRun = true)`, never in a `try` inside the test.
- **Auth tokens from env, read lazily, never logged**; a browser `EventSource` can't set headers — query/cookie.
- Constructor injection for the SUT's stream client; test names `Should_X_When_Y`; one logical assertion per
  test; builders for 4+-field payloads; no secrets in code.
