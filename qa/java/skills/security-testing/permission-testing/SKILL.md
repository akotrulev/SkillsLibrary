---
name: permission-testing
description: Use when writing access-control tests in Java (TestNG + RestAssured) for BOLA/IDOR and BFLA. Triggers "test for IDOR", "can user A read user B's data". Not for scanner DAST (passive-scan).
disable-model-invocation: true
---

# Security Testing — Access Control (Java / TestNG)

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

- Java 21, **TestNG** as the runner and for the assertions, RestAssured through the project's typed `{Resource}Client`
  (`qa/java/skills/api-client-writer`) — never a one-off `RestAssured.given()`.
- One token per seeded user, cached for its lifetime, from `qa/java/skills/test-login-tokens`. The samples use the
  `TokenProvider` of `qa/java/skills/test-shapes`; on Auth0, keep one cached provider per seeded user.
- Seed at least **two peers of one role** (Ana, Boris), **one caller of each other role**, and for each named permission
  **one caller of the same role without it**. One identity cannot show horizontal escalation.

## 1. The route walk

[`test-shapes`](../../test-shapes/SKILL.md) holds the walk as files that build: copy the `access` package and
`route-access.json`. The probe reads the service's OpenAPI document and calls every path and verb the caller may **not**
use; the policy file says who may.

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

```java
@Test(groups = {"access", "critical"})
public void Should_RefuseEveryOperatorRoute_When_TheCallerIsACustomer() {
    RouteAccessProbe customerProbe = new RouteAccessProbe(new TokenProvider().tokenFor(TokenProvider.ANA));

    RouteWalk walk = customerProbe.walkAsRole("customer");

    SoftAssert softly = new SoftAssert();
    softly.assertNotEquals(walk.routesChecked(), 0, "routes walked");
    softly.assertEquals(walk.findings(), List.of(), walk.report());
    softly.assertAll();
}
```

- One such test per kind of caller: no token, and each role. A fourth asserts that every route has a line in the policy, so
  a new endpoint nobody thought about is red on the day it lands.
- **Never against production**: a route left open acts on the request.
- A route the OpenAPI document leaves out is not walked. Hubs, sockets and GraphQL need a test of their own.

## 2. Whose data — the headline tests (horizontal)

The test creates the invoice as its owner, acts as the peer, and reads the state back as the owner. That last read is also
the **positive control**: a service that is down, or that refuses everybody, fails it.

```java
package com.example.apitests.tests;

import com.example.apitests.clients.InvoiceClient;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.models.ErrorDto;
import com.example.apitests.models.InvoiceDto;
import com.example.apitests.models.NewInvoiceDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.math.BigDecimal;
import java.util.Set;
import java.util.UUID;

@Feature("Invoice ownership")
public class InvoiceOwnershipTest extends BaseApiTest {
    private InvoiceClient ownerClient;
    private InvoiceClient peerClient;
    private InvoiceDto invoice;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        TokenProvider tokens = new TokenProvider();
        ownerClient = new InvoiceClient(tokens.tokenFor(TokenProvider.ANA));
        peerClient = new InvoiceClient(tokens.tokenFor(TokenProvider.BORIS));
    }

    @BeforeMethod(alwaysRun = true)
    public void createTheOwnersInvoice() {
        invoice = ownerClient.create(new NewInvoiceDto(new BigDecimal("100.00"), "EUR"), HttpStatus.SC_CREATED);
        cleanup.register("invoice " + invoice.id(), () -> ownerClient.remove(invoice.id(), HttpStatus.SC_NO_CONTENT));
    }

    @Test(groups = {"invoices", "critical"})
    public void Should_HideTheInvoice_When_AnotherCustomerReadsIt() {
        Response refusal = peerClient.getById(invoice.id());

        ErrorDto error = peerClient.readError(refusal, HttpStatus.SC_NOT_FOUND);
        Assert.assertEquals(error.type(), "invoice-not-found", "reason of the refusal");
    }

    @Test(groups = {"invoices", "critical"})
    public void Should_KeepTheAmount_When_AnotherCustomerChangesIt() {
        Response refusal = peerClient.changeAmount(invoice.id(), new BigDecimal("1.00"));

        InvoiceDto unchanged = ownerClient.getById(invoice.id(), HttpStatus.SC_OK);
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(refusal.statusCode(), HttpStatus.SC_NOT_FOUND, "status, with body " + refusal.asString());
        softly.assertEquals(unchanged.amount(), new BigDecimal("100.00"), "amount after the refusal");
        softly.assertAll();
    }

    @Test(groups = {"invoices", "critical"})
    public void Should_KeepTheInvoice_When_AnotherCustomerDeletesIt() {
        Response refusal = peerClient.remove(invoice.id());

        InvoiceDto kept = ownerClient.getById(invoice.id(), HttpStatus.SC_OK);
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(refusal.statusCode(), HttpStatus.SC_NOT_FOUND, "status, with body " + refusal.asString());
        softly.assertEquals(kept, invoice, "invoice after the refusal");
        softly.assertAll();
    }

    @Test(groups = {"invoices", "critical"})
    public void Should_LeaveTheInvoiceOut_When_AnotherCustomerListsTheirs() {
        Set<UUID> listedForOwner = ownerClient.listedIds(HttpStatus.SC_OK);
        Set<UUID> listedForPeer = peerClient.listedIds(HttpStatus.SC_OK);

        SoftAssert softly = new SoftAssert();
        softly.assertTrue(listedForOwner.contains(invoice.id()), "the owner sees the invoice in " + listedForOwner);
        softly.assertFalse(listedForPeer.contains(invoice.id()), "the peer sees the invoice in " + listedForPeer);
        softly.assertAll();
    }
}
```

