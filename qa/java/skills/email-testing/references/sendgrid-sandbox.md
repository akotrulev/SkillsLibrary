# QA — Validate Outbound Mail via SendGrid Sandbox Mode (Java)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- SendGrid SDK surface (cheat-sheet — com.sendgrid:sendgrid-java)
- Templates
- Rules
- Generation steps
- Cross-references

Scaffolds TestNG checks for a SUT that sends through the official `com.sendgrid:sendgrid-java` SDK. They **validate
the SUT's send request without delivering any email**. With a `MailSettings` whose `Setting sandboxMode.setEnable(true)`, SendGrid runs its real validator over the form, type, and shape of the request — template IDs, personalizations, dynamic template data, `from` / `reply-to`, categories — accepts a valid one with **`200`** (note: not the `202` a real send returns), and **delivers nothing**. A malformed request surfaces as a **`4xx` with an error body**.

This is the **"no inbox at all"** sibling. The other three email skills all assert on a *captured / delivered* message; **this one never produces a received message** — there is no SMTP sink, no IMAP poll, no `messages().get`. Two consequences shape the whole skill:

- **There is no wait — at all.** No poll loop, no `waitFor`, no `Thread.sleep`. A send under sandbox mode is a single request/response: you call `sg.api(request)` and assert on `response.getStatusCode()`. There is nothing to arrive, so there is nothing to wait for.
- **The strongest check needs no network and no secret.** Because the request is built locally before it goes anywhere, the deterministic assertion is on the **constructed `Mail` itself** — recipient, `templateId`, dynamic template data, categories, `from` / `reply-to`. That test runs offline, in milliseconds, with no `SENDGRID_API_KEY`. The sandbox round-trip then adds one thing the local check can't: confirmation that SendGrid's **real** validator accepts the payload (catching template-ID typos, malformed personalizations, bad dynamic-data shape) — without sending an email or needing a mailbox.

## When to use

- Asserting the SUT builds a **well-formed** transactional send: correct template ID, dynamic data, recipients, `from` / `reply-to`, categories
- Catching template-ID typos and malformed personalizations / dynamic-data shape against SendGrid's **real** validator, in CI, without delivering mail or owning a mailbox
- Unit/integration-testing the mail-notification layer (a `Notifier`) in isolation — inject a mock `SendGrid` to assert the exact request offline, or flip sandbox on for the live validate round-trip
- Fast, deterministic CI where standing up an inbox (IMAP / Mailosaur / Mailpit) is overkill because you only need "is our send request valid and accepted?"

## When NOT to use

- You must assert on a **delivered / received** message (body rendered, link clickable, OTP extracted, attachment present) — sandbox mode delivers **nothing**:
  - Real provider mailbox over IMAP → `qa/java/skills/email-testing`
  - Hosted SaaS inbox + SMS → `qa/java/skills/email-testing`
  - Self-hosted SMTP sink, offline CI → `qa/java/skills/email-testing`
- The SUT doesn't send through SendGrid's Mail Send API (uses raw SMTP, SES, etc.) → use one of the inbox siblings
- Production deliverability / DKIM / SPF / template-render auditing — sandbox proves the **request** is valid, **not** that a human-readable email rendered or was delivered
- TS or .NET stacks → `qa/{typescript,dotnet}/skills/email-testing`

## Inputs needed

Ask at most 2 questions; infer the rest from the test sources and existing support classes.

1. Scenario: welcome / password-reset / arbitrary transactional template — and which dynamic-data keys does it carry?
2. Where does `SENDGRID_API_KEY` come from in this environment (CI secret store)? It is the **one** secret and is needed **only** for the live sandbox round-trip — the payload check needs no key. Never commit it.

## SendGrid SDK surface (cheat-sheet — `com.sendgrid:sendgrid-java`)

| Call | Purpose |
|---|---|
| `new SendGrid(apiKey)` | The client; inject it (constructor injection) and mock it in unit tests — never hardcode the key |
| `new Mail()` | The message; `setFrom`, `setReplyTo`, `setTemplateId`, `addPersonalization`, `addCategory`, `setMailSettings` |
| `mail.setTemplateId("d-...")` | Dynamic template ID |
| `new Personalization()` + `p.addTo(new Email(to))` + `p.addDynamicTemplateData(key, value)` | Recipient + dynamic data block |
| `MailSettings ms = new MailSettings(); Setting s = new Setting(); s.setEnable(true); ms.setSandboxMode(s); mail.setMailSettings(ms);` | **Sandbox**: full validation, no delivery → `200` (real send → `202`) |
| `Request req = new Request(); req.setMethod(Method.POST); req.setEndpoint("mail/send"); req.setBody(mail.build());` | Build the API request from the `Mail` |
| `Response response = sg.api(req)` | Send → `Response`. Under sandbox: validates, delivers nothing |
| `response.getStatusCode()` | `200` under sandbox; `202` for a real accepted send; `4xx` on a malformed request |

