# Deep-dive details — `qa-java:test-login-tokens`

**Contents:**

- Templates

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## Templates

### Config — `support/auth/Auth0Config.java`

Every value is read when a method asks for it, so an unrelated test needs none of them. The tenant and the audience have no
default: a default would silently point a run at somebody's tenant. `realm()` defaults to Auth0's own default database
connection name. `AUTH0_ROPG_CLIENT_SECRET` is optional, because only a confidential ROPG application has one.

```java
package support.auth;

public final class Auth0Config {
    private Auth0Config() {
    }

    public static String domain() {
        return required("AUTH0_DOMAIN");
    }

    public static String audience() {
        return required("AUTH0_AUDIENCE");
    }

    public static String realm() {
        return orDefault("AUTH0_REALM", "Username-Password-Authentication");
    }

    public static String m2mClientId() {
        return required("AUTH0_M2M_CLIENT_ID");
    }

    public static String m2mClientSecret() {
        return required("AUTH0_M2M_CLIENT_SECRET");
    }

    public static String ropgClientId() {
        return required("AUTH0_ROPG_CLIENT_ID");
    }

    public static String ropgClientSecret() {
        return orDefault("AUTH0_ROPG_CLIENT_SECRET", "");
    }

    public static String deviceClientId() {
        return required("AUTH0_DEVICE_CLIENT_ID");
    }

    public static String testUsername() {
        return required("AUTH0_TEST_USERNAME");
    }

    public static String testPassword() {
        return required("AUTH0_TEST_PASSWORD");
    }

    private static String required(String name) {
        String value = System.getenv(name);
        if (value == null || value.isBlank()) {
            throw new IllegalStateException("Environment variable " + name + " is not set (Auth0 test-token config)");
        }
        return value;
    }

    private static String orDefault(String name, String fallback) {
        String value = System.getenv(name);
        return value == null || value.isBlank() ? fallback : value;
    }
}
```

### Cached token provider — `support/auth/CachedTokenProvider.java`

One provider per grant, caching the token for its `getExpiresIn()` and re-fetching 60 s early, so a token never
expires mid-test. **No sleep, no per-test fetch.** `synchronized` keeps TestNG's parallel classes from stampeding the token
endpoint.

```java
package support.auth;

import com.auth0.exception.Auth0Exception;
import com.auth0.json.auth.TokenHolder;

import java.time.Duration;
import java.time.Instant;

public abstract class CachedTokenProvider {
    private static final Duration SKEW = Duration.ofSeconds(60);

    private String token;
    private Instant expiresAt = Instant.EPOCH;

    protected abstract TokenHolder fetchToken() throws Auth0Exception;

    public synchronized String getAccessToken() throws Auth0Exception {
        if (Instant.now().isAfter(expiresAt.minus(SKEW))) {
            TokenHolder fetched = fetchToken();
            token = fetched.getAccessToken();
            expiresAt = Instant.now().plusSeconds(fetched.getExpiresIn());
        }
        return token;
    }
}
```

The M2M provider is the default for API-test suites; the ROPG provider mints a token **as** a specific test user
(test-only). The `login(...)` overload that takes a realm uses the `password-realm` grant. Each builds its `AuthAPI` inside
`fetchToken()`: as a field it would read the secrets when `Tokens` loads, and an M2M suite would then need the test user's
credentials too.

```java
package support.auth;

import com.auth0.client.auth.AuthAPI;
import com.auth0.exception.Auth0Exception;
import com.auth0.json.auth.TokenHolder;

public final class M2MTokenProvider extends CachedTokenProvider {
    @Override
    protected TokenHolder fetchToken() throws Auth0Exception {
        AuthAPI auth0 = AuthAPI.newBuilder(Auth0Config.domain(), Auth0Config.m2mClientId(), Auth0Config.m2mClientSecret()).build();
        return auth0.requestToken(Auth0Config.audience()).execute().getBody();
    }
}
```

```java
package support.auth;

import com.auth0.client.auth.AuthAPI;
import com.auth0.exception.Auth0Exception;
import com.auth0.json.auth.TokenHolder;

public final class TestUserTokenProvider extends CachedTokenProvider {
    @Override
    protected TokenHolder fetchToken() throws Auth0Exception {
        AuthAPI auth0 = AuthAPI.newBuilder(Auth0Config.domain(), Auth0Config.ropgClientId(), Auth0Config.ropgClientSecret()).build();
        return auth0.login(Auth0Config.testUsername(), Auth0Config.testPassword().toCharArray(), Auth0Config.realm())
                .setAudience(Auth0Config.audience())
                .setScope("openid profile email")
                .execute()
                .getBody();
    }
}
```

### Shared, suite-wide providers — `support/auth/Tokens.java`

One token per suite, **not per test**. Tests never construct a provider or call `AuthAPI` directly; the token is
cached inside the provider.

