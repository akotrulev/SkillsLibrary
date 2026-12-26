# QA — Email Testing against a Real Mailbox over IMAP (Java)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- IMAP surface (cheat-sheet — Jakarta Mail)
- Templates
- Rules
- Generation steps
- Cross-references

Scaffolds a thin, intent-revealing wrapper over Jakarta Mail (`Store` / `Folder` / `SearchTerm` over `imaps`) plus TestNG probes that **poll a real provider mailbox** (Gmail / Outlook / any IMAP server) for a specific message — by recipient alias + subject + received-date bound — walk the `MimeMultipart` for HTML / text body / attachments, extract links / OTP codes, and clean up by flagging the message `\Seen` / `\Deleted` rather than wiping an inbox.

This is the sibling for flows that must exercise the **genuine provider inbox** — real MX, real spam/routing, real provider quirks — not an SMTP sink or a test-SaaS server. Two consequences shape the whole skill:

- **There is no per-test unique-inbox trick** (no `{uuid}@{serverId}.mailosaur.net`) and **no `DELETE all` HTTP API** (no Mailpit wipe). Isolation comes from **Gmail `+tag` / dot aliases** — `youraccount+{uuid}@gmail.com` all land in the *one* real inbox — plus a **received-date lower bound** and a **server-side search by To + Subject**. Cleanup is per-message via IMAP flags (`Flags.Flag.SEEN` / `Flags.Flag.DELETED` + close-with-expunge), not a wipe.
- **No SDK "blocks until arrived" primitive exists.** The wait **is** a poll over the IMAP search, run by **Awaitility** against a deadline at a paced interval — **no `Thread.sleep`** anywhere, not even as the poll cadence (the same `waitFor` shape as the Mailpit reference). Real-provider delivery is slower, so the default budget is larger (~25s).

## When to use

- Signup / password-reset / magic-link / OTP flows that must hit a **real provider mailbox** over IMAP (genuine deliverability path, not a sink or SaaS capture)
- Teams already owning a dedicated test Gmail / Outlook / M365 account they want to drive from CI
- Selenium / Playwright-Java E2E tests that click an emailed link or type an emailed OTP read from the real inbox
- Integration tests asserting `From`, subject templates, HTML link targets, attachment shape on real delivery

## When NOT to use

- Self-hosted SMTP sink, zero external deps, fully offline CI → `qa/java/skills/email-testing`
- Hosted sandbox with per-test inboxes + a blocking SDK wait + SMS → `qa/java/skills/email-testing`
- SendGrid sandbox-mode (mail-send API, no delivery) → `qa/java/skills/email-testing`
- TS or .NET stacks → `qa/{typescript,dotnet}/skills/email-testing`
- Production deliverability / DKIM / SPF auditing — this polls a mailbox, it is not a relay verifier

## Inputs needed

Ask at most 2 questions; infer the rest from the test sources and existing support classes.

1. Scenario: signup welcome / OTP / password reset / magic link / arbitrary subject match?
2. Where do `IMAP_USER` (mailbox address) and `IMAP_PASSWORD` (Gmail **App Password**, or an OAuth2 XOAUTH2 token) come from in this environment? They are **secrets** — never commit them.

## IMAP surface (cheat-sheet — Jakarta Mail)

| Call | Purpose |
|---|---|
| `Session.getInstance(props)` | Build a session (`mail.store.protocol=imaps`) |
| `Store store = session.getStore("imaps"); store.connect(host, 993, user, appPassword)` | TLS IMAP connection (App Password) |
| `Folder inbox = store.getFolder("INBOX"); inbox.open(Folder.READ_WRITE)` | Open INBOX (read-write so flags/expunge work) |
| `new AndTerm(new RecipientStringTerm(TO, alias), new SubjectTerm(subject), new ReceivedDateTerm(GE, since))` | To + Subject + received-after term |
| `Message[] msgs = inbox.search(term)` | **Server-side** search |
| `message.getContent()` / `MimeMultipart` walk | HTML + text + attachments (`getDisposition()`) |
| `message.setFlag(Flags.Flag.SEEN, true)` | Mark processed (cleanup, not a wipe) |
| `message.setFlag(Flags.Flag.DELETED, true)` + `inbox.close(true)` | Per-message delete + expunge |
| `store.close()` | Close the session (always, in teardown) |