**Key point:** sandbox mode lives on the **message** (`mail.setMailSettings(...)`), not the client. Keep the message *builders* pure (no key, no client, no sandbox flag) so they serve production too; let the `Notifier` decide whether to flip sandbox on — that way tests assert on the pure `Mail` offline and never build `MailSettings` themselves.

## Templates

`SendGridOptions`, `Messages` and `Notifier` are the **system under test**: production code, shown for the seams the tests
need. Test the project's own classes, whatever their names. Never write a copy of them in the test project: a test on a
copy proves the copy. Where production has no such seam, say so in the report.

### Gradle additions

`com.sendgrid:sendgrid-java` (4.10.3 here) is a dependency of the application, so the tests already have it.

```kotlin
dependencies {
    testImplementation("org.mockito:mockito-core:5.25.0")
}
```

### System under test: pure message builders — `Messages`

No client, no key, no sandbox flag — just the `Mail` that is sent. This is what the deterministic, offline, no-secret test asserts on via the `Mail` getters.

```java
package com.flexinvest.email;

public record SendGridOptions(String from, String replyTo, String welcomeTemplateId, String passwordResetTemplateId) {
}
```

```java
package com.flexinvest.email;

import com.sendgrid.helpers.mail.Mail;
import com.sendgrid.helpers.mail.objects.Email;
import com.sendgrid.helpers.mail.objects.Personalization;

public final class Messages {

    private Messages() {}

    public static Mail welcome(SendGridOptions options, String to, String firstName, String activationUrl) {
        Personalization personalization = new Personalization();
        personalization.addTo(new Email(to));
        personalization.addDynamicTemplateData("first_name", firstName);
        personalization.addDynamicTemplateData("activation_url", activationUrl);
        return message(options, options.welcomeTemplateId(), personalization, "welcome");
    }

    public static Mail passwordReset(SendGridOptions options, String to, String otp) {
        Personalization personalization = new Personalization();
        personalization.addTo(new Email(to));
        personalization.addDynamicTemplateData("otp", otp);
        return message(options, options.passwordResetTemplateId(), personalization, "password-reset");
    }

    private static Mail message(
            SendGridOptions options, String templateId, Personalization personalization, String category) {
        Mail mail = new Mail();
        mail.setFrom(new Email(options.from()));
        mail.setReplyTo(new Email(options.replyTo()));
        mail.setTemplateId(templateId);
        mail.addPersonalization(personalization);
        mail.addCategory(category);
        mail.addCategory("transactional");
        return mail;
    }
}
```

### System under test: the sender — `Notifier`

Tests call `sendWelcome` / `sendPasswordReset`, never `sg.api` or `MailSettings`. The `Notifier` injects the `SendGrid` client (constructor injection — pass a mock in unit tests) and owns the sandbox decision, applied at send time so the pure builders stay usable without it.

```java
package com.flexinvest.email;

import com.sendgrid.Method;
import com.sendgrid.Request;
import com.sendgrid.Response;
import com.sendgrid.SendGrid;
import com.sendgrid.helpers.mail.Mail;
import com.sendgrid.helpers.mail.objects.MailSettings;
import com.sendgrid.helpers.mail.objects.Setting;

import java.io.IOException;

public final class Notifier {

    private final SendGrid client;
    private final SendGridOptions options;
    private final boolean sandbox;

    public Notifier(SendGrid client, SendGridOptions options, boolean sandbox) {
        this.client = client;
        this.options = options;
        this.sandbox = sandbox;
    }

    public Response sendWelcome(String to, String firstName, String activationUrl) throws IOException {
        return send(Messages.welcome(options, to, firstName, activationUrl));
    }

    public Response sendPasswordReset(String to, String otp) throws IOException {
        return send(Messages.passwordReset(options, to, otp));
    }

    private Response send(Mail mail) throws IOException {
        if (sandbox) {
            mail.setMailSettings(sandboxSettings());
        }
        Request request = new Request();
        request.setMethod(Method.POST);
        request.setEndpoint("mail/send");
        request.setBody(mail.build());
        return client.api(request);
    }

    private static MailSettings sandboxSettings() {
        Setting on = new Setting();
        on.setEnable(true);
        MailSettings settings = new MailSettings();
        settings.setSandboxMode(on);
        return settings;
    }
}
```

### Test entry point — `support/email/SandboxNotifierFactory.java`

A real client in sandbox mode, for the live check only. The API key is the one secret, read when a live send happens and not before. The template IDs are required too: the live check exists to catch a wrong one, so it has to read the deployed values.

