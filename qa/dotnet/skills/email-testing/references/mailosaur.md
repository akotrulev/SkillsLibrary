# QA — Email & SMS Testing with Mailosaur (.NET)

**Contents:**

- When to use
- When NOT to use
- Inputs needed
- Mailosaur SDK surface (cheat-sheet)
- Templates
- Rules
- Generation steps
- Cross-references

Scaffolds a thin, intent-revealing wrapper over the official `Mailosaur` NuGet SDK plus NUnit fixtures that **await** a specific message in a per-test `{guid}@{serverId}.mailosaur.net` inbox, extract HTML / text body / links / OTP codes, download attachments, and verify SMS. Mailosaur is a **hosted** service: the SUT sends real email through its real provider to a Mailosaur inbox address, and `Messages.GetAsync(...)` blocks until the message arrives or the timeout fires — that built-in wait is the sanctioned wait, so there is **no `Thread.Sleep`** poll loop anywhere in this skill.

## When to use

- Signup / password-reset / magic-link / OTP / receipt flows that need an email assertion against a **real delivery path** (real SMTP/provider → real inbox), not just an SMTP sink
- E2E tests (Playwright .NET / Selenium) that click an emailed link or type an emailed OTP
- Integration tests asserting `From`, `subject` templates, HTML link targets, attachment shape
- **SMS / phone** one-time-passcode flows (same SDK, an SMS-enabled server)
- Teams that want zero local infra in CI — no container, just an API key + server ID secret

## When NOT to use

- Self-hosted SMTP sink, no cloud account, fully offline CI → `qa/dotnet/skills/email-testing`
- Polling a real Gmail / Outlook mailbox over IMAP → `qa/dotnet/skills/email-testing`
- SendGrid sandbox-mode (mail-send API, no delivery) → `qa/dotnet/skills/email-testing`
- TS or JVM stacks → `qa/{typescript,java}/skills/email-testing`
- Production deliverability / DKIM / SPF auditing — Mailosaur captures, it is not a relay verifier

## Inputs needed

Ask at most 2 questions; infer the rest from the test project and existing fixtures.

1. Scenario: signup welcome / OTP / password reset / magic link / SMS code / arbitrary subject match?
2. Where do the `MAILOSAUR_API_KEY` and `MAILOSAUR_SERVER_ID` come from in this environment (CI secret store, user-secrets)? They are **secrets** — never commit them.

## Mailosaur SDK surface (cheat-sheet)