**`+tag` alias pattern:** Gmail (and many providers) route `youraccount+{anything}@gmail.com` and dotted variants to the *one* real inbox, but the `+tag` is preserved in the `To` header — so per test, send to `${base}+{uuid}` and search server-side by that exact recipient. Combined with a received-date lower bound, every test owns a unique slice of the shared inbox with no wipe.

## Templates

### Gradle additions

```kotlin
dependencies {
    testImplementation("org.eclipse.angus:angus-mail:2.0.5")
    testImplementation("org.awaitility:awaitility:4.4.1")
}
```

`angus-mail` is the Jakarta Mail 2.x implementation (`jakarta.mail.*`).

### Config — `support/email/ImapConfig.java`

Secrets come from the environment, validated once. Never inline the address or App Password. `IMAP_USER` is the
mailbox address (`flexinvest.qa@gmail.com`); `IMAP_PASSWORD` is a Gmail App Password or an XOAUTH2 token.

```java
package com.flexinvest.support.email;

import java.time.Duration;
import java.util.UUID;

public final class ImapConfig {

    private final String host;
    private final int port;
    private final String user;
    private final String password;
    private final Duration timeout;
    private final Duration pollInterval;

    private ImapConfig(String host, int port, String user, String password,
                       Duration timeout, Duration pollInterval) {
        this.host = host;
        this.port = port;
        this.user = user;
        this.password = password;
        this.timeout = timeout;
        this.pollInterval = pollInterval;
    }

    public static ImapConfig fromEnvironment() {
        long timeoutMs = envLong("IMAP_TIMEOUT_MS", 25_000L);
        long pollMs = envLong("IMAP_POLL_MS", 2_000L);
        return new ImapConfig(
            envOr("IMAP_HOST", "imap.gmail.com"),
            (int) envLong("IMAP_PORT", 993L),
            required("IMAP_USER"),
            required("IMAP_PASSWORD"),
            Duration.ofMillis(timeoutMs),
            Duration.ofMillis(pollMs));
    }

    private static String required(String name) {
        String v = System.getenv(name);
        if (v == null || v.isBlank()) {
            throw new IllegalStateException("Missing required env var " + name + " (IMAP secret).");
        }
        return v;
    }

    private static String envOr(String name, String fallback) {
        String v = System.getenv(name);
        return (v == null || v.isBlank()) ? fallback : v;
    }

    private static long envLong(String name, long fallback) {
        String v = System.getenv(name);
        return (v == null || v.isBlank()) ? fallback : Long.parseLong(v);
    }

    public String host()           { return host; }
    public int port()              { return port; }
    public String user()           { return user; }
    public String password()       { return password; }
    public Duration timeout()      { return timeout; }
    public Duration pollInterval() { return pollInterval; }

    /** Per-test `+tag` alias into the one real inbox → independent, searchable, no wipe. */
    public String aliasFor(String prefix) {
        int at = user.indexOf('@');
        return user.substring(0, at) + "+" + prefix + "-" + UUID.randomUUID() + user.substring(at);
    }
}
```

### Intent-revealing wrapper — `support/email/Mailbox.java`

Tests never drive `search` / `getContent` directly. They call `awaitSignupEmail` and `awaitEmail`. Connection lifecycle (connect once, poll INBOX, close on teardown) and cleanup live here — tests never leak an IMAP connection and never clean up inline.

- The INBOX is opened **read-write** so flag/expunge cleanup works.
- `awaitEmail` polls the server-side search with **Awaitility** until a message to `sentTo` with that subject arrives — or
  the budget runs out with a `ConditionTimeoutException` naming the recipient and subject. `getMessageCount()` before each
  search forces a NOOP, so newly delivered mail is visible to the open folder. `pollInSameThread()` keeps every call to the
  Jakarta Mail folder on the test's thread. The newest match wins.
