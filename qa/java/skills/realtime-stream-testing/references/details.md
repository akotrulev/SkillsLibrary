# Deep-dive details — `qa-java:realtime-stream-testing`

**Contents:**

- Protocol-client 1 — raw WebSocket (OkHttp WebSocket)
- Protocol-client 2 — STOMP-over-WebSocket (Spring WebSocketStompClient)
- Protocol-client 3 — SSE (OkHttp-SSE / WebClient Flux)
- Browser page objects and MockStreams
- Disciplines & gotchas (apply to every real-time test)
- Examples

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Protocol-client 1 — raw WebSocket (OkHttp `WebSocket`)

The test **is** a WebSocket client. OkHttp's `WebSocketListener` delivers `onOpen` / `onMessage` /
`onClosing` / `onFailure` callbacks — push each message into a `BlockingQueue` so the test can
await on a condition. The listener is wired at `newWebSocket`, so it is registered before anything is sent, and
OkHttp **reassembles fragments for you** — `onMessage(String)` gives a whole logical message (unlike .NET's raw
`ReceiveAsync`). `configure` adds auth headers or the `Sec-WebSocket-Protocol` subprotocol.

```java
package com.example.apitests.support.realtime;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.WebSocket;
import okhttp3.WebSocketListener;

import java.util.List;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.function.Consumer;

public final class WebSocketProbe implements AutoCloseable {
    private static final int NORMAL_CLOSURE = 1000;
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final OkHttpClient client = new OkHttpClient();
    private final BlockingQueue<String> frames = new LinkedBlockingQueue<>();
    private final CompletableFuture<Void> opened = new CompletableFuture<>();
    private final CompletableFuture<Integer> closed = new CompletableFuture<>();
    private WebSocket socket;

    public void connect(String url) throws InterruptedException, ExecutionException, TimeoutException {
        connect(url, request -> { });
    }

    public void connect(String url, Consumer<Request.Builder> configure)
            throws InterruptedException, ExecutionException, TimeoutException {
        Request.Builder request = new Request.Builder().url(url);
        configure.accept(request);
        socket = client.newWebSocket(request.build(), new Listener());
        opened.get(AwaitFrame.TIMEOUT.toMillis(), TimeUnit.MILLISECONDS);
    }

    public void send(Object message) throws JsonProcessingException {
        socket.send(MAPPER.writeValueAsString(message));
    }

    public <T> T next(Class<T> type) throws InterruptedException, JsonProcessingException {
        return MAPPER.readValue(AwaitFrame.next(frames, closed), type);
    }

    public List<String> readUntilServerCloses() throws InterruptedException, ExecutionException {
        return AwaitFrame.untilTheEnd(frames, closed);
    }

    public int closeCode() {
        return closed.join();
    }

    @Override
    public void close() {
        if (socket != null) {
            socket.close(NORMAL_CLOSURE, "done");
        }
        client.dispatcher().executorService().shutdown();
    }

    private final class Listener extends WebSocketListener {
        @Override
        public void onOpen(WebSocket webSocket, Response response) {
            opened.complete(null);
        }

        @Override
        public void onMessage(WebSocket webSocket, String text) {
            frames.add(text);
        }

        @Override
        public void onClosing(WebSocket webSocket, int code, String reason) {
            closed.complete(code);
            webSocket.close(NORMAL_CLOSURE, "ack");
        }

        @Override
        public void onFailure(WebSocket webSocket, Throwable failure, Response response) {
            opened.completeExceptionally(failure);
            closed.completeExceptionally(failure);
        }
    }
}
```

- **`connect` throwing is the failed-handshake assertion** — a non-101 answer reaches `onFailure` as "Expected HTTP 101 response".
- **The probe reads until the server closes.** A test that takes three frames and then closes the socket itself always sees
  code 1000, and never sees a fourth frame.
- A connection that drops completes `closed` with its exception, so the read throws it instead of returning half a stream.
- A binary frame arrives in the `onMessage(WebSocket, ByteString)` overload; add it when the contract has one.
- The probes are created in `@BeforeMethod` and closed in `@AfterMethod(alwaysRun = true)` — never a try-with-resources inside
  the test. `?member=` stands for the test sign-in of the hosted app; the ways to send a real token are under Disciplines.

