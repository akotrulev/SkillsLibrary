# QA — Email & SMS Testing with Mailosaur (Java)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- Mailosaur SDK surface (cheat-sheet)
- Templates
- Rules
- Generation steps
- Cross-references

Scaffolds a thin, intent-revealing wrapper over the official `com.mailosaur:mailosaur-java` SDK plus TestNG probes that **await** a specific message in a per-test `{uuid}@{serverId}.mailosaur.net` inbox, extract HTML / text body / links / OTP codes, download attachments, and verify SMS. Mailosaur is a **hosted** service: the SUT sends real email through its real provider to a Mailosaur inbox address, and `messages().get(...)` blocks until the message arrives or the timeout fires — that built-in wait is the sanctioned wait, so there is **no `Thread.sleep`** poll loop anywhere in this skill.

## When to use

- Signup / password-reset / magic-link / OTP / receipt flows that need an email assertion against a **real delivery path** (real SMTP/provider → real inbox), not just an SMTP sink
- Selenium / Playwright-Java E2E tests that click an emailed link or type an emailed OTP
- Integration tests asserting `From`, `subject` templates, HTML link targets, attachment shape
- **SMS / phone** one-time-passcode flows (same SDK, an SMS-enabled server)
- Teams that want zero local infra in CI — no container, just an API key + server ID secret

## When NOT to use

- Self-hosted SMTP sink, no cloud account, fully offline CI → `qa/java/skills/email-testing`
- Polling a real Gmail / Outlook mailbox over IMAP → `qa/java/skills/email-testing`
- SendGrid sandbox-mode (mail-send API, no delivery) → `qa/java/skills/email-testing`
- TS or .NET stacks → `qa/{typescript,dotnet}/skills/email-testing`
- Production deliverability / DKIM / SPF auditing — Mailosaur captures, it is not a relay verifier

## Inputs needed

Ask at most 2 questions; infer the rest from the test sources and existing support classes.

1. Scenario: signup welcome / OTP / password reset / magic link / SMS code / arbitrary subject match?
2. Where do the `MAILOSAUR_API_KEY` and `MAILOSAUR_SERVER_ID` come from in this environment (CI secret store, env)? They are **secrets** — never commit them.

## Mailosaur SDK surface (cheat-sheet)

