---
name: permission-testing
description: Use when writing access-control tests in .NET (NUnit + RestSharp) for BOLA/IDOR and BFLA. Triggers "test for IDOR", "can user A read user B's data". Not for scanner DAST (passive-scan).
disable-model-invocation: true
---

# Security Testing — Access Control (.NET / NUnit)

This is the highest-value security testing most teams are missing, and the one security concern you **cannot**
delegate to a scanner.

> **⚠️ Why this is a functional test, not a scan.** A scanner authenticated as Alice has no way to know that
> invoice `42` belongs to Bob — the malicious request `GET /invoices/42` is *perfectly well-formed HTTP*.
> Broken access control is a **logic** flaw, not a **syntax** flaw, so DAST/SAST/fuzzers miss it by design
> (see `qa/_shared/security/SKILL.md` → "the scanner blind spot"). You catch it with tests in your normal API
> framework, reusing your clients, DTOs and multi-user tokens. OWASP A01:2025 is **#1** and API1/API3/API5
> are three of the API Top 10 for exactly this reason.

## Three layers, written in this order

| Layer | OWASP | The question | The test |
|---|---|---|---|
| 1. **Route walk** | API5:2023 BFLA, API2 | May this *kind of caller* use this route at all? | One test per kind of caller over every route. Never a `401` or `403` test per endpoint |
| 2. **Whose data** | API1:2023 BOLA / IDOR | May Boris reach **Ana's** invoice, on a route both may use? | One test per verb that reaches the object, plus the list |
| 3. **Named permission** | API5:2023 / A01 | May *this* clerk refund, when only some clerks may? | One test per permission, with the state read back |
| and **properties** | API3:2023 | May the caller set or see *this field*? | `references/object-property.md` |