| Call | Purpose |
|---|---|
| `new MailosaurClient(apiKey)` | Construct the client (inject the key; never hardcode) |
| `await client.Messages.GetAsync(serverId, criteria, timeout, receivedAfter)` | **Await** the first message matching `criteria` — blocks until arrival or `timeout` (ms, default 10 000), then throws `MailosaurException`. This is the wait. |
| `await client.Messages.ListAsync(serverId, page, itemsPerPage, receivedAfter)` | Page recent messages (rarely needed — prefer `GetAsync`) |
| `await client.Messages.DeleteAllAsync(serverId)` | Empty the whole server inbox (use sparingly — see isolation rules) |
| `await client.Files.GetAttachmentAsync(attachmentId)` | Download an attachment as `byte[]` |
| `new SearchCriteria { SentTo, SentFrom, Subject, Body, Match }` | `Match` is `SearchMatchOperator.All` \| `.Any` |
| `message.Html.Links[]` | `{ Text, Href }` — hyperlinks Mailosaur extracted from the HTML |
| `message.Html.Codes[]` / `message.Text.Codes[]` | `{ Value }` — OTP / verification codes Mailosaur auto-detected |
| `message.Html.Body` / `message.Text.Body` | Raw bodies (extract structure; don't substring the whole thing) |
| `message.Attachments[]` | `{ Id, FileName, ContentType, Length }` |

**Inbox-address pattern:** any address `{anything}@{serverId}.mailosaur.net` routes to your server. Per test, generate `{Guid.NewGuid():N}@{serverId}.mailosaur.net` so every test owns a unique recipient and needs no shared-inbox cleanup.

## Templates

### Config — `IntegrationTests/Email/MailosaurOptions.cs`

Secrets come from the environment, validated once. Never inline the key or server ID.

```csharp
namespace IntegrationTests.Email;

public sealed record MailosaurOptions(string ApiKey, string ServerId, TimeSpan Timeout)
{
    public static MailosaurOptions FromEnvironment()
    {
        static string Required(string name) =>
            Environment.GetEnvironmentVariable(name)
                ?? throw new InvalidOperationException($"Missing required env var {name} (Mailosaur secret).");

        int timeoutMs = int.TryParse(Environment.GetEnvironmentVariable("MAILOSAUR_TIMEOUT_MS"), out int ms) ? ms : 20_000;
        return new MailosaurOptions(
            Required("MAILOSAUR_API_KEY"),
            Required("MAILOSAUR_SERVER_ID"),
            TimeSpan.FromMilliseconds(timeoutMs));
    }

    /// <summary>Unique recipient per test → independent tests, no shared-inbox races.</summary>
    public string NewRecipient(string prefix = "qa") => $"{prefix}-{Guid.NewGuid():N}@{ServerId}.mailosaur.net";

    /// <summary>Read lazily: only an SMS test needs a number, and only an SMS-enabled server has one.</summary>
    public static string PhoneNumber() =>
        Environment.GetEnvironmentVariable("MAILOSAUR_PHONE_NUMBER")
            ?? throw new InvalidOperationException("Missing required env var MAILOSAUR_PHONE_NUMBER.");
}
```

### Intent-revealing wrapper — `IntegrationTests/Email/Mailbox.cs`

Tests never call `Messages.GetAsync` directly. They call `AwaitSignupEmailAsync`, `ExtractLink`, `ExtractOtp`. The SDK's blocking `GetAsync` is the only wait. A phone number
is shared by every SMS test, so `AwaitSmsAsync` asks for the time to search from; a unique email recipient needs none.

```csharp
using Mailosaur;
using Mailosaur.Models;

namespace IntegrationTests.Email;

public sealed class Mailbox
{
    private readonly MailosaurClient _client;
    private readonly string _serverId;
    private readonly TimeSpan _timeout;

    public Mailbox(MailosaurOptions options)
    {
        _client = new MailosaurClient(options.ApiKey);
        _serverId = options.ServerId;
        _timeout = options.Timeout;
    }

    /// <summary>Await an email by recipient (+ optional subject). Blocks until arrival or timeout.</summary>
    public Task<Message> AwaitEmailAsync(string sentTo, string? subject = null, TimeSpan? timeout = null)
    {
        SearchCriteria criteria = new() { SentTo = sentTo, Subject = subject };
        return _client.Messages.GetAsync(_serverId, criteria, Milliseconds(timeout));
    }

    public Task<Message> AwaitSignupEmailAsync(string sentTo) => AwaitEmailAsync(sentTo, "Welcome");

    /// <summary>Await an SMS to a Mailosaur phone number (SMS-enabled server). Same primitive.</summary>
    public Task<Message> AwaitSmsAsync(string sentTo, DateTime receivedAfter, TimeSpan? timeout = null) =>
        _client.Messages.GetAsync(_serverId, new SearchCriteria { SentTo = sentTo }, Milliseconds(timeout), receivedAfter);

    public Task<byte[]> DownloadAttachmentAsync(string attachmentId) => _client.Files.GetAttachmentAsync(attachmentId);

    /// <summary>Hard reset of the whole server inbox. Prefer unique recipients over this.</summary>
    public Task EmptyServerInboxAsync() => _client.Messages.DeleteAllAsync(_serverId);

    private int Milliseconds(TimeSpan? timeout) => (int)(timeout ?? _timeout).TotalMilliseconds;
}
```

### Extractors — `IntegrationTests/Email/EmailExtractors.cs`

Prefer Mailosaur's structured `Links` / `Codes` over hand-rolled regex.

```csharp
using Mailosaur.Models;
using NUnit.Framework;

namespace IntegrationTests.Email;

public static class EmailExtractors
{
    public static string ExtractOtp(Message message)
    {
        string? code = message.Html?.Codes?.FirstOrDefault()?.Value
            ?? message.Text?.Codes?.FirstOrDefault()?.Value;
        if (string.IsNullOrEmpty(code))
        {
            throw new AssertionException($"No verification code found in '{message.Subject}'.");
        }
        return code;
    }

    public static Uri ExtractLink(Message message, string mustContain)
    {
        Link? link = message.Html?.Links?
            .FirstOrDefault(l => l.Href?.Contains(mustContain, StringComparison.OrdinalIgnoreCase) == true);
        if (link?.Href is null)
        {
            throw new AssertionException($"No link containing '{mustContain}' in '{message.Subject}'.");
        }
        return new Uri(link.Href);
    }
}
```

### Fixture base — `IntegrationTests/Fixtures/MailosaurFixture.cs`

```csharp
using IntegrationTests.Email;
using NUnit.Framework;

namespace IntegrationTests.Fixtures;

public abstract class MailosaurFixture
{
    protected MailosaurOptions Options { get; private set; } = null!;
    protected Mailbox Mail { get; private set; } = null!;

    [OneTimeSetUp]
    public void InitMailosaur()
    {
        Options = MailosaurOptions.FromEnvironment();
        Mail = new Mailbox(Options);
    }
}
```

### Test — signup welcome

A link that merely contains `token=` proves nothing: `ExtractLink` already looked for that. The test opens it.

```csharp
[Test]
public async Task Should_SendAWorkingActivationLink_When_AUserSignsUp()
{
    string email = Options.NewRecipient("signup");

    HttpResponseMessage response = await _client.PostAsJsonAsync("/auth/signup", new
    {
        Email = email,
        Password = "Str0ng!Passw0rd",
    });
    response.EnsureSuccessStatusCode();

    Message message = await Mail.AwaitSignupEmailAsync(email);
    Uri activation = EmailExtractors.ExtractLink(message, "/activate?token=");

    HttpResponseMessage activated = await _client.GetAsync(activation);
    Assert.That(activated.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"status of {activation}");
}
```

### Test — OTP password reset

```csharp
[Test]
public async Task Should_ResetThePassword_When_TheEmailedCodeIsEntered()
{
    string email = Options.NewRecipient("reset");
    HttpResponseMessage requested = await _client.PostAsJsonAsync("/auth/reset", new { Email = email });
    requested.EnsureSuccessStatusCode();

    Message message = await Mail.AwaitEmailAsync(email, "Reset code");
    string otp = EmailExtractors.ExtractOtp(message);

    HttpResponseMessage verify = await _client.PostAsJsonAsync("/auth/verify-reset", new
    {
        Email = email,
        Otp = otp,
        NewPassword = "Brand-N3w!",
    });

    Assert.That(verify.StatusCode, Is.EqualTo(HttpStatusCode.OK), "status of the reset with the emailed code");
}
```

### Test — SMS one-time passcode

Mailosaur provisions a dedicated test phone number on an SMS-enabled server.

```csharp
[Test]
public async Task Should_VerifyThePhone_When_TheTextedCodeIsEntered()
{
    string phoneNumber = MailosaurOptions.PhoneNumber();
    DateTime since = DateTime.UtcNow;
    HttpResponseMessage requested = await _client.PostAsJsonAsync("/auth/phone/verify", new { PhoneNumber = phoneNumber });
    requested.EnsureSuccessStatusCode();

    Message sms = await Mail.AwaitSmsAsync(phoneNumber, receivedAfter: since);
    string code = EmailExtractors.ExtractOtp(sms);

    HttpResponseMessage confirmed = await _client.PostAsJsonAsync("/auth/phone/confirm", new
    {
        PhoneNumber = phoneNumber,
        Code = code,
    });

    Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK), "status of the confirmation with the texted code");
}
```

### Test — attachment

A PDF starts with the bytes `%PDF`; the file name and the content type alone can lie.

```csharp
[Test]
public async Task Should_AttachTheInvoiceAsPdf_When_ItIsEmailed()
{
    string email = Options.NewRecipient("billing");
    HttpResponseMessage requested = await _client.PostAsJsonAsync($"/invoices/{invoiceId}/email", new { To = email });
    requested.EnsureSuccessStatusCode();

    Message message = await Mail.AwaitEmailAsync(email, "Invoice");
    Attachment pdf = message.Attachments.Single(a => a.ContentType == "application/pdf");

    byte[] content = await Mail.DownloadAttachmentAsync(pdf.Id);
    byte[] signature = content[..4];
    Assert.Multiple(() =>
    {
        Assert.That(pdf.FileName, Does.StartWith("invoice-"), "attachment name");
        Assert.That(signature, Is.EqualTo("%PDF"u8.ToArray()), "first bytes of the attachment");
    });
}
```

## Rules

### Inbox isolation
- **Unique recipient per test**: `{guid}@{serverId}.mailosaur.net` via `Options.NewRecipient()`. Tests stay independent and parallel-safe with no shared cleanup.
- Prefer unique recipients over `Messages.DeleteAllAsync(serverId)` — `DeleteAll` wipes the **whole** server and will race a parallel suite.
- Search by `SentTo` (+ `Subject`), never "the latest message in the server".

### Waiting
- **The wait is `Messages.GetAsync(serverId, criteria, timeout)`** — it blocks until a match arrives, then throws on timeout. Never `Thread.Sleep` / `Task.Delay` around it.
- Set `timeout` to a real SLA (default 20s here). Bump per call, not globally.
- Async all the way: every call is awaited; no `.Result` / `.GetAwaiter().GetResult()`.

### Body assertions
- Assert on Mailosaur's **structured** output: `Html.Links[].Href`, `Html.Codes[].Value`. Don't substring-match the full `Html.Body`.
- Assert a **user-visible outcome** of the link/OTP, not the raw string shape.
- Visual / template-shape checks → `qa/dotnet/skills/visual-regression`.

### Attachments
- Validate content type **and** magic bytes for binaries. Check `Length` before downloading large files.

### Secrets
- `MAILOSAUR_API_KEY` + `MAILOSAUR_SERVER_ID` are secrets. Read from env / user-secrets / secret store; never in code or committed `appsettings`. In CI pull them per `qa/cicd/dotnet/skills/ci-pipelines` (OIDC / encrypted secrets).

### What NOT to do
- No hardcoded API key or server ID.
- No `Thread.Sleep` around `GetAsync` — its `Timeout` is the wait.
- No `DeleteAllAsync` as a substitute for unique recipients in parallel suites.
- No assertions on the entire HTML body string.
- No `ListAsync` + client-side filtering when `GetAsync` with criteria does it server-side.

## Generation steps

1. Read existing `IntegrationTests/Fixtures/` for the SUT bootstrap (`WebApplicationFactory`) and house style.
2. Confirm the `Mailosaur` NuGet package is referenced and that `MAILOSAUR_API_KEY` / `MAILOSAUR_SERVER_ID` are wired into the test env (not committed).
3. Generate:
   - `IntegrationTests/Email/MailosaurOptions.cs`
   - `IntegrationTests/Email/Mailbox.cs`
   - `IntegrationTests/Email/EmailExtractors.cs`
   - `IntegrationTests/Fixtures/MailosaurFixture.cs`
   - Concrete `IntegrationTests/{Flow}EmailTests.cs` per scenario.
4. Run `dotnet test --filter "FullyQualifiedName~Email"` with the secrets present.

## Cross-references

- **`qa/dotnet/skills/email-testing`** — the self-hosted SMTP-sink sibling. Pick Mailpit for offline CI and zero external deps; pick Mailosaur (here) for real-delivery and SMS. See the comparison table above.
- **`qa/typescript/skills/email-testing`** (canonical), **`qa/java/skills/email-testing`** — sibling stacks; same wrapper shape, same `GetAsync` wait.
- **`qa/cicd/dotnet/skills/ci-pipelines`** — where these tests run in CI and where the `MAILOSAUR_API_KEY` / `MAILOSAUR_SERVER_ID` secrets are sourced (OIDC / encrypted secrets), never hardcoded.
- **`qa/dotnet/skills/test-data-builder`** — generate unique per-test recipients through a builder.
- **`qa/dotnet/skills/db-testing/testcontainers`** — signup creates a DB row *and* sends an email; assert both.
