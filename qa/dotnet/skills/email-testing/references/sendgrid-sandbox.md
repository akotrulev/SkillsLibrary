# QA — Validate Outbound Mail via SendGrid Sandbox Mode (.NET)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- SendGrid SDK surface (cheat-sheet — SendGrid NuGet)
- Templates
- Rules
- Generation steps
- Cross-references

Scaffolds NUnit fixtures over the SUT's own sender, built on the official `SendGrid` NuGet SDK, that **validate the SUT's send request without delivering any email**. With `MailSettings.SandboxMode.Enable = true`, SendGrid runs its real validator over the form, type, and shape of the request — template IDs, personalizations, dynamic template data, `from` / `reply-to`, categories — accepts a valid one with **`HttpStatusCode.OK` (200)** (note: not the `Accepted` (202) a real send returns), and **delivers nothing**. A malformed request surfaces as a **`4xx` with an error body**.

This is the **"no inbox at all"** sibling. The other three email skills all assert on a *captured / delivered* message; **this one never produces a received message** — there is no SMTP sink, no IMAP poll, no `Messages.GetAsync`. Two consequences shape the whole skill:

- **There is no wait — at all.** No `WaitForAsync`, no poll loop, no `Thread.Sleep` / `Task.Delay`. A send under sandbox mode is a single request/response: you `await client.SendEmailAsync(msg)` and assert on `response.StatusCode`. There is nothing to arrive, so there is nothing to wait for.
- **The strongest check needs no network and no secret.** Because the request is built locally before it goes anywhere, the deterministic assertion is on the **constructed `SendGridMessage` itself** — recipient, `TemplateId`, template data, categories, `From` / `ReplyTo`. That test runs offline, in milliseconds, with no `SENDGRID_API_KEY`. The sandbox round-trip then adds one thing the local check can't: confirmation that SendGrid's **real** validator accepts the payload (catching template-ID typos, malformed personalizations, bad dynamic-data shape) — without sending an email or needing a mailbox.

## When to use

- Asserting the SUT builds a **well-formed** transactional send: correct template ID, dynamic data, recipients, `From` / `ReplyTo`, categories
- Catching template-ID typos and malformed personalizations / dynamic-data shape against SendGrid's **real** validator, in CI, without delivering mail or owning a mailbox
- Unit/integration-testing the mail-notification layer (a `Notifier`) in isolation — inject a fake `ISendGridClient` to assert the exact payload offline, or flip sandbox on for the live validate round-trip
- Fast, deterministic CI where standing up an inbox (IMAP / Mailosaur / Mailpit) is overkill because you only need "is our send request valid and accepted?"

## When NOT to use

- You must assert on a **delivered / received** message (body rendered, link clickable, OTP extracted, attachment present) — sandbox mode delivers **nothing**:
  - Real provider mailbox over IMAP → `qa/dotnet/skills/email-testing`
  - Hosted SaaS inbox + SMS → `qa/dotnet/skills/email-testing`
  - Self-hosted SMTP sink, offline CI → `qa/dotnet/skills/email-testing`
- The SUT doesn't send through SendGrid's Mail Send API (uses raw SMTP, SES, etc.) → use one of the inbox siblings
- Production deliverability / DKIM / SPF / template-render auditing — sandbox proves the **request** is valid, **not** that a human-readable email rendered or was delivered
- TS or JVM stacks → `qa/{typescript,java}/skills/email-testing`

## Inputs needed

Ask at most 2 questions; infer the rest from the test project and existing fixtures.

1. Scenario: welcome / password-reset / arbitrary transactional template — and which dynamic-data keys does it carry?
2. Where does `SENDGRID_API_KEY` come from in this environment (CI secret store, user-secrets)? It is the **one** secret and is needed **only** for the live sandbox round-trip — the payload check needs no key. Never commit it.

## SendGrid SDK surface (cheat-sheet — `SendGrid` NuGet)

| Call | Purpose |
|---|---|
| `new SendGridClient(apiKey)` (implements `ISendGridClient`) | The client; inject `ISendGridClient` for DI and fakes — never hardcode the key |
| `await client.SendEmailAsync(msg, ct)` | Send → `Response`. Under sandbox: validates, delivers nothing |
| `new SendGridMessage()` | The message; `SetFrom`, `AddTo`, `SetReplyTo`, `SetTemplateId`, `SetTemplateData`, `AddCategory` |
| `msg.SetTemplateId("d-...")` | Dynamic template ID |
| `msg.SetTemplateData(object)` | Dynamic template data → stored on `Personalizations[0].TemplateData` |
| `msg.MailSettings = new MailSettings { SandboxMode = new SandboxMode { Enable = true } }` | **Sandbox**: full validation, no delivery → `200` (real send → `202`) |
| `msg.Personalizations[0].Tos` / `.TemplateData` | The recipients + data to assert on locally |
| `response.StatusCode` | `HttpStatusCode.OK` (200) under sandbox; `Accepted` (202) for a real send; `4xx` on a malformed request |

