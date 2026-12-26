# Deep-dive details — `qa-java:failure-injection-testing`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## The fault injector — `support/chaos/ChaosProxy.java`

One fault injector owns the proxy handle and exposes **intent-named** fault operations and a **heal** for the lifecycle, so
tests read `CHAOS.injectLatency(...)`, `CHAOS.cutConnection()`, `CHAOS.heal()` — never raw
`proxy.toxics().timeout(...)` scattered across `@Test` methods.

```java
package support.chaos;

import eu.rekawek.toxiproxy.Proxy;
import eu.rekawek.toxiproxy.ToxiproxyClient;
import eu.rekawek.toxiproxy.model.ToxicDirection;
import org.testcontainers.toxiproxy.ToxiproxyContainer;

import java.io.IOException;
import java.io.UncheckedIOException;

public final class ChaosProxy {
    private static final int LISTEN_PORT = 8666;

    private final ToxiproxyClient client;
    private final Proxy proxy;
    private final String host;
    private final int port;

    private ChaosProxy(ToxiproxyClient client, Proxy proxy, String host, int port) {
        this.client = client;
        this.proxy = proxy;
        this.host = host;
        this.port = port;
    }

    public static ChaosProxy inFrontOf(String upstream, ToxiproxyContainer toxiproxy) {
        ToxiproxyClient client = new ToxiproxyClient(toxiproxy.getHost(), toxiproxy.getControlPort());
        try {
            Proxy proxy = client.createProxy(upstream, "0.0.0.0:" + LISTEN_PORT, upstream);
            return new ChaosProxy(client, proxy, toxiproxy.getHost(), toxiproxy.getMappedPort(LISTEN_PORT));
        } catch (IOException e) {
            throw new UncheckedIOException("No proxy in front of " + upstream, e);
        }
    }

    public String host() {
        return host;
    }

    public int port() {
        return port;
    }

    public void injectLatency(long millis) throws IOException {
        proxy.toxics().latency("latency", ToxicDirection.DOWNSTREAM, millis);
    }

    public void hang() throws IOException {
        proxy.toxics().timeout("hang", ToxicDirection.UPSTREAM, 0);
    }

    public void cutConnection() throws IOException {
        cutConnections(1.0f);
    }

    public void cutConnections(float toxicity) throws IOException {
        proxy.toxics().resetPeer("reset", ToxicDirection.DOWNSTREAM, 0).setToxicity(toxicity);
    }

    public void throttle(long kilobytesPerSecond) throws IOException {
        proxy.toxics().bandwidth("bandwidth", ToxicDirection.DOWNSTREAM, kilobytesPerSecond);
    }

    public void truncateAfter(long bytes) throws IOException {
        proxy.toxics().limitData("limit", ToxicDirection.DOWNSTREAM, bytes);
    }

    public void heal() throws IOException {
        client.reset();
    }
}
```

| Method | What the app sees |
|---|---|
| `injectLatency` | every answer arrives late: the dependency is slow. `setJitter` on the returned toxic varies it |
| `hang` | the request disappears and the connection stays open. With a timeout above 0 Toxiproxy closes it after that many milliseconds |
| `cutConnection` | the connection is reset, the fault that exercises retries and the breaker |
| `cutConnections` | the same for a share of the connections: `0.7f` resets about seven in ten |
| `throttle` | the dependency is starved of bandwidth (server side: not device-network conditioning) |
| `truncateAfter` | the answer stops after that many bytes: a partial answer the app must not save |
| `heal` | every toxic is gone (`POST /reset`, which also re-enables a disabled proxy) |

## The mechanism — proxy BETWEEN app and dependency (idea #2)

Stand the dependency and Toxiproxy up on a **shared Docker `Network`** and create a proxy whose **upstream** is the
dependency (its network alias and internal port) and whose **listen** side is what the app connects to. Then **point the
app at the proxy's mapped port**, never at the dependency's own.