```java
package com.example.apitests.tests;

import com.example.apitests.support.AppFixture;
import com.example.apitests.support.realtime.WebSocketProbe;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.util.List;

@Feature("Chat")
public class ChatWebSocketTest extends AppFixture {
    private WebSocketProbe ana;
    private WebSocketProbe boris;

    @BeforeMethod(alwaysRun = true)
    public void createProbes() {
        ana = new WebSocketProbe();
        boris = new WebSocketProbe();
    }

    @AfterMethod(alwaysRun = true)
    public void closeProbes() {
        ana.close();
        boris.close();
    }

    @Test(groups = {"chat", "critical"})
    public void Should_ReachTheOtherMember_When_AMessageIsSaid() throws Exception {
        ana.connect(baseWsUri() + "/ws/chat?member=ana");
        boris.connect(baseWsUri() + "/ws/chat?member=boris");

        ana.send(new NewChatMessage("hello"));

        ChatMessage received = boris.next(ChatMessage.class);
        Assert.assertEquals(received, new ChatMessage("ana", "hello"), "message Boris received");
    }

    @Test(groups = {"quotes", "critical"})
    public void Should_EndTheTrialFeed_When_ItsThreeQuotesAreSent() throws Exception {
        ana.connect(baseWsUri() + "/ws/quotes/trial");

        List<String> quotes = ana.readUntilServerCloses();

        SoftAssert softly = new SoftAssert();
        softly.assertEquals(quotes.size(), 3, "quotes before the close: " + quotes);
        softly.assertEquals(ana.closeCode(), 1000, "close code from the server");
        softly.assertAll();
    }
}
```

`AppFixture` is the `@SpringBootTest(webEnvironment = RANDOM_PORT)` base that exposes `baseUri()` and `baseWsUri()` on a real
port. The messages are `record NewChatMessage(String text)` and `record ChatMessage(String from, String text)`.

## Protocol-client 2 — STOMP-over-WebSocket (Spring `WebSocketStompClient`)