**Key point:** sandbox mode lives on the **message** (`MailSettings.SandboxMode`), not the client. Keep the message *builders* pure (no key, no client, no sandbox flag) so they serve production too; let the `Notifier` decide whether to flip sandbox on — that way tests assert on the pure payload offline and never touch `MailSettings` themselves.

## Templates

`SendGridOptions`, `Messages` and `Notifier` are the **system under test**: production code, shown for the seams the tests
need. Test the project's own classes, whatever their names. Never write a copy of them in the test project: a test on a
copy proves the copy. Where production has no such seam, say so in the report.

### System under test: pure message builders — `src/{App}/Email/Messages.cs`

No client, no key, no sandbox flag — just the `SendGridMessage` that is sent. This is what the deterministic, offline, no-secret test asserts on. Dynamic data is a `Dictionary<string, object>` so the test can index it back cleanly.

```csharp
using SendGrid.Helpers.Mail;

namespace FlexInvest.Email;

public sealed record SendGridOptions(
    string From, string ReplyTo, string WelcomeTemplateId, string PasswordResetTemplateId);

public static class Messages
{
    public static SendGridMessage Welcome(SendGridOptions opts, string to, string firstName, string activationUrl)
    {
        SendGridMessage msg = new();
        msg.SetFrom(new EmailAddress(opts.From));
        msg.SetReplyTo(new EmailAddress(opts.ReplyTo));
        msg.AddTo(new EmailAddress(to));
        msg.SetTemplateId(opts.WelcomeTemplateId);
        msg.SetTemplateData(new Dictionary<string, object>
        {
            ["first_name"] = firstName,
            ["activation_url"] = activationUrl,
        });
        msg.AddCategory("welcome");
        msg.AddCategory("transactional");
        return msg;
    }

    public static SendGridMessage PasswordReset(SendGridOptions opts, string to, string otp)
    {
        SendGridMessage msg = new();
        msg.SetFrom(new EmailAddress(opts.From));
        msg.SetReplyTo(new EmailAddress(opts.ReplyTo));
        msg.AddTo(new EmailAddress(to));
        msg.SetTemplateId(opts.PasswordResetTemplateId);
        msg.SetTemplateData(new Dictionary<string, object> { ["otp"] = otp });
        msg.AddCategory("password-reset");
        msg.AddCategory("transactional");
        return msg;
    }
}
```

### System under test: the sender — `src/{App}/Email/Notifier.cs`

Tests call `SendWelcomeAsync` / `SendPasswordResetAsync`, never `SendEmailAsync` or `MailSettings`. The `Notifier` injects `ISendGridClient` (constructor injection — pass a fake in unit tests) and owns the sandbox decision, applied at send time so the pure builders stay usable without it.

```csharp
using SendGrid;
using SendGrid.Helpers.Mail;

namespace FlexInvest.Email;

public sealed class Notifier
{
    private readonly ISendGridClient _client;
    private readonly SendGridOptions _options;
    private readonly bool _sandbox;

    public Notifier(ISendGridClient client, SendGridOptions options, bool sandbox = false)
    {
        _client = client;
        _options = options;
        _sandbox = sandbox;
    }

    public Task<Response> SendWelcomeAsync(
        string to, string firstName, string activationUrl, CancellationToken ct = default) =>
        _client.SendEmailAsync(Prepare(Messages.Welcome(_options, to, firstName, activationUrl)), ct);

    public Task<Response> SendPasswordResetAsync(string to, string otp, CancellationToken ct = default) =>
        _client.SendEmailAsync(Prepare(Messages.PasswordReset(_options, to, otp)), ct);

    private SendGridMessage Prepare(SendGridMessage message)
    {
        if (_sandbox)
        {
            message.MailSettings = new MailSettings { SandboxMode = new SandboxMode { Enable = true } };
        }
        return message;
    }
}
```

### Test entry point — `IntegrationTests/Email/SandboxNotifierFactory.cs`

A real client in sandbox mode, for the live check only. The API key is the one secret, read when a live send happens and not before. The template IDs are required too: the live check exists to catch a wrong one, so it has to read the deployed values.