```java
package support.auth;

public final class Tokens {
    public static final M2MTokenProvider M2M = new M2MTokenProvider();
    public static final TestUserTokenProvider TEST_USER = new TestUserTokenProvider();

    private Tokens() {
    }
}
```

### Hand the token to an API client — `Authorization: Bearer`

The test class asks the provider for the token and gives it to the client's constructor; the suite's `BaseApiClient`
(`qa-java:api-client-writer`) sends it as the bearer header. Below, a customer (ROPG) owns the order and a service (M2M),
whose Auth0 grant holds the read scope only, must not change it. That is a named permission, which the route walk does not see.

```java
package com.example.apitests.tests;

import com.auth0.exception.Auth0Exception;
import com.example.apitests.clients.OrderClient;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;
import support.auth.Tokens;

@Feature("Orders")
public class OrderPermissionTest extends BaseApiTest {
    private OrderClient customerOrderClient;
    private OrderClient reportingServiceOrderClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() throws Auth0Exception {
        customerOrderClient = new OrderClient(Tokens.TEST_USER.getAccessToken());
        reportingServiceOrderClient = new OrderClient(Tokens.M2M.getAccessToken());
    }

    @Test(groups = {"orders", "critical"})
    public void Should_KeepTheOrder_When_AServiceMayOnlyReadOrders() {
        OrderDto order = customerOrderClient.create(new NewOrderDto(5), HttpStatus.SC_CREATED);
        cleanup.register("order " + order.id(), () -> customerOrderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));

        Response refusal = reportingServiceOrderClient.changeQuantity(order.id(), 9);

        OrderDto unchanged = reportingServiceOrderClient.getById(order.id(), HttpStatus.SC_OK);
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(refusal.statusCode(), HttpStatus.SC_FORBIDDEN, "status, with body " + refusal.asString());
        softly.assertEquals(unchanged.quantity(), 5, "quantity after the refusal");
        softly.assertAll();
    }
}
```

- Two identities are two clients. A test never switches the token of one.
- A class that can run for longer than the 60 s skew builds its clients in `@BeforeMethod`: the token is cached, so that costs
  nothing.
- `API_URL` is the API's address. `AUTH0_AUDIENCE` is an identifier that only looks like one: never call it.

### Signed-in browser state from a token (skip the login UI)

The UI suite's signed-in state follows J1's lifecycle (`qa/java/skills/ui-test-author/playwright/references/lifecycle.md`
§6): **one `@BeforeSuite` writes one state file per role**, and each signed-in class picks its role in
`contextOptions()`. This is the token variant of that `AuthSetup`: instead of driving the login form, it mints the
test user's token and writes it where the SPA reads it, at the `BASE_URL` origin.

`support/TokenAuthSetup.java`, in the `support` package beside `BaseTest`, listed in `testng.xml` as a `<class>`
next to the `<packages>` entry:

```java
package com.example.uitests.support;

import com.auth0.exception.Auth0Exception;
import com.example.uitests.pages.HomePage;
import com.microsoft.playwright.Browser;
import com.microsoft.playwright.BrowserContext;
import com.microsoft.playwright.Page;
import com.microsoft.playwright.Playwright;
import org.testng.annotations.BeforeSuite;
import support.auth.Tokens;

import java.nio.file.Path;
import java.util.List;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

public class TokenAuthSetup {
    public static final Path TEST_USER_STATE = Path.of("build", ".auth", "test-user.json");
    private static final String TOKEN_STORAGE_KEY = "auth.accessToken";

    @BeforeSuite(alwaysRun = true)
    public void signInOnce() throws Auth0Exception {
        saveSignedInState(Tokens.TEST_USER.getAccessToken(), TEST_USER_STATE);
    }

    private static void saveSignedInState(String token, Path file) {
        try (Playwright playwright = Playwright.create()) {
            playwright.selectors().setTestIdAttribute(BaseTest.TEST_ID_ATTRIBUTE);
            BrowserContext context = playwright.chromium().launch()
                    .newContext(new Browser.NewContextOptions().setBaseURL(BaseTest.requiredEnv("BASE_URL")));
            Page page = context.newPage();
            page.navigate("/");
            page.evaluate("([key, token]) => window.localStorage.setItem(key, token)", List.of(TOKEN_STORAGE_KEY, token));
            page.reload();
            assertThat(new HomePage(page).greeting()).isVisible();
            context.storageState(new BrowserContext.StorageStateOptions().setPath(file));
        }
    }
}
```

A signed-in class chooses the role in its `contextOptions()`; a signed-out class does not override it:

```java
@Override
protected Browser.NewContextOptions contextOptions() {
    return new Browser.NewContextOptions().setStorageStatePath(TokenAuthSetup.TEST_USER_STATE);
}
```

- `TOKEN_STORAGE_KEY` and the shape of its value are the app's; read them from the SPA's auth code.
- The page navigates to the **`BASE_URL` origin** first: `localStorage` is per origin, and a state file saved
  from another origin never reaches the app.
