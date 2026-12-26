# Deep-dive details — `qa-java:api-tests-grpc`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

Contents: The contract + two layers · Client- and bidi-streaming

## The contract + two layers

### 1. Proto — `src/test/proto/user.proto`

The `.proto` is the contract. Codegen produces the messages **and** the stub; tests assert on the **typed
message**, never on bytes.

```protobuf
syntax = "proto3";
package user.v1;
option java_package = "com.example.user.v1";
option java_multiple_files = true;

service UserService {
  rpc GetUser     (GetUserRequest)           returns (User);            // unary (read)
  rpc CreateUser  (CreateUserRequest)        returns (User);            // unary (write)
  rpc DeleteUser  (DeleteUserRequest)        returns (DeleteUserReply); // unary (write)
  rpc DeleteTeam  (DeleteTeamRequest)        returns (DeleteTeamReply); // unary (write), used by the cleanup
  rpc ListUsers   (ListUsersRequest)         returns (stream User);     // server-streaming
  rpc ImportUsers (stream CreateUserRequest) returns (ImportSummary);   // client-streaming
}

message GetUserRequest    { string id = 1; }
message CreateUserRequest { string email = 1; string first_name = 2; string last_name = 3; string team = 4; }
message User              { string id = 1; string email = 2; string first_name = 3; string last_name = 4; string team = 5; }
message DeleteUserRequest { string id = 1; }
message DeleteUserReply   { string id = 1; }
message DeleteTeamRequest { string team = 1; }
message DeleteTeamReply   { int32 deleted = 1; }
message ListUsersRequest  { string team = 1; }
message ImportSummary     { int32 imported = 1; }
```

### 2. Action — `actions/GrpcCallResult.java` + `UserGrpcAction.java`

`GrpcCallResult<T>` is the **uniform outcome** for *any* unary call — it holds the message on `OK` or the
`StatusRuntimeException` (carrying status + trailers) on a failure. The action wraps each RPC so the test never has to `try/catch`.

```java
package com.example.apitests.actions;

import com.google.protobuf.Any;
import com.google.protobuf.InvalidProtocolBufferException;
import com.google.rpc.ErrorInfo;
import io.grpc.Status;
import io.grpc.StatusRuntimeException;
import io.grpc.protobuf.StatusProto;

import java.util.List;

public record GrpcCallResult<T>(T value, StatusRuntimeException failure) {
    public Status.Code code() {
        return failure == null ? Status.Code.OK : failure.getStatus().getCode();
    }

    public T read() {
        if (failure != null) {
            throw new AssertionError("Expected a message, got " + failure.getStatus(), failure);
        }
        return value;
    }

    public ErrorInfo readErrorInfo() {
        List<Any> details = failure == null ? List.of() : StatusProto.fromThrowable(failure).getDetailsList();
        return details.stream()
                .filter(detail -> detail.is(ErrorInfo.class))
                .map(GrpcCallResult::unpack)
                .findFirst()
                .orElseThrow(() -> new AssertionError("No ErrorInfo in the trailers of " + code(), failure));
    }

    private static ErrorInfo unpack(Any detail) {
        try {
            return detail.unpack(ErrorInfo.class);
        } catch (InvalidProtocolBufferException e) {
            throw new AssertionError("Unreadable ErrorInfo: " + detail, e);
        }
    }
}
```

- **`read()` is the gate of a happy path**: any status but `OK` fails the test there, with the code and its description. A refusal is asserted on
  `code()`.
- `StatusProto` decodes the `google.rpc.Status` from the trailers; that class is `com.google.rpc.Status`, not `io.grpc.Status`.

```java
package com.example.apitests.actions;

import io.grpc.Channel;
import io.grpc.ClientInterceptors;
import io.grpc.Metadata;
import io.grpc.StatusRuntimeException;
import io.grpc.stub.AbstractStub;
import io.grpc.stub.MetadataUtils;

import java.util.concurrent.TimeUnit;
import java.util.function.Supplier;

public abstract class GrpcAction {
    private static final Metadata.Key<String> AUTHORIZATION =
            Metadata.Key.of("authorization", Metadata.ASCII_STRING_MARSHALLER);
    private static final long BUDGET_SECONDS = 10;

    protected static Channel signedIn(Channel channel, String token) {
        if (token.isBlank()) {
            return channel;
        }
        Metadata headers = new Metadata();
        headers.put(AUTHORIZATION, "Bearer " + token);
        return ClientInterceptors.intercept(channel, MetadataUtils.newAttachHeadersInterceptor(headers));
    }

    protected static <S extends AbstractStub<S>> S withBudget(S stub) {
        return stub.withDeadlineAfter(BUDGET_SECONDS, TimeUnit.SECONDS);
    }

    protected static <T> GrpcCallResult<T> resultOf(Supplier<T> call) {
        try {
            return new GrpcCallResult<>(call.get(), null);
        } catch (StatusRuntimeException e) {
            return new GrpcCallResult<>(null, e);
        }
    }
}
```

An action holds one identity, given in the constructor; an empty token is the anonymous caller. Every call carries a deadline, so a service that
hangs ends the test in `DEADLINE_EXCEEDED` and not the run. `withBudget` wraps the stub at each call: the deadline counts from that moment.