```csharp
using FlexInvest.Email;
using SendGrid;

namespace IntegrationTests.Email;

public static class SandboxNotifierFactory
{
    public static Notifier Create() => new(
        new SendGridClient(Required("SENDGRID_API_KEY")),
        new SendGridOptions(
            Required("SENDGRID_FROM"),
            Required("SENDGRID_REPLY_TO"),
            Required("SENDGRID_TEMPLATE_WELCOME"),
            Required("SENDGRID_TEMPLATE_RESET")),
        sandbox: true);

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name)
            ?? throw new InvalidOperationException($"Missing required env var {name} (SendGrid live check).");
}
```

### Test — deterministic payload check (offline, no secret)

The strongest assertion runs without the network or the API key: the builder produced the right shape. Multiple `Assert` calls, one behavior — "the welcome message is well-formed". The options are staged, so every expected value is a literal.

```csharp
using FlexInvest.Email;
using NUnit.Framework;
using SendGrid.Helpers.Mail;

namespace IntegrationTests.Email;

[TestFixture]
public class WelcomeMessageTests
{
    [Test]
    public void Should_SendTheActivationLinkToTheNewUser_When_TheyAreWelcomed()
    {
        SendGridOptions options = new("no-reply@flexinvest.test", "support@flexinvest.test", "d-welcome", "d-reset");

        SendGridMessage message = Messages.Welcome(options, "jane@acme.test", "Jane",
            "https://app.flexinvest.test/activate?token=abc123");

        Personalization personalization = message.Personalizations[0];
        Dictionary<string, object> data = (Dictionary<string, object>)personalization.TemplateData;
        Assert.Multiple(() =>
        {
            Assert.That(personalization.Tos[0].Email, Is.EqualTo("jane@acme.test"), "recipient");
            Assert.That(message.From.Email, Is.EqualTo("no-reply@flexinvest.test"), "sender");
            Assert.That(message.TemplateId, Is.EqualTo("d-welcome"), "template");
            Assert.That(data["activation_url"], Is.EqualTo("https://app.flexinvest.test/activate?token=abc123"), "activation link");
            Assert.That(message.Categories, Does.Contain("welcome"), "categories");
        });
    }
}
```

### Test — Notifier applies sandbox, sends valid payload (offline, fake client)

Constructor injection lets us capture the exact `SendGridMessage` handed to `SendEmailAsync` — sandbox flag included — with zero network and no secret. The rule: a test environment never mails a customer. (NSubstitute; Moq is equivalent.)

```csharp
using System.Net;
using FlexInvest.Email;
using NSubstitute;
using NUnit.Framework;
using SendGrid;
using SendGrid.Helpers.Mail;

namespace IntegrationTests.Email;

[TestFixture]
public class NotifierSandboxTests
{
    [Test]
    public async Task Should_MarkTheMessageAsSandbox_When_SandboxModeIsOn()
    {
        SendGridMessage? captured = null;
        ISendGridClient client = Substitute.For<ISendGridClient>();
        client.SendEmailAsync(Arg.Do<SendGridMessage>(m => captured = m), Arg.Any<CancellationToken>())
            .Returns(new Response(HttpStatusCode.OK, null, null));
        SendGridOptions options = new("no-reply@flexinvest.test", "support@flexinvest.test", "d-welcome", "d-reset");
        Notifier notifier = new(client, options, sandbox: true);

        await notifier.SendPasswordResetAsync("jane@acme.test", "123456");

        Assert.That(captured?.MailSettings.SandboxMode.Enable, Is.True, "sandbox flag of the sent message");
    }
}
```

### Test — live sandbox round-trip (SendGrid's real validator accepts it)

The only tests that touch the network and need the key: one per email the SUT sends, with the template IDs that are deployed. No wait, no inbox — just assert the status code.

- `OK` (200) means the payload is valid and **nothing was delivered**. A real, accepted send returns `Accepted` (202).
- A payload that SendGrid refuses comes back as a `4xx`, and the SDK returns it rather than throwing. Its body says which field is wrong, so it is the assertion's message.

```csharp
using System.Net;
using FlexInvest.Email;
using NUnit.Framework;
using SendGrid;

namespace IntegrationTests.Email;

[TestFixture]
public class SendGridSandboxTests
{
    [Test]
    public async Task Should_PassSendGridValidation_When_AUserIsWelcomed()
    {
        Notifier notifier = SandboxNotifierFactory.Create();

        Response response = await notifier.SendWelcomeAsync("jane@acme.test", "Jane",
            "https://app.flexinvest.test/activate?token=abc123");

        string answer = await response.Body.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"SendGrid's answer: {answer}");
    }

    [Test]
    public async Task Should_PassSendGridValidation_When_APasswordIsReset()
    {
        Notifier notifier = SandboxNotifierFactory.Create();

        Response response = await notifier.SendPasswordResetAsync("jane@acme.test", "123456");

        string answer = await response.Body.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"SendGrid's answer: {answer}");
    }
}
```