- The peer calls the client's **raw** overloads (`getById(id)`), which return the response and assert nothing; the owner
  calls the typed ones (`getById(id, HttpStatus.SC_OK)`).
- **`404` or `403` — pin the project's leak policy.** `403` on somebody else's object confirms that it exists; many threat
  models want `404`. Decide per project and assert that one status, never "any 4xx".
- **A refusal that still carries the invoice is still a BOLA.** `readError` reads the body strictly, so any member that is
  not part of the error fails the read, with the body in the message.
- Test every verb that reaches the object. A cross-customer *change* is often worse than a read, and lists, exports and
  nested routes (`/customers/{id}/invoices`) leak as well.

## 3. A named permission

Two clerks share a role and a route; only one holds `invoices:refund`. The route walk lets both through, so the permission
needs its own test, and the state is read back because a refusal that already refunded is the worst case.

```java
@Test(groups = {"invoices", "critical"})
public void Should_KeepTheInvoicePaid_When_TheClerkMayNotRefund() {
    InvoiceDto invoice = invoiceSeeder.seedPaid(new BigDecimal("100.00"));
    cleanup.register("invoice " + invoice.id(), () -> invoiceSeeder.remove(invoice.id()));

    Response refusal = juniorClerkClient.refund(invoice.id());

    InvoiceDto unchanged = juniorClerkClient.getById(invoice.id(), HttpStatus.SC_OK);
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(refusal.statusCode(), HttpStatus.SC_FORBIDDEN, "status, with body " + refusal.asString());
    softly.assertEquals(unchanged.status(), "PAID", "status after the refusal");
    softly.assertAll();
}
```

Here the clerk may see the invoice, so the answer is `403`, not `404`. The refund by the clerk who holds the permission is a
business rule's own test, in the suite of that rule. A service token with a read scope only is the same case
(`test-login-tokens` has the sample).

## 4. Object properties — API3 (mass-assignment & over-read)

A mass-assignment test sends a privileged field the contract does not expose (`ownerId`, `role`) and reads the
object back to prove the server dropped it; an over-read test asserts a sensitive field is absent from the raw
body of a caller who may not see it. For an API3 test, read `references/object-property.md`.

## Anti-patterns

- **A `401` or `403` test per endpoint.** Many tests that say one thing, and the endpoint nobody wrote one for stays open.
  *Fix:* the route walk.
- **Asserting "any 4xx" instead of the policy's exact status.** Hides a `403`-that-leaks-existence when the
  policy is `404`. *Fix:* one status per project, pinned.
- **Checking the status but not the body or the state.** *Fix:* read the error strictly, and read the object back as its owner.
- **No positive control.** A suite that only asserts denials passes even if the endpoint refuses *everyone*. *Fix:* the owner
  creates the object and reads it back in the same test.
- **Rows that hold client calls** (a `@DataProvider` of lambdas). The report shows a lambda's name, and the
  test hides its action. *Fix:* one named test per verb.
- **Reusing one user for everything.** *Fix:* two peers of one role, and one caller per other role and permission.
- **Sharing a mutable object across tests** (one test deletes the invoice another reads). *Fix:* each test creates its own.
- **Minting a token per test / sleeping for auth.** *Fix:* cache per user via `test-login-tokens`.
- **Hardcoding credentials/tokens.** *Fix:* env, read lazily (`System.getenv`).
- **Treating a green access-control suite as "access control is secure."** It covers the rows you wrote;
  business-logic abuse (API6) still needs a manual pentest. *Fix:* say so.
