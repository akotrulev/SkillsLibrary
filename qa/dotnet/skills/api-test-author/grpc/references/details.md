# Deep-dive details — `qa-dotnet:api-tests-grpc`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

## The contract + two layers

### 1. Proto — `Protos/user.proto`

The `.proto` is the contract. `Grpc.Tools` codegen produces the messages **and** the client; tests assert on the
**typed message**, never on bytes.

```protobuf
syntax = "proto3";
package user.v1;
option csharp_namespace = "Example.User.V1";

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

### 2. Action — `Actions/GrpcCallResult.cs` + `UserGrpcAction.cs`

`GrpcCallResult<T>` is the **uniform outcome** for *any* unary call — it holds the message on `OK` or the
`RpcException` (carrying status + trailers) on a failure. The action wraps each RPC so the test never has to
`try/catch`.

```csharp
using Google.Rpc;
using Grpc.Core;

namespace Tests.Actions;

public sealed record GrpcCallResult<T>(T? Value, RpcException? Exception) where T : class
{
    public StatusCode Code => Exception?.StatusCode ?? StatusCode.OK;

    public T Read() => Value
        ?? throw new InvalidOperationException($"Expected a message, got {Code}: {Exception?.Status.Detail}");

    public ErrorInfo ReadErrorInfo() => Exception?.GetRpcStatus()?.GetDetail<ErrorInfo>()
        ?? throw new InvalidOperationException($"No ErrorInfo in the trailers of {Code}: {Exception?.Status.Detail}");
}
```

- **`Read()` is the gate of a happy path**: any status but `OK` fails the test there, with the code and its detail. A refusal is asserted on `Code`.
- `GetRpcStatus()` decodes the `google.rpc.Status` from the trailers. It is an extension of the package `Grpc.StatusProto` in the namespace
  `Grpc.Core`; there is no `Grpc.StatusProto` namespace to import. `GetDetail<T>()` comes with `Google.Api.CommonProtos`.

```csharp
using Grpc.Core;

namespace Tests.Actions;

public abstract class GrpcAction(string token)
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    protected CallOptions Options()
    {
        Metadata headers = [];
        if (token.Length > 0)
        {
            headers.Add("authorization", $"Bearer {token}");
        }

        return new CallOptions(headers, deadline: DateTime.UtcNow + Budget);
    }

    protected static async Task<GrpcCallResult<T>> ResultOfAsync<T>(AsyncUnaryCall<T> call) where T : class
    {
        try
        {
            return new GrpcCallResult<T>(await call, null);
        }
        catch (RpcException e)
        {
            return new GrpcCallResult<T>(null, e);
        }
    }
}
```

An action holds one identity, given in the constructor; an empty token is the anonymous caller. Every call carries a deadline, so a service that
hangs ends the test in `DeadlineExceeded` and not the run.

```csharp
using Example.User.V1;
using Grpc.Net.Client;

namespace Tests.Actions;

public sealed class UserGrpcAction(GrpcChannel channel, string token) : GrpcAction(token)
{
    private readonly UserService.UserServiceClient _client = new(channel);

    public Task<GrpcCallResult<User>> GetUserAsync(string id) =>
        ResultOfAsync(_client.GetUserAsync(new GetUserRequest { Id = id }, Options()));

    public Task<GrpcCallResult<User>> CreateUserAsync(CreateUserRequest user) =>
        ResultOfAsync(_client.CreateUserAsync(user, Options()));

    public Task<GrpcCallResult<DeleteUserReply>> DeleteUserAsync(string id) =>
        ResultOfAsync(_client.DeleteUserAsync(new DeleteUserRequest { Id = id }, Options()));

    public async Task DeleteTeamAsync(string team) =>
        await _client.DeleteTeamAsync(new DeleteTeamRequest { Team = team }, Options());
}
```

The streaming methods of the same action are in `SKILL.md`, each beside its test.

### 3. Test — `Tests/UserGrpcTests.cs`

Assert `Code` or go through `Read()` **first** — that's the gate — then the typed message fields. Tests are `async Task` — **async all the way,
no `.Result`/`.Wait()`**. `BaseGrpcTest` (in `SKILL.md`) owns the channel, and `UserBuilder` (`qa-dotnet:test-data-builder`) gives each user an
email of its own.

```csharp
using Allure.NUnit.Attributes;
using Example.User.V1;
using Grpc.Core;
using NUnit.Framework;
using Tests.Actions;
using Tests.Builders;

namespace Tests;

[AllureFeature("Users")]
public sealed class UserGrpcTests : BaseGrpcTest
{
    private UserGrpcAction _userAction = null!;
    private string _team = string.Empty;

    [SetUp]
    public void StartATeam()
    {
        _userAction = new UserGrpcAction(Channel, Env.GrpcToken);
        _team = $"team-{Guid.NewGuid():N}";
        Cleanup.Register(() => _userAction.DeleteTeamAsync(_team));
    }

    [Test]
    public async Task Should_FreeTheEmail_When_TheUserIsDeleted()
    {
        CreateUserRequest request = new UserBuilder().InTeam(_team).Build();
        User first = (await _userAction.CreateUserAsync(request)).Read();
        (await _userAction.DeleteUserAsync(first.Id)).Read();

        User second = (await _userAction.CreateUserAsync(request)).Read();

        Assert.That(second.Email, Is.EqualTo(request.Email), "email of the second account");
    }

    [Test]
    public async Task Should_HideTheUser_When_TheCallerIsFromAnotherCompany()
    {
        User user = (await _userAction.CreateUserAsync(new UserBuilder().InTeam(_team).Build())).Read();
        UserGrpcAction otherCompanyAction = new(Channel, Env.OtherCompanyGrpcToken);

        GrpcCallResult<User> result = await otherCompanyAction.GetUserAsync(user.Id);

        Assert.That(result.Code, Is.EqualTo(StatusCode.NotFound), "status for another company's user");
    }
}
```

**No test per RPC for a missing bearer, an unknown id or a blank field.** The last two are the backend's unit tests. The route walk reads an
OpenAPI document, which a gRPC service does not have, so its counterpart is one test over the service: every RPC of the descriptor
(`UserService.Descriptor.Methods`), called without a bearer, answers `Unauthenticated`.