## Rules

### Sandbox mode (validate-only, no delivery)
- Sandbox lives on the **message** (`MailSettings.SandboxMode.Enable = true`), not the client. Apply it in the `Notifier`, not in tests — tests never touch `MailSettings`.
- A valid sandbox send returns **`OK` (200)**, a real accepted send returns **`Accepted` (202)**. Assert `OK` in sandbox tests; a `202` means sandbox was **not** actually on (and you may have delivered mail).
- Sandbox proves the **request** is valid — **not** that a human-readable email rendered or was delivered. For body/render/delivery assertions, use the inbox siblings.
- The SDK returns the status code on a `4xx`; it does not throw — assert on `response.StatusCode`, don't expect an exception.

### No wait, no inbox
- There is **no** poll, **no** `WaitForAsync`, **no** `Thread.Sleep` / `Task.Delay`. A send is one request/response. If you find yourself waiting for something to arrive, you want a different sibling.
- Nothing to clean up — no inbox, no messages, no per-test isolation. Tests are independent by construction.

### Payload-first assertions
- Make the **offline payload check** the primary assertion: recipient, `From` / `ReplyTo`, `TemplateId`, template data, categories. It needs no key and no network and catches the most common mistakes.
- Use the live sandbox round-trip to add what local checks can't: SendGrid's real validator accepting (or rejecting) the payload.
- Don't assert on rendered HTML or links — nothing rendered. That's an inbox-sibling concern.

### Code quality (per CLAUDE.md)
- Constructor-inject `ISendGridClient` into the `Notifier`; no `new SendGridClient(...)` inside the wrapper's methods.
- Async all the way: every send awaited; no `.Result` / `.GetAwaiter().GetResult()`.
- `Should_X_When_Y` test names; one logical assertion per test.

### Secrets
- `SENDGRID_API_KEY` is the **only** secret and is needed **only** for the live sandbox round-trip. Read it lazily (`SandboxNotifierFactory.Create()`), never at field-initializer / fixture-setup time, so the payload check stays key-free. Never commit it; in CI pull it per `qa/cicd/dotnet/skills/ci-pipelines`.

### What NOT to do
- No hardcoded API key.
- No poll / wait / sleep of any kind — this is request/response.
- No asserting `202` in a sandbox test (that means delivery happened).
- No `MailSettings` poking in tests — the `Notifier` owns sandbox.
- No body/render/link/attachment assertions — nothing is delivered; use an inbox sibling.
- No eager key read (field initializer / `[OneTimeSetUp]`) — it would break the offline payload check.

## Generation steps

1. Read existing `IntegrationTests/` for the SUT bootstrap and house style.
2. Confirm the `SendGrid` NuGet package is referenced (and `NSubstitute` for the fake-client test) and that `SENDGRID_API_KEY`, `SENDGRID_TEMPLATE_*`, `SENDGRID_FROM` and `SENDGRID_REPLY_TO` are wired into the test env for the live check (not committed).
3. Generate:
   - `IntegrationTests/Email/SandboxNotifierFactory.cs`, over the SUT's own sender and options
   - Concrete `IntegrationTests/Email/{Flow}MessageTests.cs` + `{Flow}SandboxTests.cs` — at minimum the offline payload check + the live sandbox round-trip.
4. Run the offline checks anywhere; run the live sandbox tests with `dotnet test --filter "FullyQualifiedName~Sandbox"` and `SENDGRID_API_KEY` present.

## Cross-references

- **`qa/dotnet/skills/email-testing`**, **`qa/dotnet/skills/email-testing`**, **`qa/dotnet/skills/email-testing`** — the three inbox siblings. See the four-way pick table: this skill validates the **send request** and delivers nothing; those three assert on a **received** message (real provider / hosted SaaS / self-hosted sink).
- **`qa/typescript/skills/email-testing`** (canonical, `@sendgrid/mail`), **`qa/java/skills/email-testing`** (`com.sendgrid:sendgrid-java`) — the sibling stacks; same builder + `Notifier` shape, same `200`-under-sandbox assertion.
- **`qa/cicd/dotnet/skills/ci-pipelines`** — where these tests run in CI and where the `SENDGRID_API_KEY` secret is sourced (OIDC / encrypted secrets), never hardcoded.
- **`qa/dotnet/skills/test-data-builder`** — build the template-data dictionaries through a builder when they grow past 4 fields.