- **The received-date bound is a day back, never "now".** IMAP's `SINCE` compares dates and ignores the time and the time
  zone, so a bound at the test's start misses its own mail when the server's date is still yesterday. The bound keeps the
  search small; the unique alias is what makes the match exact.
- Every address `awaitEmail` was asked for is remembered; `deleteReceived()` flags all mail sent to it `DELETED`, the
  messages no test read included, and the test base calls it from `@AfterMethod(alwaysRun = true)`. `close()` expunges the
  flagged messages — per message, never a whole-INBOX wipe.

```java
package com.flexinvest.support.email;

import jakarta.mail.Flags;
import jakarta.mail.Folder;
import jakarta.mail.Message;
import jakarta.mail.MessagingException;
import jakarta.mail.Session;
import jakarta.mail.Store;
import jakarta.mail.search.AndTerm;
import jakarta.mail.search.ComparisonTerm;
import jakarta.mail.search.ReceivedDateTerm;
import jakarta.mail.search.RecipientStringTerm;
import jakarta.mail.search.SearchTerm;
import jakarta.mail.search.SubjectTerm;

import java.time.Duration;
import java.time.Instant;
import java.util.Arrays;
import java.util.Date;
import java.util.HashSet;
import java.util.Optional;
import java.util.Properties;
import java.util.Set;

import static org.awaitility.Awaitility.await;

public final class Mailbox implements AutoCloseable {

    private static final Duration SEARCH_WINDOW = Duration.ofDays(1);

    private final ImapConfig config;
    private final Set<String> recipients = new HashSet<>();
    private Store store;
    private Folder inbox;

    public Mailbox(ImapConfig config) {
        this.config = config;
    }

    public void connect() throws Exception {
        Properties props = new Properties();
        props.put("mail.store.protocol", "imaps");
        Session session = Session.getInstance(props);
        store = session.getStore("imaps");
        store.connect(config.host(), config.port(), config.user(), config.password());
        inbox = store.getFolder("INBOX");
        inbox.open(Folder.READ_WRITE);
    }

    public Message awaitEmail(String sentTo, String subject) {
        recipients.add(sentTo);
        Date since = Date.from(Instant.now().minus(SEARCH_WINDOW));
        SearchTerm term = new AndTerm(new SearchTerm[] {
            new RecipientStringTerm(Message.RecipientType.TO, sentTo),
            new ReceivedDateTerm(ComparisonTerm.GE, since),
            new SubjectTerm(subject)});
        return await("IMAP message to '" + sentTo + "' with subject '" + subject + "'")
            .atMost(config.timeout())
            .pollInterval(config.pollInterval())
            .pollInSameThread()
            .until(() -> newest(term), Optional::isPresent)
            .orElseThrow();
    }

    public Message awaitSignupEmail(String sentTo) {
        return awaitEmail(sentTo, "Welcome");
    }

    public void deleteReceived() throws Exception {
        for (String recipient : recipients) {
            for (Message message : inbox.search(new RecipientStringTerm(Message.RecipientType.TO, recipient))) {
                message.setFlag(Flags.Flag.DELETED, true);
            }
        }
        recipients.clear();
    }

    private Optional<Message> newest(SearchTerm term) throws Exception {
        inbox.getMessageCount();
        return Arrays.stream(inbox.search(term)).reduce((older, newer) -> newer);
    }

    @Override
    public void close() throws MessagingException {
        if (inbox != null && inbox.isOpen()) inbox.close(true);
        if (store != null && store.isConnected()) store.close();
    }
}
```

A slower provider gets a larger `IMAP_TIMEOUT_MS` for the whole suite.

### Extractors — `support/email/EmailExtractors.java`