When the endpoint speaks **STOMP** (Spring's messaging convention over WS), use `WebSocketStompClient` with a
`BlockingQueue`-backed `StompFrameHandler` — the canonical Spring integration-test
pattern, and the Java analogue of the .NET SignalR section. `connectAsync(...).get(timeout)` is the
condition-wait for the connection.

```java
package com.example.apitests.support.realtime;

import org.springframework.messaging.converter.MappingJackson2MessageConverter;
import org.springframework.messaging.simp.stomp.StompCommand;
import org.springframework.messaging.simp.stomp.StompFrameHandler;
import org.springframework.messaging.simp.stomp.StompHeaders;
import org.springframework.messaging.simp.stomp.StompSession;
import org.springframework.messaging.simp.stomp.StompSessionHandlerAdapter;
import org.springframework.scheduling.concurrent.ThreadPoolTaskScheduler;
import org.springframework.web.socket.client.standard.StandardWebSocketClient;
import org.springframework.web.socket.messaging.WebSocketStompClient;

import java.lang.reflect.Type;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

public final class ChatRoomProbe implements AutoCloseable {
    private final BlockingQueue<ChatMessage> messages = new LinkedBlockingQueue<>();
    private final CompletableFuture<Void> ended = new CompletableFuture<>();
    private final ThreadPoolTaskScheduler scheduler = new ThreadPoolTaskScheduler();
    private final WebSocketStompClient client = new WebSocketStompClient(new StandardWebSocketClient());
    private StompSession session;

    public ChatRoomProbe() {
        scheduler.initialize();
        client.setTaskScheduler(scheduler);
        client.setMessageConverter(new MappingJackson2MessageConverter());
    }

    public void join(String url, String room) throws Exception {
        session = client.connectAsync(url, new ConnectionHandler()).get(AwaitFrame.TIMEOUT.toMillis(), TimeUnit.MILLISECONDS);
        session.setAutoReceipt(true);
        CompletableFuture<Void> subscribed = new CompletableFuture<>();
        session.subscribe("/topic/rooms/" + room, new MessageHandler()).addReceiptTask(() -> subscribed.complete(null));
        subscribed.get(AwaitFrame.TIMEOUT.toMillis(), TimeUnit.MILLISECONDS);
    }

    public void say(String room, String text) {
        session.send("/app/rooms/" + room, new NewChatMessage(text));
    }

    public ChatMessage nextMessage() throws InterruptedException {
        return AwaitFrame.next(messages, ended);
    }

    @Override
    public void close() {
        client.stop();
        scheduler.shutdown();
    }

    private final class ConnectionHandler extends StompSessionHandlerAdapter {
        @Override
        public void handleTransportError(StompSession stompSession, Throwable failure) {
            ended.completeExceptionally(failure);
        }

        @Override
        public void handleException(StompSession stompSession, StompCommand command,
                StompHeaders headers, byte[] payload, Throwable failure) {
            ended.completeExceptionally(failure);
        }
    }

    private final class MessageHandler implements StompFrameHandler {
        @Override
        public Type getPayloadType(StompHeaders headers) {
            return ChatMessage.class;
        }

        @Override
        public void handleFrame(StompHeaders headers, Object payload) {
            messages.add((ChatMessage) payload);
        }
    }
}
```

```java
@Test(groups = {"chat", "critical"})
public void Should_ReachTheRoom_When_AMemberSpeaksInIt() throws Exception {
    ana.join(baseWsUri() + "/stomp?member=ana", "general");
    boris.join(baseWsUri() + "/stomp?member=boris", "general");

    ana.say("general", "hi");

    ChatMessage received = boris.nextMessage();
    Assert.assertEquals(received, new ChatMessage("ana", "hi"), "message Boris received");
}
```

- **Both members have joined before either speaks**, or the message is sent to an empty room. `subscribe` returns before the broker
  has the subscription, so `join` waits for the broker's receipt; tracking receipts needs the client's `TaskScheduler`.
- A relayed broker (RabbitMQ) sends that receipt. Spring's simple broker sends none: there the fixture's test configuration adds
  an `ExecutorChannelInterceptor` on the client inbound channel that answers the `SUBSCRIBE`.
- `handleException` reports a payload the converter could not read; the adapter's own method swallows it.
- Heartbeats and reconnects are asserted as *behaviour*: close the session, join again, and assert the next message. The scheduler
  also turns on the default heartbeats (`setDefaultHeartbeat`).

## Protocol-client 3 — SSE (OkHttp-SSE / `WebClient` `Flux`)

SSE is **plain HTTP** — a `GET` whose body streams `text/event-stream`. With **OkHttp-SSE**, an
`EventSourceListener` delivers `onEvent(id, type, data)`; push each into a `BlockingQueue` and await. The client
has no read timeout, because the stream is open-ended.

```java
package com.example.apitests.support.realtime;

import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.sse.EventSource;
import okhttp3.sse.EventSourceListener;
import okhttp3.sse.EventSources;

import java.time.Duration;
import java.util.List;
import java.util.Objects;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.LinkedBlockingQueue;

public final class SseProbe implements AutoCloseable {
    private final OkHttpClient client = new OkHttpClient.Builder().readTimeout(Duration.ZERO).build();
    private final BlockingQueue<SseEvent> events = new LinkedBlockingQueue<>();
    private final CompletableFuture<Void> ended = new CompletableFuture<>();
    private EventSource source;

    public record SseEvent(String id, String type, String data) {
    }

    public void subscribe(String url) {
        open(new Request.Builder().url(url).build());
    }

    public void resume(String url, String lastEventId) {
        open(new Request.Builder().url(url).header("Last-Event-ID", lastEventId).build());
    }

    public List<String> eventTypesUntilTheEnd() throws InterruptedException, ExecutionException {
        return AwaitFrame.untilTheEnd(events, ended).stream().map(SseEvent::type).toList();
    }

    public String nextEventId() throws InterruptedException {
        return AwaitFrame.next(events, ended).id();
    }

    @Override
    public void close() {
        source.cancel();
        client.dispatcher().executorService().shutdown();
    }

    private void open(Request request) {
        source = EventSources.createFactory(client).newEventSource(request, new Listener());
    }

    private final class Listener extends EventSourceListener {
        @Override
        public void onEvent(EventSource eventSource, String id, String type, String data) {
            events.add(new SseEvent(id, Objects.requireNonNullElse(type, "message"), data));
        }

        @Override
        public void onClosed(EventSource eventSource) {
            ended.complete(null);
        }

        @Override
        public void onFailure(EventSource eventSource, Throwable failure, Response response) {
            ended.completeExceptionally(Objects.requireNonNullElseGet(failure,
                    () -> new IllegalStateException("The stream was refused: " + response)));
        }
    }
}
```

```java
@Test(groups = {"exports", "critical"})
public void Should_ReportDoneLast_When_AnExportFinishes() throws Exception {
    progress.subscribe(baseUri() + "/sse/exports/42");

    List<String> eventTypes = progress.eventTypesUntilTheEnd();

    Assert.assertEquals(eventTypes, List.of("progress", "progress", "progress", "done"), "events of export 42: " + eventTypes);
}

@Test(groups = {"exports", "critical"})
public void Should_SendOnlyTheMissedEvents_When_TheClientResumes() throws Exception {
    progress.resume(baseUri() + "/sse/exports/42", "2");

    String firstEventId = progress.nextEventId();

    Assert.assertEquals(firstEventId, "3", "first event after the resume");
}
```

- `progress` is an `SseProbe` built in `@BeforeMethod` and closed in `@AfterMethod(alwaysRun = true)`.
- OkHttp reports a wrong status with no exception, so the listener puts the response into one; a wrong content type arrives as an
  exception. Either ends the read with its reason.
- **Resume:** the id goes out as `Last-Event-ID`, and the first event is the next one — the protocol's replay contract, asserted
  against a real server. Export 42 is a finished export of three steps in the hosted app's seed.

> **Reactive SUT alternative:** a Spring `WebClient` returning `Flux<ServerSentEvent<String>>` is asserted
> with **reactor-test** `StepVerifier` — `.expectNextCount(3).expectNextMatches(e -> e.event().equals("done")).thenCancel().verify(Duration.ofSeconds(5))`.
> Both express "N events then done" as a *condition*, never a sleep.

## Browser page objects and `MockStreams`

Browser tests extend the suite's `BaseTest` (`qa/java/skills/ui-test-author/playwright/assets/BaseTest.java`) and build
these in their own `@BeforeMethod`, after `BaseTest` has opened the page:

```java
@BeforeMethod(alwaysRun = true)
public void createStubsAndPages() {
    mockStreams = new MockStreams(page);
    pricesClient = new PricesClient(page.request());
    tradingPage = new TradingPage(page);
    alertsPage = new AlertsPage(page);
}
```

A page object that opens a socket arms `waitForWebSocket` **before** it navigates and returns the socket, once the page says the
feed is live. `PricesClient` derives from the UI suite's `BaseApiClient`.

```java
public final class TradingPage {
    private static final Pattern PRICES_SOCKET = Pattern.compile("/ws/prices$");

    private final Page page;
    private final Locator status;
    private final Locator acmePrice;
    private final Locator buyButton;
    private final Locator signOutButton;

    public TradingPage(Page page) {
        this.page = page;
        this.status = page.getByTestId("Ticker.Status").describe("Price feed status");
        this.acmePrice = page.getByTestId("Ticker.AcmePrice").describe("ACME price");
        this.buyButton = page.getByTestId("Trade.Buy").describe("Buy button");
        this.signOutButton = page.getByTestId("Nav.SignOut").describe("Sign-out button");
    }

    public WebSocket open() {
        WebSocket prices = page.waitForWebSocket(
                new Page.WaitForWebSocketOptions().setPredicate(socket -> PRICES_SOCKET.matcher(socket.url()).find()),
                () -> page.navigate("/trading"));
        assertThat(status).hasText("Live");
        return prices;
    }

    public void signOutAndWaitForClose(WebSocket prices) {
        signOutButton.click();
        page.waitForCondition(prices::isClosed);
    }

    public Locator acmePrice() {
        return acmePrice;
    }

    public Locator buyButton() {
        return buyButton;
    }
}
```

```java
public final class AlertsPage {
    private final Page page;
    private final Locator items;

    public AlertsPage(Page page) {
        this.page = page;
        this.items = page.getByTestId("Alerts.Item").describe("Alerts");
    }

    public void open() {
        page.navigate("/alerts");
    }

    public Locator items() {
        return items;
    }
}
```

`MockStreams` owns every stream route. `serveAlerts` registers the `204` route first and the one-time
event body second: routes run in reverse registration order, so the first request gets the events
(`setTimes(1)`) and every reconnect gets the `204` that stops `EventSource`.

```java
public final class MockStreams {
    private static final Pattern MARKET_STATUS_SOCKET = Pattern.compile("/ws/market-status$");
    private static final String ALERT_STREAM = "**/api/alerts/stream";
    private static final Gson GSON = new Gson();

    private final Page page;

    public MockStreams(Page page) {
        this.page = page;
    }

    public void haltTradingOnSubscribe(String symbol) {
        String halt = GSON.toJson(Map.of("type", "halt", "symbol", symbol));
        page.routeWebSocket(MARKET_STATUS_SOCKET, socket -> socket.onMessage(frame -> {
            if ("subscribe".equals(frame.text())) {
                socket.send(halt);
            }
        }));
    }

    public void serveAlerts(List<AlertEvent> alerts) {
        String body = alerts.stream()
                .map(alert -> "id: " + alert.id() + "\ndata: " + alert.text() + "\n\n")
                .collect(Collectors.joining());
        page.route(ALERT_STREAM, route -> route.fulfill(new Route.FulfillOptions().setStatus(HttpURLConnection.HTTP_NO_CONTENT)));
        page.route(ALERT_STREAM,
                route -> route.fulfill(new Route.FulfillOptions()
                        .setStatus(HttpURLConnection.HTTP_OK)
                        .setContentType("text/event-stream")
                        .setBody(body)),
                new Page.RouteOptions().setTimes(1));
    }

    public record AlertEvent(String id, String text) {
    }
}
```

- The `WebSocketRoute.onMessage` handler is a `Consumer<WebSocketFrame>`; `frame.text()` is the page's message
  (`frame.binary()` for a binary frame).
- `EventSource` stops on the routed `204` in Chromium and WebKit; Firefox has not been run.
- A route handler never sleeps: Java runs it on Playwright's dispatch loop, so a sleep there stalls every event.

## Disciplines & gotchas (apply to every real-time test)

- **Await a condition, never a sleep** — `AwaitFrame` / Awaitility `await().until(...)` /
  `waitForFrameReceived(predicate)`. No `Thread.sleep`-as-wait, no `page.waitForTimeout`.
- **Lifecycle:** `connect` throwing is the failed-handshake assertion; close in teardown and assert the server's close code
  where the contract specifies one.
- **Server emits N then closes:** `readUntilServerCloses()`, then assert the count and the close code.
- **Reconnection / backoff:** drop the server (or `ws.close()` the route) and assert the client reconnects with
  increasing intervals (STOMP session re-subscribe; SSE reconnects natively, honoring `retry:` and resending
  `Last-Event-ID` so the server resumes). OkHttp doesn't auto-reconnect a raw WS; if the SUT wraps reconnect
  logic, assert *that*.
- **Fragmentation / backpressure:** OkHttp's `onMessage(String)` delivers a *reassembled* logical message; still
  send a large message and assert it arrives whole.
- **Auth on the socket** — token in the **query string** (`?access_token=…`), via **subprotocol**
  (`builder.header("Sec-WebSocket-Protocol", token)`), or in the **first frame** after connect. Read the token
  from **env, lazily, never logged** (`qa-java:test-login-tokens`). A *browser* `EventSource` **cannot set
  headers** → query-param or cookie auth.
- **Heartbeat (ping/pong):** OkHttp's `pingInterval(...)` drives client pings; assert the app-level heartbeat /
  that a missed pong triggers the SUT's reconnect. STOMP heartbeats via `setDefaultHeartbeat`.
- **WS upgrade in integration tests** needs a **real port** — `@SpringBootTest(webEnvironment = RANDOM_PORT)`.

## Examples

**Auth via subprotocol (token on the handshake, read from env, never logged):**

```java
String token = Tokens.TEST_USER.getAccessToken();
probe.connect(baseWsUri() + "/ws/secure", request -> request.header("Sec-WebSocket-Protocol", token));
```

**A 4+-field frame payload comes from a builder (`qa-java:test-data-builder`):**

```java
ChatMessageDto payload = ChatMessages.standard().withText("hello").withRoom("general").build();
probe.send(payload);
```