- The **greeting assertion after the reload** proves the app accepted the token before the state is saved;
  saving straight after `setItem` would save a state the app may reject.
- A second role is a second call of `saveSignedInState` (`build/.auth/admin.json` from an admin token). The files live under `build/`, so they are rewritten every run and never committed.
- **What storage state carries:** cookies and `localStorage`, and IndexedDB only when saved with
  `setIndexedDB(true)` on `StorageStateOptions` [1.51]. It never carries `sessionStorage`, and never an
  in-memory token cache (the default `auth0-spa-js` cache is in memory: configure the SPA's test build with
  `cacheLocation: 'localstorage'`, or seed through the login UI instead).
- The `try` sits in a private method, as in `AuthSetup`: the style check allows none in a hook.
- The `Playwright` is created and closed inside the one method, so the thread rule holds even though
  `@BeforeSuite` runs on its own thread (`lifecycle.md` §1).

### Device Authorization Flow — `support/auth/DeviceCodeProvider.java`

Niche: input-constrained clients. The Java SDK has no device helper, so use bare `HttpClient`. Start the flow,
surface the `verification_uri_complete` for approval, then **poll `/oauth/token` at the server-dictated
`interval`** — `authorization_pending` means keep waiting, `slow_down` means add 5 seconds to the interval (RFC
8628), anything else is a failure. Awaitility reads `interval` before every wait, so a slower interval counts from the next
poll on; the deadline is the device code's `expires_in`. The `client_id` is a Device-Code-enabled public application.

```java
package support.auth;

import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.PropertyNamingStrategies;
import com.fasterxml.jackson.databind.json.JsonMapper;

import java.io.IOException;
import java.net.URI;
import java.net.URLEncoder;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.Map;
import java.util.stream.Collectors;

import static org.awaitility.Awaitility.await;

public final class DeviceCodeProvider {
    private static final System.Logger LOG = System.getLogger(DeviceCodeProvider.class.getName());
    private static final Duration SLOW_DOWN_STEP = Duration.ofSeconds(5);
    private static final ObjectMapper MAPPER = JsonMapper.builder()
            .propertyNamingStrategy(PropertyNamingStrategies.SNAKE_CASE)
            .disable(DeserializationFeature.FAIL_ON_UNKNOWN_PROPERTIES)
            .build();

    private final HttpClient http = HttpClient.newHttpClient();
    private volatile Duration interval;

    public String getDeviceToken() throws IOException, InterruptedException {
        DeviceFlow flow = post("/oauth/device/code", DeviceFlow.class, Map.of(
                "client_id", Auth0Config.deviceClientId(),
                "scope", "openid profile email",
                "audience", Auth0Config.audience()));
        LOG.log(System.Logger.Level.INFO, "Approve the device login at {0}", flow.verificationUriComplete());
        interval = Duration.ofSeconds(flow.interval());

        TokenAnswer answer = await("approval of the device login")
                .atMost(Duration.ofSeconds(flow.expiresIn()))
                .pollDelay(interval)
                .pollInterval((pollCount, previous) -> interval)
                .until(() -> exchange(flow.deviceCode()), TokenAnswer::isFinal);
        if (answer.accessToken() == null) {
            throw new IllegalStateException("Device login failed: " + answer.error());
        }
        return answer.accessToken();
    }

    private TokenAnswer exchange(String deviceCode) throws IOException, InterruptedException {
        TokenAnswer answer = post("/oauth/token", TokenAnswer.class, Map.of(
                "grant_type", "urn:ietf:params:oauth:grant-type:device_code",
                "device_code", deviceCode,
                "client_id", Auth0Config.deviceClientId()));
        if ("slow_down".equals(answer.error())) {
            interval = interval.plus(SLOW_DOWN_STEP);
        }
        return answer;
    }

    private <T> T post(String path, Class<T> type, Map<String, String> form) throws IOException, InterruptedException {
        String body = form.entrySet().stream()
                .map(field -> field.getKey() + "=" + URLEncoder.encode(field.getValue(), StandardCharsets.UTF_8))
                .collect(Collectors.joining("&"));
        HttpRequest request = HttpRequest.newBuilder(URI.create("https://" + Auth0Config.domain() + path))
                .header("content-type", "application/x-www-form-urlencoded")
                .POST(HttpRequest.BodyPublishers.ofString(body))
                .build();
        return MAPPER.readValue(http.send(request, HttpResponse.BodyHandlers.ofString()).body(), type);
    }

    private record DeviceFlow(String deviceCode, String verificationUriComplete, long expiresIn, long interval) {
    }

    private record TokenAnswer(String accessToken, String error) {
        boolean isFinal() {
            return !"authorization_pending".equals(error) && !"slow_down".equals(error);
        }
    }
}
```