```java
package com.flexinvest.support.email;

import com.flexinvest.email.Notifier;
import com.flexinvest.email.SendGridOptions;
import com.sendgrid.SendGrid;

public final class SandboxNotifierFactory {

    private SandboxNotifierFactory() {}

    public static Notifier create() {
        SendGridOptions options = new SendGridOptions(
            required("SENDGRID_FROM"),
            required("SENDGRID_REPLY_TO"),
            required("SENDGRID_TEMPLATE_WELCOME"),
            required("SENDGRID_TEMPLATE_RESET"));
        return new Notifier(new SendGrid(required("SENDGRID_API_KEY")), options, true);
    }

    private static String required(String name) {
        String value = System.getenv(name);
        if (value == null || value.isBlank()) {
            throw new IllegalStateException("Missing required env var " + name + " (SendGrid live check).");
        }
        return value;
    }
}
```

### TestNG — deterministic payload check (offline, no secret)

The strongest assertion runs without the network or the API key: the builder produced the right shape. Several checks, one behavior — "the welcome message is well-formed". The options are staged, so every expected value is a literal.

```java
package com.flexinvest.support.email;

import com.flexinvest.email.Messages;
import com.flexinvest.email.SendGridOptions;
import com.sendgrid.helpers.mail.Mail;
import com.sendgrid.helpers.mail.objects.Personalization;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

public class WelcomeMessageTest {

    private static final SendGridOptions OPTIONS =
        new SendGridOptions("no-reply@flexinvest.test", "support@flexinvest.test", "d-welcome", "d-reset");

    @Test
    public void Should_SendTheActivationLinkToTheNewUser_When_TheyAreWelcomed() {
        Mail mail = Messages.welcome(OPTIONS, "jane@acme.test", "Jane",
            "https://app.flexinvest.test/activate?token=abc123");

        Personalization personalization = mail.getPersonalization().get(0);
        Object activationUrl = personalization.getDynamicTemplateData().get("activation_url");
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(personalization.getTos().get(0).getEmail(), "jane@acme.test", "recipient");
        softly.assertEquals(mail.getFrom().getEmail(), "no-reply@flexinvest.test", "sender");
        softly.assertEquals(mail.getTemplateId(), "d-welcome", "template");
        softly.assertEquals(activationUrl, "https://app.flexinvest.test/activate?token=abc123", "activation link");
        softly.assertAll();
    }
}
```

### TestNG — Notifier applies sandbox, sends valid request (offline, mock client)

Constructor injection lets us mock `SendGrid`, capture the exact `Request`, and assert the serialized body carries the sandbox flag — zero network, no secret. The rule: a test environment never mails a customer. (Mockito.)

```java
package com.flexinvest.support.email;

import com.flexinvest.email.Notifier;
import com.flexinvest.email.SendGridOptions;
import com.sendgrid.Request;
import com.sendgrid.SendGrid;
import org.mockito.ArgumentCaptor;
import org.testng.Assert;
import org.testng.annotations.Test;

import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.verify;

public class NotifierSandboxTest {

    private static final SendGridOptions OPTIONS =
        new SendGridOptions("no-reply@flexinvest.test", "support@flexinvest.test", "d-welcome", "d-reset");

    @Test
    public void Should_MarkTheMessageAsSandbox_When_SandboxModeIsOn() throws Exception {
        SendGrid client = mock(SendGrid.class);
        Notifier notifier = new Notifier(client, OPTIONS, true);

        notifier.sendPasswordReset("jane@acme.test", "123456");

        ArgumentCaptor<Request> sent = ArgumentCaptor.forClass(Request.class);
        verify(client).api(sent.capture());
        String body = sent.getValue().getBody();
        Assert.assertTrue(body.contains("\"sandbox_mode\":{\"enable\":true}"), "sandbox flag of the sent message: " + body);
    }
}
```

### TestNG — live sandbox round-trip (SendGrid's real validator accepts it)

The only tests that touch the network and need the key: one per email the SUT sends, with the template IDs that are deployed. No wait, no inbox — just assert the status code.

- `200` means the payload is valid and **nothing was delivered**. A real, accepted send returns `202`.
- A payload that SendGrid refuses comes back as a `4xx`, and the SDK returns it rather than throwing. Its body says which field is wrong, so it is the assertion's message.

```java
package com.flexinvest.support.email;

import com.flexinvest.email.Notifier;
import com.sendgrid.Response;
import org.testng.Assert;
import org.testng.annotations.Test;

import java.net.HttpURLConnection;

public class SendGridSandboxIT {

    @Test
    public void Should_PassSendGridValidation_When_AUserIsWelcomed() throws Exception {
        Notifier notifier = SandboxNotifierFactory.create();

        Response response = notifier.sendWelcome("jane@acme.test", "Jane",
            "https://app.flexinvest.test/activate?token=abc123");

        Assert.assertEquals(response.getStatusCode(), HttpURLConnection.HTTP_OK, "SendGrid's answer: " + response.getBody());
    }

    @Test
    public void Should_PassSendGridValidation_When_APasswordIsReset() throws Exception {
        Notifier notifier = SandboxNotifierFactory.create();

        Response response = notifier.sendPasswordReset("jane@acme.test", "123456");

        Assert.assertEquals(response.getStatusCode(), HttpURLConnection.HTTP_OK, "SendGrid's answer: " + response.getBody());
    }
}
```