No provider-supplied codes here (that's a Mailosaur convenience) — extract structure with the same regexes as the Mailpit skill. `MimeMessageBodies` walks the `MimeMultipart` to pull HTML / text / attachments out of the real message.

```java
package com.flexinvest.support.email;

import jakarta.mail.Message;
import jakarta.mail.Part;
import jakarta.mail.internet.MimeMultipart;

import java.io.ByteArrayOutputStream;
import java.net.URI;
import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public final class EmailExtractors {

    private static final Pattern OTP = Pattern.compile("\\b(\\d{6})\\b");
    private static final Pattern URL = Pattern.compile("https?://[^\\s\"'<>]+", Pattern.CASE_INSENSITIVE);

    private EmailExtractors() {}

    public static String extractOtp(Message message) throws Exception {
        Matcher m = OTP.matcher(MimeBodies.text(message));
        if (!m.find()) throw new AssertionError("No 6-digit OTP found in '" + message.getSubject() + "'.");
        return m.group(1);
    }

    public static URI extractLink(Message message, String mustContain) throws Exception {
        Matcher m = URL.matcher(MimeBodies.html(message));
        while (m.find()) {
            if (m.group().toLowerCase().contains(mustContain.toLowerCase())) return URI.create(m.group());
        }
        throw new AssertionError("No link containing '" + mustContain + "' in '" + message.getSubject() + "'.");
    }

    /** Walks a (possibly multipart) message to its HTML / text bodies and attachment parts. */
    public static final class MimeBodies {

        public static String html(Message message) throws Exception {
            String html = firstByType(message, "text/html");
            return html != null ? html : firstByType(message, "text/plain");
        }

        public static String text(Message message) throws Exception {
            String text = firstByType(message, "text/plain");
            return text != null ? text : firstByType(message, "text/html");
        }

        public static List<Part> attachments(Message message) throws Exception {
            List<Part> parts = new ArrayList<>();
            collectAttachments(message, parts);
            return parts;
        }

        public static Part firstAttachment(Message message, String mimeType) throws Exception {
            for (Part part : attachments(message)) {
                if (part.isMimeType(mimeType)) {
                    return part;
                }
            }
            throw new AssertionError("No " + mimeType + " attachment in '" + message.getSubject() + "'.");
        }

        public static byte[] bytes(Part attachment) throws Exception {
            try (var in = attachment.getInputStream(); var out = new ByteArrayOutputStream()) {
                in.transferTo(out);
                return out.toByteArray();
            }
        }

        private static String firstByType(Part part, String mimeType) throws Exception {
            if (part.isMimeType(mimeType)) {
                return (String) part.getContent();
            }
            if (part.getContent() instanceof MimeMultipart multipart) {
                for (int i = 0; i < multipart.getCount(); i++) {
                    String found = firstByType(multipart.getBodyPart(i), mimeType);
                    if (found != null) return found;
                }
            }
            return null;
        }

        private static void collectAttachments(Part part, List<Part> out) throws Exception {
            if (Part.ATTACHMENT.equalsIgnoreCase(part.getDisposition())) {
                out.add(part);
            } else if (part.getContent() instanceof MimeMultipart multipart) {
                for (int i = 0; i < multipart.getCount(); i++) {
                    collectAttachments(multipart.getBodyPart(i), out);
                }
            }
        }

        private MimeBodies() {}
    }
}
```

### TestNG base — `support/ImapTestBase.java`

```java
package com.flexinvest.support;

import com.flexinvest.support.email.ImapConfig;
import com.flexinvest.support.email.Mailbox;
import org.testng.annotations.AfterClass;
import org.testng.annotations.AfterMethod;
import org.testng.annotations.BeforeClass;

public abstract class ImapTestBase {

    protected ImapConfig imapConfig;
    protected Mailbox mail;

    @BeforeClass(alwaysRun = true)
    public void connectMailbox() throws Exception {
        imapConfig = ImapConfig.fromEnvironment();
        mail = new Mailbox(imapConfig);
        mail.connect();
    }

    @AfterMethod(alwaysRun = true)
    public void deleteReceivedMail() throws Exception {
        mail.deleteReceived();
    }

    @AfterClass(alwaysRun = true)
    public void disconnectMailbox() throws Exception {
        mail.close();
    }
}
```

This base drives no browser. A Playwright-Java E2E test that reads the inbox extends J1's `BaseTest` instead and
holds a `Mailbox` field with the same three hooks.

### TestNG signup test

A link that merely contains `token=` proves nothing: `extractLink` already looked for that. The test opens it.

`accounts` is an `AccountClient`: the suite's client for the sign-up and reset endpoints of the deployed application,
written like the clients of `qa-java:test-shapes`: a call asserts the status it is given, and one without a status returns
the raw `Response`. `open` sends a link as it stands. No Spring context runs here, since the mail has to leave a real environment.

```java
public class SignupEmailIT extends ImapTestBase {

    private final AccountClient accounts = new AccountClient();

    @Test
    public void Should_SendAWorkingActivationLink_When_AUserSignsUp() throws Exception {
        String email = imapConfig.aliasFor("signup");
        accounts.signUp(new SignupRequest(email, "Str0ng!Passw0rd"), HttpStatus.SC_CREATED);

        Message message = mail.awaitSignupEmail(email);
        URI activationLink = EmailExtractors.extractLink(message, "/activate?token=");

        Response activated = accounts.open(activationLink);
        Assert.assertEquals(activated.statusCode(), HttpStatus.SC_OK, "status of the activation link");
    }
}
```

`ImapTestBase` deletes the mail to that alias after the test, whatever its outcome.

### TestNG OTP test

The user signs up first, so there is a password to reset. The setup waits for the welcome email too: one that arrives after
the teardown stays in the real inbox.

```java
@Test
public void Should_ResetThePassword_When_TheEmailedCodeIsEntered() throws Exception {
    String email = imapConfig.aliasFor("reset");
    accounts.signUp(new SignupRequest(email, "Str0ng!Passw0rd"), HttpStatus.SC_CREATED);
    mail.awaitSignupEmail(email);
    accounts.requestReset(new ResetRequest(email), HttpStatus.SC_ACCEPTED);

    Message message = mail.awaitEmail(email, "Reset code");
    String code = EmailExtractors.extractOtp(message);

    Response reset = accounts.confirmReset(new VerifyResetRequest(email, code, "Brand-N3w!"));
    Assert.assertEquals(reset.statusCode(), HttpStatus.SC_OK, "status of the reset with the emailed code");
}
```

### TestNG attachment test

A PDF starts with the bytes `%PDF`; the file name and the content type alone can lie. `invoices` is an `InvoiceClient`,
and `invoiceId` an invoice the test's setup created.

```java
@Test
public void Should_AttachTheInvoiceAsPdf_When_ItIsEmailed() throws Exception {
    String email = imapConfig.aliasFor("billing");
    invoices.email(invoiceId, new EmailToRequest(email), HttpStatus.SC_ACCEPTED);

    Message message = mail.awaitEmail(email, "Invoice");
    Part pdf = EmailExtractors.MimeBodies.firstAttachment(message, "application/pdf");

    byte[] content = EmailExtractors.MimeBodies.bytes(pdf);
    String signature = new String(content, 0, 4, StandardCharsets.US_ASCII);
    SoftAssert softly = new SoftAssert();
    softly.assertTrue(pdf.getFileName().startsWith("invoice-"), "attachment name: " + pdf.getFileName());
    softly.assertEquals(signature, "%PDF", "first bytes of the attachment");
    softly.assertAll();
}
```

## Rules

### Inbox isolation (no unique inbox, no wipe)
- **Per-test `+tag` alias** via `imapConfig.aliasFor()` — `base+{uuid}@domain` all land in the one real inbox but carry a unique recipient. Search by that exact recipient.
- **Always received-date-bound the search** (`ReceivedDateTerm(GE, since)`), a day back: IMAP compares dates without a time or time zone. The real inbox accumulates history, and an unbounded search reads all of it.
- Search **server-side by To + Subject + received-date** (`inbox.search(term)`). Never fetch-all-then-filter client-side.
- Cleanup is **per message** and lives in **teardown**: every message to an address the test waited for is flagged `DELETED` by `ImapTestBase`'s `@AfterMethod(alwaysRun = true)`, and `inbox.close(true)` expunges them. Never inline in the test, no Mailpit-style wipe and no Mailosaur-style throwaway inbox — never expunge the whole INBOX.

### Waiting (Awaitility over the IMAP search, never a sleep)
- The wait is `awaitEmail`: Awaitility polls the server-side search against a deadline and fails with a `ConditionTimeoutException` naming the recipient and subject. There is no `Thread.sleep` — not between send and assert, not as the poll cadence.
- `pollInSameThread()` — the Jakarta Mail folder is driven from the test's thread only.
- Touch `getMessageCount()` (a NOOP) before each search so the open folder sees newly delivered mail.
- Default budget ~25s (real delivery is slower than a sink), set by `IMAP_TIMEOUT_MS` for the suite.
- Pace the poll (`pollInterval`, ~2s) — Gmail throttles aggressive IMAP polling.

### Connection lifecycle
- Connect once per class (`@BeforeClass(alwaysRun = true)`); `close()` (store + folder) in `@AfterClass(alwaysRun = true)`. Never leak IMAP connections across tests.
- Open INBOX `Folder.READ_WRITE` so flag/expunge cleanup works.

### Body assertions
- Extract structure (links from the HTML part, OTP from the text part) and assert a **user-visible outcome** (the link opens, the reset succeeds). Don't substring-match the full HTML.
- Visual / template-shape checks → `qa/java/skills/visual-regression`.

### Attachments
- Validate content type **and** magic bytes for binaries. Read via `getInputStream()`.

### Secrets
- `IMAP_USER` + `IMAP_PASSWORD` are secrets. The password is a Gmail **App Password** (2FA required; "less secure app access" is gone) — the pragmatic CI choice. **OAuth2 XOAUTH2** (the session property `mail.imaps.auth.mechanisms=XOAUTH2`, with the access token as the password) is the more-secure option for long-lived setups. Read from env / secret store; never in code or committed `application-test.yml`. In CI pull them per `qa/cicd/java/skills/ci-pipelines`.

### What NOT to do
- No hardcoded mailbox address or App Password.
- No unbounded search — always `ReceivedDateTerm` + exact `RecipientStringTerm`.
- No `Thread.sleep` — Awaitility polls the search.
- No cleanup inside a test body — the base class's `@AfterMethod` deletes the mail to the test's alias.
- No whole-INBOX wipe/expunge — clean up per message only.
- No assertions on the entire HTML body string.
- No shared single alias across tests — one `+tag` per test.

## Generation steps

1. Read `src/test/java/.../support` for existing base classes and conventions.
2. Confirm `org.eclipse.angus:angus-mail` is on the test classpath and that `IMAP_USER` / `IMAP_PASSWORD` (App Password) are wired into the test env (not committed).
3. Generate:
   - `support/email/ImapConfig.java`
   - `support/email/Mailbox.java`
   - `support/email/EmailExtractors.java`
   - `support/ImapTestBase.java`
   - `{Flow}EmailIT.java` per scenario, plus the `build.gradle.kts` dependency.
4. Run `./gradlew test --tests "*EmailIT"` with the secrets present.

## Cross-references

- **`qa/java/skills/email-testing`**, **`qa/java/skills/email-testing`** — the other two email siblings. See the three-way pick table above: real provider (here) vs hosted SaaS vs self-hosted sink.
- **`qa/typescript/skills/email-testing`** (canonical, `imapflow`), **`qa/dotnet/skills/email-testing`** (MailKit) — sibling stacks; same wrapper shape, same poll-with-deadline wait.
- **`qa/cicd/java/skills/ci-pipelines`** — where these tests run in CI and where the `IMAP_PASSWORD` App Password secret is sourced (OIDC / encrypted secrets), never hardcoded.
- **`qa/java/skills/test-data-builder`** — generate per-test `+tag` aliases through a builder.
- **`qa/java/skills/db-testing/testcontainers`** — signup creates a DB row *and* sends an email; assert both.