| Call | Purpose |
|---|---|
| `new MailosaurClient(apiKey)` | Construct the client (inject the key; never hardcode) |
| `client.messages().get(params, criteria)` | **Await** the first message matching `criteria` — blocks until arrival or `params` timeout (ms, default 10 000), then throws. This is the wait. |
| `client.messages().list(params)` | Page recent messages (rarely needed — prefer `get`) |
| `client.messages().deleteAll(serverId)` | Empty the whole server inbox (use sparingly — see isolation rules) |
| `client.files().getAttachment(attachmentId)` | Download an attachment as `byte[]` |
| `new MessageSearchParams().withServer(id).withTimeout(ms)` | Server target + await budget |
| `new SearchCriteria().withSentTo(..).withSubject(..).withBody(..).withSentFrom(..)` | Match filters |
| `message.html().links()` | each `link.text()` / `link.href()` — Mailosaur-extracted hyperlinks |
| `message.html().codes()` / `message.text().codes()` | each `code.value()` — auto-detected OTP / verification codes |
| `message.html().body()` / `message.text().body()` | Raw bodies (extract structure; don't substring the whole thing) |
| `message.attachments()` | each `att.id()` / `att.fileName()` / `att.contentType()` / `att.length()` |

**Inbox-address pattern:** any address `{anything}@{serverId}.mailosaur.net` routes to your server. Per test, generate `{UUID.randomUUID()}@{serverId}.mailosaur.net` so every test owns a unique recipient and needs no shared-inbox cleanup.

## Templates

### Gradle additions

```kotlin
dependencies {
    testImplementation("com.mailosaur:mailosaur-java:9.2.0")
}
```

### Config — `support/email/MailosaurConfig.java`

Secrets come from the environment, validated once. Never inline the key or server ID.

```java
package com.flexinvest.support.email;

import java.time.Duration;
import java.util.UUID;

public final class MailosaurConfig {

    private final String apiKey;
    private final String serverId;
    private final Duration timeout;

    private MailosaurConfig(String apiKey, String serverId, Duration timeout) {
        this.apiKey = apiKey;
        this.serverId = serverId;
        this.timeout = timeout;
    }

    public static MailosaurConfig fromEnvironment() {
        long timeoutMs = System.getenv("MAILOSAUR_TIMEOUT_MS") != null
            ? Long.parseLong(System.getenv("MAILOSAUR_TIMEOUT_MS")) : 20_000L;
        return new MailosaurConfig(
            required("MAILOSAUR_API_KEY"),
            required("MAILOSAUR_SERVER_ID"),
            Duration.ofMillis(timeoutMs));
    }

    private static String required(String name) {
        String v = System.getenv(name);
        if (v == null || v.isBlank()) {
            throw new IllegalStateException("Missing required env var " + name + " (Mailosaur secret).");
        }
        return v;
    }

    public String apiKey()    { return apiKey; }
    public String serverId()  { return serverId; }
    public Duration timeout() { return timeout; }

    /** Read lazily: only an SMS test needs a number, and only an SMS-enabled server has one. */
    public static String phoneNumber() {
        return required("MAILOSAUR_PHONE_NUMBER");
    }

    /** Unique recipient per test → independent tests, no shared-inbox races. */
    public String newRecipient(String prefix) {
        return prefix + "-" + UUID.randomUUID() + "@" + serverId + ".mailosaur.net";
    }
}
```

### Intent-revealing wrapper — `support/email/Mailbox.java`

Tests never call `messages().get` directly. They call `awaitSignupEmail`, `extractVerificationLink`, `extractOtp`. The SDK's blocking `get` is the only wait. A phone number is shared by every SMS test, and the SDK looks back an hour by default, so `awaitSms` asks for the time to search from; a unique email recipient needs none.

```java
package com.flexinvest.support.email;

import com.mailosaur.MailosaurClient;
import com.mailosaur.models.Message;
import com.mailosaur.models.MessageSearchParams;
import com.mailosaur.models.SearchCriteria;

import java.time.Duration;
import java.time.Instant;

public final class Mailbox {

    private final MailosaurClient client;
    private final String serverId;
    private final Duration timeout;

    public Mailbox(MailosaurConfig config) {
        this.client = new MailosaurClient(config.apiKey());
        this.serverId = config.serverId();
        this.timeout = config.timeout();
    }

    /** Await an email by recipient and subject. Blocks until arrival or timeout. */
    public Message awaitEmail(String sentTo, String subject) throws Exception {
        return client.messages().get(search(), new SearchCriteria().withSentTo(sentTo).withSubject(subject));
    }

    public Message awaitSignupEmail(String sentTo) throws Exception {
        return awaitEmail(sentTo, "Welcome");
    }

    /** Await an SMS to a Mailosaur phone number (SMS-enabled server). Same primitive. */
    public Message awaitSms(String sentTo, Instant receivedAfter) throws Exception {
        return client.messages().get(
            search().withReceivedAfter(receivedAfter.toEpochMilli()), new SearchCriteria().withSentTo(sentTo));
    }

    public byte[] downloadAttachment(String attachmentId) throws Exception {
        return client.files().getAttachment(attachmentId);
    }

    /** Hard reset of the whole server inbox. Prefer unique recipients over this. */
    public void emptyServerInbox() throws Exception {
        client.messages().deleteAll(serverId);
    }

    private MessageSearchParams search() {
        return new MessageSearchParams().withServer(serverId).withTimeout((int) timeout.toMillis());
    }
}
```

### Extractors — `support/email/EmailExtractors.java`

Prefer Mailosaur's structured `links()` / `codes()` over hand-rolled regex.

```java
package com.flexinvest.support.email;

import com.mailosaur.models.Attachment;
import com.mailosaur.models.Link;
import com.mailosaur.models.Message;

import java.net.URI;

public final class EmailExtractors {

    private EmailExtractors() {}

    public static String extractOtp(Message message) {
        if (message.html() != null && message.html().codes() != null && !message.html().codes().isEmpty()) {
            return message.html().codes().get(0).value();
        }
        if (message.text() != null && message.text().codes() != null && !message.text().codes().isEmpty()) {
            return message.text().codes().get(0).value();
        }
        throw new AssertionError("No verification code found in '" + message.subject() + "'.");
    }

    public static URI extractLink(Message message, String mustContain) {
        if (message.html() != null && message.html().links() != null) {
            for (Link link : message.html().links()) {
                if (link.href() != null && link.href().toLowerCase().contains(mustContain.toLowerCase())) {
                    return URI.create(link.href());
                }
            }
        }
        throw new AssertionError("No link containing '" + mustContain + "' in '" + message.subject() + "'.");
    }

    public static Attachment extractAttachment(Message message, String contentType) {
        return message.attachments().stream()
            .filter(attachment -> contentType.equals(attachment.contentType()))
            .findFirst()
            .orElseThrow(() -> new AssertionError("No " + contentType + " attachment in '" + message.subject() + "'."));
    }
}
```

### TestNG base — `support/MailosaurTestBase.java`

```java
package com.flexinvest.support;

import com.flexinvest.support.email.Mailbox;
import com.flexinvest.support.email.MailosaurConfig;
import org.testng.annotations.BeforeClass;

public abstract class MailosaurTestBase {

    protected MailosaurConfig mailConfig;
    protected Mailbox mail;

    @BeforeClass(alwaysRun = true)
    public void initMailosaur() {
        mailConfig = MailosaurConfig.fromEnvironment();
        mail = new Mailbox(mailConfig);
    }
}
```

### TestNG signup test

A link that merely contains `token=` proves nothing: `extractLink` already looked for that. The test opens it.

`accounts` is an `AccountClient`: the suite's client for the sign-up and reset endpoints of the deployed application,
written like the clients of `qa-java:test-shapes`: a call asserts the status it is given, and one without a status returns
the raw `Response`. `open` sends a link as it stands. No Spring context runs here, since the mail has to leave a real environment.

```java
public class SignupEmailIT extends MailosaurTestBase {

    private final AccountClient accounts = new AccountClient();

    @Test
    public void Should_SendAWorkingActivationLink_When_AUserSignsUp() throws Exception {
        String email = mailConfig.newRecipient("signup");
        accounts.signUp(new SignupRequest(email, "Str0ng!Passw0rd"), HttpStatus.SC_CREATED);

        Message message = mail.awaitSignupEmail(email);
        URI activationLink = EmailExtractors.extractLink(message, "/activate?token=");

        Response activated = accounts.open(activationLink);
        Assert.assertEquals(activated.statusCode(), HttpStatus.SC_OK, "status of the activation link");
    }
}
```

### TestNG OTP / SMS tests

Entering the code is the proof: that it has six digits says nothing about whether it works. The user signs up first, so
there is a password to reset. Mailosaur provisions a
dedicated test phone number on an SMS-enabled server.

```java
@Test
public void Should_ResetThePassword_When_TheEmailedCodeIsEntered() throws Exception {
    String email = mailConfig.newRecipient("reset");
    accounts.signUp(new SignupRequest(email, "Str0ng!Passw0rd"), HttpStatus.SC_CREATED);
    accounts.requestReset(new ResetRequest(email), HttpStatus.SC_ACCEPTED);

    Message message = mail.awaitEmail(email, "Reset code");
    String code = EmailExtractors.extractOtp(message);

    Response reset = accounts.confirmReset(new VerifyResetRequest(email, code, "Brand-N3w!"));
    Assert.assertEquals(reset.statusCode(), HttpStatus.SC_OK, "status of the reset with the emailed code");
}

@Test
public void Should_VerifyThePhone_When_TheTextedCodeIsEntered() throws Exception {
    String phoneNumber = MailosaurConfig.phoneNumber();
    Instant since = Instant.now();
    accounts.requestPhoneCode(new PhoneRequest(phoneNumber), HttpStatus.SC_ACCEPTED);

    Message sms = mail.awaitSms(phoneNumber, since);
    String code = EmailExtractors.extractOtp(sms);

    Response confirmed = accounts.confirmPhone(new VerifyPhoneRequest(phoneNumber, code));
    Assert.assertEquals(confirmed.statusCode(), HttpStatus.SC_OK, "status of the confirmation with the texted code");
}
```

### TestNG attachment test

A PDF starts with the bytes `%PDF`; the file name and the content type alone can lie. `invoices` is an `InvoiceClient`,
and `invoiceId` an invoice the test's setup created.

```java
@Test
public void Should_AttachTheInvoiceAsPdf_When_ItIsEmailed() throws Exception {
    String email = mailConfig.newRecipient("billing");
    invoices.email(invoiceId, new EmailToRequest(email), HttpStatus.SC_ACCEPTED);

    Message message = mail.awaitEmail(email, "Invoice");
    Attachment pdf = EmailExtractors.extractAttachment(message, "application/pdf");

    byte[] content = mail.downloadAttachment(pdf.id());
    String signature = new String(content, 0, 4, StandardCharsets.US_ASCII);
    SoftAssert softly = new SoftAssert();
    softly.assertTrue(pdf.fileName().startsWith("invoice-"), "attachment name: " + pdf.fileName());
    softly.assertEquals(signature, "%PDF", "first bytes of the attachment");
    softly.assertAll();
}
```

## Rules

### Inbox isolation
- **Unique recipient per test**: `{uuid}@{serverId}.mailosaur.net` via `mailConfig.newRecipient()`. Tests stay independent and parallel-safe with no shared cleanup.
- Prefer unique recipients over `messages().deleteAll(serverId)` — `deleteAll` wipes the **whole** server and will race a parallel suite.
- Search by `withSentTo` (+ `withSubject`), never "the latest message in the server".

### Waiting
- **The wait is `messages().get(params.withTimeout(ms), criteria)`** — it blocks until a match arrives, then throws on timeout. Never `Thread.sleep` around it.
- Set the timeout to a real SLA (default 20s here, `MAILOSAUR_TIMEOUT_MS` for the suite).

### Body assertions
- Assert on Mailosaur's **structured** output: `html().links()`/`href()`, `html().codes()`/`value()`. Don't substring-match the full `html().body()`.
- Assert a **user-visible outcome** of the link/OTP, not the raw string shape.
- Visual / template-shape checks → `qa/java/skills/visual-regression`.

### Attachments
- Validate content type **and** magic bytes for binaries. Check `length()` before downloading large files.

### Secrets
- `MAILOSAUR_API_KEY` + `MAILOSAUR_SERVER_ID` are secrets. Read from env / secret store; never in code or committed `application-test.yml`. In CI pull them per `qa/cicd/java/skills/ci-pipelines` (OIDC / encrypted secrets).

### What NOT to do
- No hardcoded API key or server ID.
- No `Thread.sleep` around `get` — its timeout is the wait.
- No `deleteAll` as a substitute for unique recipients in parallel suites.
- No assertions on the entire HTML body string.
- No `list` + client-side filtering when `get` with criteria does it server-side.

## Generation steps

1. Read `src/test/java/.../support` for existing base classes and conventions.
2. Confirm `com.mailosaur:mailosaur-java` is on the test classpath and that `MAILOSAUR_API_KEY` / `MAILOSAUR_SERVER_ID` are wired into the test env (not committed).
3. Generate:
   - `support/email/MailosaurConfig.java`
   - `support/email/Mailbox.java`
   - `support/email/EmailExtractors.java`
   - `support/MailosaurTestBase.java`
   - `{Flow}EmailIT.java` per scenario, plus the `build.gradle.kts` dependency.
4. Run `./gradlew test --tests "*EmailIT"` with the secrets present.

## Cross-references

- **`qa/java/skills/email-testing`** — the self-hosted SMTP-sink sibling. Pick Mailpit for offline CI and zero external deps; pick Mailosaur (here) for real-delivery and SMS. See the comparison table above.
- **`qa/typescript/skills/email-testing`** (canonical), **`qa/dotnet/skills/email-testing`** — sibling stacks; same wrapper shape, same `messages().get` wait.
- **`qa/cicd/java/skills/ci-pipelines`** — where these tests run in CI and where the `MAILOSAUR_API_KEY` / `MAILOSAUR_SERVER_ID` secrets are sourced (OIDC / encrypted secrets), never hardcoded.
- **`qa/java/skills/test-data-builder`** — generate unique per-test recipients through a builder.
- **`qa/java/skills/db-testing/testcontainers`** — signup creates a DB row *and* sends an email; assert both.