## Rules

### Sandbox mode (validate-only, no delivery)
- Sandbox lives on the **message** (`mail.setMailSettings(...)` with `Setting.setEnable(true)`), not the client. Apply it in the `Notifier`, not in tests — tests never build `MailSettings`.
- A valid sandbox send returns **`200`**, a real accepted send returns **`202`**. Assert `200` in sandbox tests; a `202` means sandbox was **not** actually on (and you may have delivered mail).
- Sandbox proves the **request** is valid — **not** that a human-readable email rendered or was delivered. For body/render/delivery assertions, use the inbox siblings.
- The SDK returns the status code on a `4xx`; it does not throw — assert on `getStatusCode()`, don't expect an exception.

### No wait, no inbox
- There is **no** poll, **no** `waitFor`, **no** `Thread.sleep`. A send is one request/response. If you find yourself waiting for something to arrive, you want a different sibling.
- Nothing to clean up — no inbox, no messages, no per-test isolation. Tests are independent by construction.

### Payload-first assertions
- Make the **offline payload check** the primary assertion: recipient, `from` / `reply-to`, `templateId`, dynamic data, categories — via the `Mail` getters. It needs no key and no network and catches the most common mistakes.
- Use the live sandbox round-trip to add what local checks can't: SendGrid's real validator accepting (or rejecting) the payload.
- Don't assert on rendered HTML or links — nothing rendered. That's an inbox-sibling concern.

### Code quality (per CLAUDE.md)
- Constructor-inject `SendGrid` into the `Notifier`; no `new SendGrid(...)` inside its send methods (`SandboxNotifierFactory` is the tests' one composition point).
- `Should_X_When_Y` test names, 70 characters at most; one logical assertion per test.

### Secrets
- `SENDGRID_API_KEY` is the **only** secret (template IDs and addresses are plain configuration) and is needed **only** for the live sandbox round-trip. Read it lazily (`SandboxNotifierFactory.create()`), never in a `@BeforeClass` / field initializer, so the payload check stays key-free. Never commit it; in CI pull it per `qa/cicd/java/skills/ci-pipelines`.

### What NOT to do
- No hardcoded API key.
- No poll / wait / sleep of any kind — this is request/response.
- No asserting `202` in a sandbox test (that means delivery happened).
- No `MailSettings` building in tests — the `Notifier` owns sandbox.
- No body/render/link/attachment assertions — nothing is delivered; use an inbox sibling.
- No eager key read (`@BeforeClass` / field initializer) — it would break the offline payload check.

## Generation steps

1. Find the application's own message builder and sender, and read `src/test/java/.../support` for existing base classes and conventions.
2. Confirm `com.sendgrid:sendgrid-java` (+ `mockito-core` for the mock-client test) is on the test classpath and that `SENDGRID_API_KEY`, `SENDGRID_TEMPLATE_*`, `SENDGRID_FROM` and `SENDGRID_REPLY_TO` are wired into the test env for the live check (not committed).
3. Generate:
   - `support/email/SandboxNotifierFactory.java`
   - Concrete `{Flow}MessageTest.java` (offline) + `{Flow}SandboxIT.java` (live) — at minimum the payload check + the live sandbox round-trip — plus the `build.gradle.kts` dependencies.
4. Run the offline checks anywhere; run the live sandbox tests with `./gradlew test --tests "*SandboxIT"` and `SENDGRID_API_KEY` present.

## Cross-references

- **`qa/java/skills/email-testing`**, **`qa/java/skills/email-testing`**, **`qa/java/skills/email-testing`** — the three inbox siblings. See the four-way pick table: this skill validates the **send request** and delivers nothing; those three assert on a **received** message (real provider / hosted SaaS / self-hosted sink).
- **`qa/typescript/skills/email-testing`** (canonical, `@sendgrid/mail`), **`qa/dotnet/skills/email-testing`** (`SendGrid` NuGet) — the sibling stacks; same builder + `Notifier` shape, same `200`-under-sandbox assertion.
- **`qa/cicd/java/skills/ci-pipelines`** — where these tests run in CI and where the `SENDGRID_API_KEY` secret is sourced (OIDC / encrypted secrets), never hardcoded.
- **`qa/java/skills/test-data-builder`** — build the dynamic-template-data through a builder when it grows past 4 fields.
