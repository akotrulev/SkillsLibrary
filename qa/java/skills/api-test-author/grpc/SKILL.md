---
name: api-tests-grpc
description: Use when writing black-box gRPC API tests in Java (grpc-java + TestNG) against a proto-defined service. Triggers "write a gRPC test for RPC X". Not for REST (api-tests).
disable-model-invocation: true
---

# QA — gRPC API Test Writer (Java 21 / grpc-java + TestNG)

Scaffolds black-box API tests in Java against a deployed **gRPC** service. It completes the `api-test-author`
**protocol trio** — REST (`qa-java:api-tests`, HTTP+JSON, status-driven) → GraphQL
(`qa-java:api-tests-graphql`, one HTTP 200 carrying a `{ data, errors }` envelope) → **gRPC (this skill,
proto-defined HTTP/2 binary Protobuf, result carried in the gRPC `status`)**. Three protocols, three places the
result lives, one family. It reuses the **(contract) + Action + Test** layering of the REST/GraphQL siblings, but
the contract is the **`.proto`** (codegen the messages + stub) and the assertion targets the **typed message +
the gRPC status**, never an HTTP status code.

> **The discipline this skill encodes** — four ideas that separate a correct gRPC test from a REST/GraphQL reflex:
>
> 1. **There is no HTTP status — the result lives in the gRPC `status` (code + message + details).** Success is
>    `Status.OK`; a failure is the right `Status.Code` (`NOT_FOUND` / `INVALID_ARGUMENT` / `UNAUTHENTICATED` /
>    `PERMISSION_DENIED` / `DEADLINE_EXCEEDED` / …). This is the gRPC analogue of the GraphQL `errors` envelope and
>    the REST HTTP status: *where the outcome lives*. The generated **blocking stub throws
>    `StatusRuntimeException` on any non-OK status** — so the call is **wrapped to return a `GrpcCallResult<T>`
>    that holds the message OR the status**, and the test decides whether a non-OK status was expected (the gRPC
>    analogue of the GraphQL "client never throws — return the raw envelope").
> 2. **For rich errors, assert the `google.rpc.Status` details + trailing metadata, not just the code.** The
>    `Status.Code` is the gate; servers attach a structured **`google.rpc.Status`** with `ErrorInfo` /
>    `BadRequest` details (the `error_details` payload) and other **trailing metadata** carrying the "why". Assert
>    those — they are the gRPC analogue of the GraphQL `extensions.code` + `path`.
> 3. **Assert on the typed generated message — never hand-parse bytes.** The `.proto` is the contract; codegen the
>    messages + stub; assert on the **typed message fields** (`response.getEmail()`). A gRPC test never touches the
>    wire bytes — that's the GraphQL "query-shaped typed `data`" analogue, and the messages are the DTO
>    (`qa-java:api-models`).
> 4. **Pick the RPC type deliberately — unary / server- / client- / bidi-streaming each test differently.** A
>    **unary** call asserts the message + status. A **server-streaming** call **drains the response stream into a
>    buffer, then asserts the sequence** — a *bounded condition-wait* (the server's `onCompleted` + a deadline),
>    **never a `Thread.sleep`** → it reuses `qa-java:realtime-stream-testing`'s drain-then-assert discipline. A
>    **client-streaming** call sends a stream of requests → one response. **Bidi-streaming** interleaves both (the
>    async stub, bounded by the call's deadline).

What gets a test is the rule file `qa-java.md`'s; what a finished test looks like is [`test-shapes`](../../test-shapes/SKILL.md).

## Decision matrix — RPC type / scenario → test shape

| RPC / scenario | What you're proving | Test shape |
|----------------|---------------------|------------|
| **Unary** (req→resp) | The right message comes back | `stub.getUser(req)` via the wrapper → `result.read()` → assert message fields |
| **Unary — gone or not yours** | A deleted or another caller's record stays hidden | wrapper catches `StatusRuntimeException` → `result.code()` is `NOT_FOUND` / `PERMISSION_DENIED` |
| **Unary — rich error** | The structured "why" is correct | assert `Status.Code` **and** the `ErrorInfo` of the `google.rpc.Status` (reason, domain) |
| **Unary — write** | The change happened and persisted | call the mutating RPC → assert the payload → **round-trip a read RPC** → assert the new state |
| **Server-streaming** (req→stream) | The right sequence of messages arrives | drain the `Iterator<T>` into a `List` (bounded by `onCompleted` + a deadline) → assert size + order + values |
| **Client-streaming** (stream→resp) | The aggregate response is right | async stub: send N requests via `requestObserver` → `onCompleted()` → the one response, as a `CompletableFuture` |
| **Bidi-streaming** (stream↔stream) | Interleaved exchange works | async stub: send + collect until the server completes; assert the received sequence → also `qa-java:realtime-stream-testing` |
| **Deadline** | The service gives up on a slow dependency | stage the delay → `DEADLINE_EXCEEDED` + the service's own `ErrorInfo` reason |
| **Auth** | No RPC answers a caller without credentials | one test over every RPC of the service, without the bearer → `UNAUTHENTICATED` |

## Stack

- Java 21, Gradle (Kotlin DSL)
- **grpc-java** — `io.grpc:grpc-netty-shaded` (transport), `io.grpc:grpc-protobuf`, `io.grpc:grpc-stub`
- **TestNG** (`org.testng:testng`) — the global default Java runner
- **`com.google.protobuf` Gradle plugin** (`protobuf-gradle-plugin`) — codegen the messages + stubs from `.proto`
- **`proto-google-common-protos`** + `io.grpc:grpc-protobuf` for `google.rpc.Status` rich-error details
- TestNG's `Assert` and `SoftAssert`, the message naming the subject; **Allure TestNG** for reporting
- Layout: `src/test/proto/` (the `.proto` contract); packages `actions` (stub wrappers) and `tests` under `src/test/java/com/example/apitests/`

```kotlin
// build.gradle.kts (excerpt)
plugins {
    java
    id("com.google.protobuf") version "0.10.1"
}
dependencies {
    testImplementation("io.grpc:grpc-netty-shaded:1.86.0")
    testImplementation("io.grpc:grpc-protobuf:1.86.0")
    testImplementation("io.grpc:grpc-stub:1.86.0")
    testImplementation("com.google.protobuf:protobuf-java:4.37.1")
    testImplementation("com.google.api.grpc:proto-google-common-protos:2.85.0")
    testImplementation("org.testng:testng:7.12.0")
}
protobuf {
    protoc { artifact = "com.google.protobuf:protoc:4.37.1" }
    plugins { create("grpc") { artifact = "io.grpc:protoc-gen-grpc-java:1.86.0" } }
    generateProtoTasks { all().configureEach { plugins { create("grpc") } } }
}
```

> **Why wrap the blocking stub instead of calling it directly?** The generated blocking stub **throws
> `StatusRuntimeException` the moment the server returns a non-OK status**. If a test calls the stub directly, the
> *failure path* (idea #1) becomes `assertThrows` plumbing and the *success* and *failure* assertions look nothing
> alike. A black-box test needs to assert on **either** outcome uniformly. So the canonical wrapper invokes the
> RPC, catches `StatusRuntimeException`, and returns a `GrpcCallResult<T>` holding **the message OR the status +
> trailers** — never letting the throw escape into the assertion path. This is the exact gRPC analogue of the
> GraphQL skill's thin client that *never throws on `errors` and returns the raw envelope*.

## Deep-dive reference

These sections live in `references/details.md` — **read it when the task touches them**: **The contract + two layers**; **Client- and bidi-streaming** (an RPC that sends a stream).

## Rich error details — assert `ErrorInfo`, not just the code (idea #2)

`Status.Code` is the gate, but a well-built server attaches a **`google.rpc.Status`** with typed details
(`ErrorInfo`, `BadRequest`, `QuotaFailure`, …) in the **trailing metadata** — the structured "why". `readErrorInfo()` of
the call result reads it with `StatusProto`. This is the gRPC analogue of asserting the GraphQL `extensions.code` + `path`.

```java
@Test
public void Should_RefuseTheAccount_When_TheEmailIsTaken() {
    CreateUserRequest request = new UserBuilder().inTeam(team).build();
    userAction.createUser(request).read();

    GrpcCallResult<User> refusal = userAction.createUser(request);

    ErrorInfo error = refusal.readErrorInfo();
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(refusal.code(), Status.Code.ALREADY_EXISTS, "status of the refusal");
    softly.assertEquals(error.getReason(), "EMAIL_TAKEN", "reason of the refusal");
    softly.assertEquals(error.getDomain(), "user.example.com", "service that gave the reason");
    softly.assertAll();
}
```

## Unary write — assert the payload, then round-trip the read (idea #4)

A mutating RPC returns a payload, but the payload alone doesn't prove the write **persisted**. Read the state back with the read RPC.

```java
@Test
public void Should_HideTheUser_When_ItIsDeleted() {
    User user = userAction.createUser(new UserBuilder().inTeam(team).build()).read();

    userAction.deleteUser(user.getId()).read();

    GrpcCallResult<User> readBack = userAction.getUser(user.getId());
    Assert.assertEquals(readBack.code(), Status.Code.NOT_FOUND, "status of the deleted user");
}
```

What a test creates sits in a team of its own, and `cleanup` deletes the team after the test. Nothing there catches: a cleanup that fails, fails loudly.

## Server-streaming — drain the stream, then assert (idea #4, bounded-wait not sleep)

A server-streaming RPC pushes a *sequence* of messages and then completes. The blocking stub hands back an
`Iterator<T>`; **draining it blocks until the server calls `onCompleted`** (or the deadline trips) — a *bounded
condition-wait*, **never a `Thread.sleep`**. The action drains it and returns the values the test compares. This is the
same drain-then-assert discipline as `qa-java:realtime-stream-testing`.

```java
public List<String> listEmails(String team) {
    ListUsersRequest request = ListUsersRequest.newBuilder().setTeam(team).build();
    List<String> emails = new ArrayList<>();
    withBudget(blocking).listUsers(request).forEachRemaining(user -> emails.add(user.getEmail()));
    return emails;
}
```

```java
@Test
public void Should_StreamTheTeamsUsersOnly_When_ATeamIsListed() {
    User ana = userAction.createUser(new UserBuilder().inTeam(team).build()).read();
    User boris = userAction.createUser(new UserBuilder().inTeam(team).build()).read();

    List<String> emails = userAction.listEmails(team);

    Assert.assertEqualsNoOrder(emails, List.of(ana.getEmail(), boris.getEmail()), "users streamed for " + team);
}
```

> The bound is the server's `onCompleted` plus the **deadline** that `withBudget` sets — not a timer you guessed. A stream
> that never completes ends as `DEADLINE_EXCEEDED` instead of hanging the suite.

## Deadlines — the sanctioned bounded-wait

A **deadline** is gRPC's first-class timeout, and the *only* sanctioned way to bound a slow call — there is no
`Thread.sleep` anywhere in these tests. `withBudget` puts one on every call.

A test that sets a short deadline and asserts `DEADLINE_EXCEEDED` proves the gRPC library, since the client gives up by itself. The rule worth a
test is the service's own: how long it waits for what it depends on. The delay is staged in the stub of the dependency
(`qa-java:failure-injection-testing`), and the `ErrorInfo` tells the service's answer from the client's own timeout, which has none:

```java
@AfterMethod(alwaysRun = true)
public void resetTheDirectory() {
    directoryStub.reset();
}

@Test
public void Should_GiveUpOnTheAccount_When_TheDirectoryIsSlow() {
    directoryStub.delayAnswers(Duration.ofSeconds(30));

    GrpcCallResult<User> result = userAction.createUser(new UserBuilder().inTeam(team).build());

    Assert.assertEquals(result.readErrorInfo().getReason(), "DIRECTORY_TIMEOUT", "reason given by the service");
    Assert.assertEquals(result.code(), Status.Code.DEADLINE_EXCEEDED, "status of the abandoned call");
}
```

The stub is reset in a hook of its own and not through `cleanup`, which keeps what a failed test registered: the delay would then stay for the next test.

## Standing the service up — Testcontainers + the channel lifecycle

The channel points at the service under test, stood up via Testcontainers. The `BaseGrpcTest`
opens one `ManagedChannel` for the class and shuts it down after — no per-test channel churn.

```java
package com.example.apitests.support;

import io.grpc.ManagedChannel;
import io.grpc.netty.shaded.io.grpc.netty.NettyChannelBuilder;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;

import java.util.concurrent.TimeUnit;

public abstract class BaseGrpcTest extends BaseApiTest {
    protected ManagedChannel channel;

    @BeforeClass(alwaysRun = true)
    public void openChannel() {
        channel = NettyChannelBuilder.forTarget(Env.grpcTarget()).usePlaintext().build();
    }

    @AfterClass(alwaysRun = true)
    public void closeChannel() throws InterruptedException {
        channel.shutdownNow().awaitTermination(5, TimeUnit.SECONDS);
    }
}
```

`BaseApiTest`, its `cleanup` and `Env` are those of [`test-shapes`](../../test-shapes/SKILL.md); `Env` gains `grpcTarget()`, `grpcToken()` and
`otherCompanyGrpcToken()`. `usePlaintext()` is for a local service only.

## Anti-patterns

- **Looking for an HTTP status code.** gRPC has none in the application sense — the outcome is the gRPC
  `Status.Code`. *Fix:* assert `result.code()`, never a 200/404.
- **Calling the blocking stub directly and letting `StatusRuntimeException` fly.** The failure path becomes
  `assertThrows` plumbing and looks nothing like the success path. *Fix:* the wrapper catches it and returns a
  `GrpcCallResult<T>` the test asserts on uniformly.
- **Asserting only the `Status.Code` on a rich error.** "An `ALREADY_EXISTS` happened" is not the contract. *Fix:*
  read the `ErrorInfo` with `readErrorInfo()` and assert its reason and domain.
- **`Thread.sleep` to wait for a stream.** Banned by CLAUDE.md and unnecessary. *Fix:* drain the `Iterator` (it
  blocks until `onCompleted`), or complete a `CompletableFuture` from the observer.
- **A call without a deadline.** A hung server hangs the whole suite, and a future or latch waits with it. *Fix:* every call goes
  through `withBudget`.
- **A deadline set once, on the stub in the constructor.** `withDeadlineAfter` counts from that moment, so every call after the first ten seconds
  fails. *Fix:* set it per call, as `withBudget` does.
- **Hand-parsing the response bytes / using a dynamic `Struct`.** *Fix:* assert on the typed generated message;
  the `.proto` is the contract. Model/generate messages via `qa-java:api-models`.
- **Trusting a write RPC's echoed payload as proof of persistence.** *Fix:* round-trip a read RPC and assert state.
- **Re-using one channel per test method (or never shutting it down).** *Fix:* one `ManagedChannel` per class in
  `@BeforeClass`, `shutdownNow().awaitTermination(...)` in `@AfterClass(alwaysRun = true)`.
- **Hardcoding the target / committing the token.** *Fix:* `Env`, read lazily, never logged;
  bearer via `qa-java:test-login-tokens`. Reaching for this skill for **load** → `qa-java:load-testing`; for
  a **Protobuf contract** → `qa-java:api-contract-testing`.

## Examples

**Composing with the protocol-trio siblings.** REST `generator` is status-driven over HTTP+JSON; GraphQL ``api-test-author/graphql`` is
one HTTP 200 carrying `{ data, errors }`; gRPC is proto/HTTP2 with the result in the `status`. All three share the
**Action + Test** spine and the "wrap the call so the test asserts success *or* failure uniformly" move (the gRPC
`GrpcCallResult` is the GraphQL raw-envelope analogue). Only the transport, the codegen, and where-the-result-lives
differ.