```java
package support.chaos;

import org.testcontainers.containers.Network;
import org.testcontainers.lifecycle.Startables;
import org.testcontainers.postgresql.PostgreSQLContainer;
import org.testcontainers.toxiproxy.ToxiproxyContainer;
import org.testng.annotations.AfterMethod;

import java.io.IOException;

public abstract class BaseChaosTest {
    private static final Network NETWORK = Network.newNetwork();
    private static final PostgreSQLContainer DATABASE = new PostgreSQLContainer("postgres:17-alpine")
            .withNetwork(NETWORK)
            .withNetworkAliases("db");
    private static final ToxiproxyContainer TOXIPROXY = new ToxiproxyContainer("ghcr.io/shopify/toxiproxy:2.12.0")
            .withNetwork(NETWORK);
    protected static final ChaosProxy CHAOS = startInfrastructure();

    @AfterMethod(alwaysRun = true)
    public void healConnection() throws IOException {
        CHAOS.heal();
    }

    protected static String proxiedJdbcUrl() {
        return "jdbc:postgresql://" + CHAOS.host() + ":" + CHAOS.port() + "/" + DATABASE.getDatabaseName()
                + "?user=" + DATABASE.getUsername() + "&password=" + DATABASE.getPassword()
                + "&sslmode=disable&gssEncMode=disable";
    }

    private static ChaosProxy startInfrastructure() {
        Startables.deepStart(DATABASE, TOXIPROXY).join();
        return ChaosProxy.inFrontOf("db:5432", TOXIPROXY);
    }
}
```

- The app under test is configured with `proxiedJdbcUrl()` (for another dependency: the base URL or bootstrap server
  at `CHAOS.host():CHAOS.port()`). That redirection *is* the chaos setup.
- One attempt of the app is one connection. With `sslmode=prefer`, the driver's default, a failed connection is tried a second
  time without TLS, which hides a fault from the retry policy and changes the odds of `toxicity`.
- The module opens ports 8666 to 8697 for proxies. A second dependency gets its own proxy on the next one.
- The containers are `static final`, shared by every class, and nothing stops them: Ryuk removes them when the JVM ends. The
  toxics are one shared state, so chaos classes do not run in parallel.
- An application that runs in its own container joins `NETWORK` and connects to Toxiproxy's network alias on port 8666.

## Retry count — assert exactly the contracted attempts

resilience4j's `maxAttempts` counts the **first call too**: 4 means three retries, where Polly's `MaxRetryAttempts` of 3 means
the same. The number comes from what the app reports (here its receipt), or from the `Retry` metrics.

```java
@Test(groups = {"resilience", "critical"})
public void Should_QueueTheOrderAfterThreeRetries_When_ConnectionsAreReset() throws Exception {
    CHAOS.cutConnection();

    OrderReceipt receipt = orderService.place("sku-1");

    Assert.assertEquals(receipt, new OrderReceipt(OrderStatus.QUEUED, 4), "receipt after every attempt was reset");
}
```

## Probabilistic faults — `toxicity` for flappy dependencies

Toxiproxy throws the dice once per connection, so "every order is confirmed" is a flaky assertion at any toxicity. Assert
what must hold **whichever** connections fail. At 70% and four attempts about one order in four fails every attempt, so a
batch of 20 exercises both the retries and the queue:

```java
@Test(groups = {"resilience", "critical"})
public void Should_StoreEveryOrderOnce_When_TheConnectionFlaps() throws Exception {
    CHAOS.cutConnections(0.7f);
    orderFlow.placeMany("sku-flappy", 20);
    CHAOS.heal();

    orderService.storeQueuedOrders();

    Assert.assertEquals(orderService.countStored("sku-flappy"), 20, "stored orders after 20 were placed");
}
```

> A pooled connection keeps its throw for many calls, so this app opens one per attempt; `proxiedJdbcUrl()` turns off the
> driver's own second connection.

## Partial / garbled response — `slicer` / `limitData` (don't persist corruption)

The supplier's price list is longer than the limit, and the limit is above what the connection handshake needs: cut below
the handshake and the test proves a failed connection, not a truncated answer.

```java
@Test(groups = {"resilience", "critical"})
public void Should_KeepTheSavedPrices_When_TheNewListIsCutShort() throws Exception {
    priceImport.run();
    supplier.changeEveryPrice(new BigDecimal("9.99"));
    CHAOS.truncateAfter(20_000);

    ImportResult result = priceImport.run();

    SoftAssert softly = new SoftAssert();
    softly.assertEquals(result, ImportResult.FAILED, "import of a list that was cut short");
    softly.assertEquals(priceImport.lowestSavedPrice(), new BigDecimal("5.00"), "lowest saved price");
    softly.assertEquals(priceImport.highestSavedPrice(), new BigDecimal("5.00"), "highest saved price");
    softly.assertAll();
}
```