- **Vertical** escalation (a customer calls an operator's function) is layer 1. **Horizontal** (same role, another
  person's data) is layer 2, and no walk can see it: the walk sends a random id.
- WSTG ids for the report: `WSTG-ATHZ-02` (layers 1 and 3), `WSTG-ATHZ-04` (layer 2).

## Stack

- .NET 10 (8/9 supported — match the project's TFM), **NUnit**, calling through the project's typed `{Resource}Client`
  (`qa/dotnet/skills/api-client-writer`) — never a one-off `RestClient`.
- One token per seeded user, cached for its lifetime, from `qa/dotnet/skills/test-login-tokens`. The samples use the
  `TokenProvider` of `qa/dotnet/skills/test-shapes`; on Auth0, keep one cached provider per seeded user.
- Seed at least **two peers of one role** (Ana, Boris), **one caller of each other role**, and for each named permission
  **one caller of the same role without it**. One identity cannot show horizontal escalation.

## 1. The route walk

[`test-shapes`](../../test-shapes/SKILL.md) holds the walk as files that build: copy `assets/Access/`. The probe reads the
service's OpenAPI document and calls every path and verb the caller may **not** use; the policy file says who may.

```json
{
  "rules": [
    { "prefix": "/invoices", "verbs": ["GET", "POST", "PUT", "DELETE"], "roles": ["customer", "clerk"] },
    { "prefix": "/admin", "verbs": ["GET", "POST", "DELETE"], "roles": ["operator"] }
  ],
  "openByDesign": [
    { "path": "/health", "verb": "GET", "reason": "The load balancer calls it without a token" }
  ]
}
```

```csharp
[Test]
[Category("critical")]
public async Task Should_RefuseEveryOperatorRoute_When_TheCallerIsACustomer()
{
    using RouteAccessProbe routeAccessProbe = new(await _tokens.GetTokenAsync(TokenProvider.Ana));

    RouteWalk walk = await routeAccessProbe.WalkAsRoleAsync("customer");

    Assert.Multiple(() =>
    {
        Assert.That(walk.RoutesChecked, Is.Not.Zero, "routes walked");
        Assert.That(walk.Findings, Is.Empty, walk.Report);
    });
}
```

- One such test per kind of caller: no token, and each role. A fourth asserts that every route has a line in the policy, so
  a new endpoint nobody thought about is red on the day it lands.
- **Never against production**: a route left open acts on the request.
- A route the OpenAPI document leaves out is not walked. Hubs, sockets and GraphQL need a test of their own.

## 2. Whose data — the headline tests (horizontal)

The test creates the invoice as its owner, acts as the peer, and reads the state back as the owner. That last read is also
the **positive control**: a service that is down, or that refuses everybody, fails it.

```csharp
using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Access;

[AllureFeature("Invoice ownership")]
public sealed class InvoiceOwnershipTests : BaseApiTest
{
    private InvoiceClient _ownerClient = null!;
    private InvoiceClient _peerClient = null!;
    private InvoiceDto _invoice = null!;

    [SetUp]
    public async Task CreateTheOwnersInvoice()
    {
        using TokenProvider tokens = new();
        _ownerClient = new InvoiceClient(await tokens.GetTokenAsync(TokenProvider.Ana));
        _peerClient = new InvoiceClient(await tokens.GetTokenAsync(TokenProvider.Boris));
        _invoice = await _ownerClient.CreateAsync(new NewInvoiceDto { Amount = 100m, Currency = "EUR" }, HttpStatusCode.Created);
        Cleanup.Register(() => _ownerClient.DeleteAsync(_invoice.Id, HttpStatusCode.NoContent));
    }

    [Test]
    [Category("critical")]
    public async Task Should_HideTheInvoice_When_AnotherCustomerReadsIt()
    {
        RestResponse refusal = await _peerClient.GetAsync(_invoice.Id);

        ProblemDto problem = _peerClient.ReadProblem(refusal, HttpStatusCode.NotFound);
        Assert.That(problem.Type, Is.EqualTo("invoice-not-found"), "reason of the refusal");
    }

    [Test]
    [Category("critical")]
    public async Task Should_KeepTheAmount_When_AnotherCustomerChangesIt()
    {
        RestResponse refusal = await _peerClient.ChangeAmountAsync(_invoice.Id, 1m);

        InvoiceDto unchanged = await _ownerClient.GetAsync(_invoice.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), refusal.Content);
            Assert.That(unchanged.Amount, Is.EqualTo(100m), "amount after the refusal");
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_KeepTheInvoice_When_AnotherCustomerDeletesIt()
    {
        RestResponse refusal = await _peerClient.DeleteAsync(_invoice.Id);

        InvoiceDto kept = await _ownerClient.GetAsync(_invoice.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), refusal.Content);
            Assert.That(kept, Is.EqualTo(_invoice), "invoice after the refusal");
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_LeaveTheInvoiceOutOfTheList_When_TheListIsAnotherCustomers()
    {
        IReadOnlyList<InvoiceDto> listed = await _peerClient.ListAsync(HttpStatusCode.OK);

        Assert.That(listed, Has.None.Property(nameof(InvoiceDto.Id)).EqualTo(_invoice.Id), "invoices listed for the peer");
    }
}
```

- The peer calls the client's **raw** overloads (`GetAsync(id)`), which return the response and assert nothing; the owner
  calls the typed ones (`GetAsync(id, HttpStatusCode.OK)`).
- **`404` or `403` — pin the project's leak policy.** `403` on somebody else's object confirms that it exists; many threat
  models want `404`. Decide per project and assert that one status, never "any 4xx".
- **A refusal that still carries the invoice is still a BOLA.** `ReadProblem` reads the body strictly, so any member that is
  not part of the problem fails the read, with the body in the message.
- Test every verb that reaches the object. A cross-customer *change* is often worse than a read, and lists, exports and
  nested routes (`/customers/{id}/invoices`) leak as well.

## 3. A named permission

Two clerks share a role and a route; only one holds `invoices:refund`. The route walk lets both through, so the permission
needs its own test, and the state is read back because a refusal that already refunded is the worst case.

```csharp
[Test]
[Category("critical")]
public async Task Should_KeepTheInvoicePaid_When_TheClerkMayNotRefund()
{
    InvoiceDto invoice = await _invoiceSeeder.SeedPaidAsync(100m);
    Cleanup.Register(() => _invoiceSeeder.DeleteAsync(invoice.Id));

    RestResponse refusal = await _juniorClerkClient.RefundAsync(invoice.Id);

    InvoiceDto unchanged = await _juniorClerkClient.GetAsync(invoice.Id, HttpStatusCode.OK);
    Assert.Multiple(() =>
    {
        Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), refusal.Content);
        Assert.That(unchanged.Status, Is.EqualTo("Paid"), "status after the refusal");
    });
}
```

Here the clerk may see the invoice, so the answer is `403`, not `404`. The refund by the clerk who holds the permission is a
business rule's own test, in the suite of that rule. A service token with a read scope only is the same case
(`test-login-tokens` has the sample).

## 4. Object properties — API3 (mass-assignment & over-read)

A mass-assignment test sends a privileged field the contract does not expose (`OwnerId`, `Role`) and reads the
object back to prove the server dropped it; an over-read test asserts a sensitive field is absent from the raw
body of a caller who may not see it. For an API3 test, read `references/object-property.md`.

## Anti-patterns

- **A `401` or `403` test per endpoint.** Many tests that say one thing, and the endpoint nobody wrote one for stays open.
  *Fix:* the route walk.
- **Asserting "any 4xx" instead of the policy's exact status.** Hides a `403`-that-leaks-existence when the
  policy is `404`. *Fix:* one status per project, pinned.
- **Checking the status but not the body or the state.** *Fix:* read the problem strictly, and read the object back as its owner.
- **No positive control.** A suite that only asserts denials passes even if the endpoint refuses *everyone*. *Fix:* the owner
  creates the object and reads it back in the same test.
- **Rows that hold client calls** (`TestCaseData` with a `Func<InvoiceClient, …>`). The report shows a delegate, and the
  test hides its action. *Fix:* one named test per verb.
- **Reusing one user for everything.** *Fix:* two peers of one role, and one caller per other role and permission.
- **Sharing a mutable object across tests** (one test deletes the invoice another reads). *Fix:* each test creates its own.
- **Minting a token per test / sleeping for auth.** *Fix:* cache per user via `test-login-tokens`.
- **Hardcoding credentials/tokens.** *Fix:* env, read lazily.
- **Treating a green access-control suite as "access control is secure."** It covers the rows you wrote;
  business-logic abuse (API6) still needs a manual pentest. *Fix:* say so.