```java
package com.example.apitests.actions;

import com.example.user.v1.CreateUserRequest;
import com.example.user.v1.DeleteTeamRequest;
import com.example.user.v1.DeleteUserReply;
import com.example.user.v1.DeleteUserRequest;
import com.example.user.v1.GetUserRequest;
import com.example.user.v1.User;
import com.example.user.v1.UserServiceGrpc;
import io.grpc.Channel;

public final class UserGrpcAction extends GrpcAction {
    private final UserServiceGrpc.UserServiceBlockingStub blocking;
    private final UserServiceGrpc.UserServiceStub async;

    public UserGrpcAction(Channel channel, String token) {
        Channel signedIn = signedIn(channel, token);
        this.blocking = UserServiceGrpc.newBlockingStub(signedIn);
        this.async = UserServiceGrpc.newStub(signedIn);
    }

    public GrpcCallResult<User> getUser(String id) {
        return resultOf(() -> withBudget(blocking).getUser(GetUserRequest.newBuilder().setId(id).build()));
    }

    public GrpcCallResult<User> createUser(CreateUserRequest user) {
        return resultOf(() -> withBudget(blocking).createUser(user));
    }

    public GrpcCallResult<DeleteUserReply> deleteUser(String id) {
        return resultOf(() -> withBudget(blocking).deleteUser(DeleteUserRequest.newBuilder().setId(id).build()));
    }

    public void deleteTeam(String team) {
        withBudget(blocking).deleteTeam(DeleteTeamRequest.newBuilder().setTeam(team).build());
    }
}
```

The streaming methods of the same action stand beside their tests: `listEmails` in `SKILL.md`, `importUsers` below. Only the second needs the
`async` stub.

### 3. Test — `tests/UserGrpcTest.java`

Assert `code()` or go through `read()` **first** — that's the gate — then the typed message fields. `BaseGrpcTest` (in `SKILL.md`) owns the
channel, and `UserBuilder` (`qa-java:test-data-builder`) gives each user an email of its own.

```java
package com.example.apitests.tests;

import com.example.apitests.actions.GrpcCallResult;
import com.example.apitests.actions.UserGrpcAction;
import com.example.apitests.builders.UserBuilder;
import com.example.apitests.support.BaseGrpcTest;
import com.example.apitests.support.Env;
import com.example.user.v1.CreateUserRequest;
import com.example.user.v1.User;
import io.grpc.Status;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;

import java.util.UUID;

@Feature("Users")
public class UserGrpcTest extends BaseGrpcTest {
    private UserGrpcAction userAction;
    private String team;

    @BeforeMethod(alwaysRun = true)
    public void startATeam() {
        userAction = new UserGrpcAction(channel, Env.grpcToken());
        team = "team-" + UUID.randomUUID();
        cleanup.register(team, () -> userAction.deleteTeam(team));
    }

    @Test
    public void Should_FreeTheEmail_When_TheUserIsDeleted() {
        CreateUserRequest request = new UserBuilder().inTeam(team).build();
        User first = userAction.createUser(request).read();
        userAction.deleteUser(first.getId()).read();

        User second = userAction.createUser(request).read();

        Assert.assertEquals(second.getEmail(), request.getEmail(), "email of the second account");
    }

    @Test
    public void Should_HideTheUser_When_TheCallerIsFromAnotherCompany() {
        User user = userAction.createUser(new UserBuilder().inTeam(team).build()).read();
        UserGrpcAction otherCompanyAction = new UserGrpcAction(channel, Env.otherCompanyGrpcToken());

        GrpcCallResult<User> result = otherCompanyAction.getUser(user.getId());

        Assert.assertEquals(result.code(), Status.Code.NOT_FOUND, "status for another company's user");
    }
}
```

**No test per RPC for a missing bearer, an unknown id or a blank field.** The last two are the backend's unit tests. The route walk reads an
OpenAPI document, which a gRPC service does not have, so its counterpart is one test over the service: every RPC of the descriptor
(`UserServiceGrpc.getServiceDescriptor().getMethods()`), called without a bearer, answers `UNAUTHENTICATED`.

## Client- and bidi-streaming

The blocking stub can't drive client- or bidi-streaming (the client itself produces a stream). Use the **async
stub** with a `StreamObserver` that completes a future. The call's deadline is the bound: when it passes, gRPC calls `onError`, the future fails
with that status, and `join()` returns. No sleep, no latch, and no second timeout to keep in step with the first.

```java
package com.example.apitests.actions;

import io.grpc.stub.StreamObserver;

import java.util.concurrent.CompletableFuture;

final class SingleAnswer<T> implements StreamObserver<T> {
    private final CompletableFuture<T> answer = new CompletableFuture<>();

    CompletableFuture<T> answer() {
        return answer;
    }

    @Override
    public void onNext(T message) {
        answer.complete(message);
    }

    @Override
    public void onError(Throwable failure) {
        answer.completeExceptionally(failure);
    }

    @Override
    public void onCompleted() {
        answer.completeExceptionally(new AssertionError("The server completed the call without an answer"));
    }
}
```

`onCompleted` changes nothing once `onNext` has completed the future. The method of `UserGrpcAction`:

```java
public ImportSummary importUsers(List<CreateUserRequest> users) {
    SingleAnswer<ImportSummary> summary = new SingleAnswer<>();
    StreamObserver<CreateUserRequest> requests = withBudget(async).importUsers(summary);
    users.forEach(requests::onNext);
    requests.onCompleted();
    return summary.answer().join();
}
```

```java
@Test
public void Should_ImportTheUserOnce_When_TheEmailIsRepeated() {
    CreateUserRequest request = new UserBuilder().inTeam(team).build();

    ImportSummary summary = userAction.importUsers(List.of(request, request));

    Assert.assertEquals(summary.getImported(), 1, "users imported from two lines with one email");
}
```

> Bidi-streaming follows the same shape — interleave `requests.onNext(...)` with messages collected in the observer's `onNext`, and complete the
> future in `onCompleted`. For richer bidi-stream-lifecycle assertions (ordering, mid-stream close codes), cross-link
> `qa-java:realtime-stream-testing` — gRPC streaming and WebSocket/SSE share the drain-then-assert-on-a-bounded-condition discipline.
