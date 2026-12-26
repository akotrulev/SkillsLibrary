# Deep-dive details — `qa-java:api-tests-graphql`

Sections moved out of SKILL.md for on-demand loading. Read what the task needs.

Contents: Three layers

## Three layers

### 1. Operation — `operations/UserOperations.java`

Operations are **parameterized documents**: variable values travel in a separate `variables` record in the request body, **never interpolated into
the query string** (interpolation invites injection and defeats server-side query caching / APQ). `uniqueGetUser` is for the persisted-query tests
only, which need a query the server has never seen.

```java
package com.example.apitests.operations;

import java.util.UUID;

public final class UserOperations {
    public static final String GET_USER = """
            query GetUser($id: ID!) {
              user(id: $id) {
                id
                email
                firstName
                lastName
              }
            }
            """;

    public static final String CREATE_USER = """
            mutation CreateUser($input: CreateUserInput!) {
              createUser(input: $input) {
                id
                email
                firstName
                lastName
              }
            }
            """;

    public static final String DELETE_USER = """
            mutation DeleteUser($id: ID!) {
              deleteUser(id: $id)
            }
            """;

    private UserOperations() {
    }

    public static String uniqueGetUser() {
        String name = "GetUser" + UUID.randomUUID().toString().replace("-", "");
        return "query " + name + "($id: ID!) { user(id: $id) { id email firstName lastName } }";
    }
}
```

### 2. Client — `clients/GraphQLBaseClient.java` + `UserGraphQLClient.java`

`execute` POSTs `{ query, variables }` and **always returns the raw `GraphQLResponse<T>`** — it never throws on a GraphQL error, because the test
decides whether errors are expected. What it does throw on is a body that is not an envelope, with the body in the message. An empty body, as
middleware sends with a `401`, leaves the status for the test to read. `BaseApiClient` is the one of
[`test-shapes`](../../../test-shapes/SKILL.md): its `spec()` carries the token and the report, its `MAPPER` fails on an unknown field.

```java
package com.example.apitests.clients;

import com.example.apitests.models.GraphQLEnvelope;
import com.example.apitests.models.GraphQLError;
import com.example.apitests.models.GraphQLRequest;
import com.example.apitests.models.GraphQLResponse;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JavaType;
import io.restassured.http.ContentType;
import io.restassured.response.Response;

import java.util.List;

public abstract class GraphQLBaseClient extends BaseApiClient {
    private static final String GRAPHQL_PATH = "/graphql";

    protected GraphQLBaseClient(String token) {
        super(token);
    }

    protected <T> GraphQLResponse<T> execute(String query, Record variables, Class<T> dataType) {
        return send(new GraphQLRequest(query, variables, null), dataType);
    }

    protected <T> GraphQLResponse<T> send(GraphQLRequest request, Class<T> dataType) {
        Response response = spec().contentType(ContentType.JSON).body(request).post(GRAPHQL_PATH);
        String body = response.asString();
        GraphQLEnvelope<T> envelope = body.isEmpty() ? new GraphQLEnvelope<>(null, null) : readEnvelope(body, dataType);
        List<GraphQLError> errors = envelope.errors() == null ? List.of() : envelope.errors();
        return new GraphQLResponse<>(response.statusCode(), envelope.data(), errors);
    }

    private static <T> GraphQLEnvelope<T> readEnvelope(String body, Class<T> dataType) {
        JavaType type = MAPPER.getTypeFactory().constructParametricType(GraphQLEnvelope.class, dataType);
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new AssertionError(
                    "No GraphQL envelope of " + dataType.getSimpleName() + ": " + e.getMessage() + "\nPayload: " + body, e);
        }
    }
}
```

`constructParametricType` tells Jackson what `T` is. `MAPPER.readValue(body, GraphQLEnvelope.class)` compiles too, and hands back a `LinkedHashMap`
as `data`, which fails with a `ClassCastException` in the test.

The client holds one identity, given in the constructor; an empty token is the anonymous caller.

```java
package com.example.apitests.clients;

import com.example.apitests.models.CreateUserData;
import com.example.apitests.models.CreateUserInput;
import com.example.apitests.models.CreateUserVariables;
import com.example.apitests.models.DeleteUserData;
import com.example.apitests.models.GetUserData;
import com.example.apitests.models.GraphQLResponse;
import com.example.apitests.models.UserIdVariables;
import com.example.apitests.operations.UserOperations;

public final class UserGraphQLClient extends GraphQLBaseClient {
    public UserGraphQLClient(String token) {
        super(token);
    }

    public GraphQLResponse<GetUserData> getUser(String id) {
        return execute(UserOperations.GET_USER, new UserIdVariables(id), GetUserData.class);
    }

    public GraphQLResponse<CreateUserData> createUser(CreateUserInput input) {
        return execute(UserOperations.CREATE_USER, new CreateUserVariables(input), CreateUserData.class);
    }

    public GraphQLResponse<DeleteUserData> deleteUser(String id) {
        return execute(UserOperations.DELETE_USER, new UserIdVariables(id), DeleteUserData.class);
    }
}
```

### 3. Models — `models/`

Records, one per file. The request leaves out what it does not carry: a query without a hash, or a hash without its query.

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonInclude;
import com.fasterxml.jackson.annotation.JsonProperty;

@JsonInclude(JsonInclude.Include.NON_NULL)
public record GraphQLRequest(
        @JsonProperty("query") String query,
        @JsonProperty("variables") Record variables,
        @JsonProperty("extensions") RequestExtensions extensions
) {
}
```

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;
import org.apache.commons.codec.digest.DigestUtils;

public record RequestExtensions(@JsonProperty("persistedQuery") PersistedQuery persistedQuery) {
    public static RequestExtensions persisted(String query) {
        return new RequestExtensions(new PersistedQuery(1, DigestUtils.sha256Hex(query)));
    }

    public record PersistedQuery(@JsonProperty("version") int version, @JsonProperty("sha256Hash") String sha256Hash) {
    }
}
```

`DigestUtils` is Commons Codec, which RestAssured brings.

`GraphQLEnvelope` is the body as it arrives, `GraphQLResponse` is what the client hands the test, with the HTTP status folded in. The envelope
types ignore unknown fields, because the GraphQL spec lets a server add `extensions` and `locations` that no test selects. The `*Data` records do
not: the selection set names every field the response may hold, so the strict mapper stands.

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonIgnoreProperties;
import com.fasterxml.jackson.annotation.JsonProperty;

import java.util.List;

@JsonIgnoreProperties(ignoreUnknown = true)
public record GraphQLEnvelope<T>(
        @JsonProperty("data") T data,
        @JsonProperty("errors") List<GraphQLError> errors
) {
}
```

```java
package com.example.apitests.models;

import java.util.List;

public record GraphQLResponse<T>(int status, T data, List<GraphQLError> errors) {
    public T readData() {
        if (data == null || !errors.isEmpty()) {
            throw new AssertionError("Expected data without errors, got " + status + ": " + errors);
        }
        return data;
    }

    public GraphQLError readError() {
        if (errors.size() != 1) {
            throw new AssertionError("Expected one error, got " + errors.size() + " and " + status + ": " + errors);
        }
        return errors.getFirst();
    }
}
```

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonIgnoreProperties;
import com.fasterxml.jackson.annotation.JsonProperty;

import java.util.List;
import java.util.stream.Collectors;

@JsonIgnoreProperties(ignoreUnknown = true)
public record GraphQLError(
        @JsonProperty("message") String message,
        @JsonProperty("path") List<Object> path,
        @JsonProperty("extensions") Extensions extensions
) {
    public String code() {
        return extensions == null ? "" : extensions.code();
    }

    public String field() {
        return path == null ? "" : path.stream().map(String::valueOf).collect(Collectors.joining("."));
    }

    @JsonIgnoreProperties(ignoreUnknown = true)
    public record Extensions(@JsonProperty("code") String code) {
    }
}
```

- **`readData()` is the gate of a happy path**: errors, or no data, fail the test there, with every error in the message. `readError()` is the
  gate of a refusal.
- A `path` mixes field names and list indexes, so its items are of type `Object`; `field()` joins them (`users.0.email`).

The per-operation records model the **selection set**, no more. `user` may be `null` (a user that is not there is `null` plus an error); a
mutation's payload is not nullable in the schema, so a refused mutation makes the whole of `data` null:

```java
public record User(
        @JsonProperty("id") String id,
        @JsonProperty("email") String email,
        @JsonProperty("firstName") String firstName,
        @JsonProperty("lastName") String lastName
) {
}

public record GetUserData(@JsonProperty("user") User user) {
}

public record CreateUserData(@JsonProperty("createUser") User createUser) {
}

public record DeleteUserData(@JsonProperty("deleteUser") String deleteUser) {
}
```

What the operations take, the variables record named for what it holds:

```java
public record CreateUserInput(
        @JsonProperty("email") String email,
        @JsonProperty("firstName") String firstName,
        @JsonProperty("lastName") String lastName
) {
}

public record CreateUserVariables(@JsonProperty("input") CreateUserInput input) {
}

public record UserIdVariables(@JsonProperty("id") String id) {
}
```

### 4. Test — `tests/UserGraphQLTest.java`

`BaseApiTest`, `cleanup` and `TokenProvider` are those of [`test-shapes`](../../../test-shapes/SKILL.md). The status is asserted, `200` for a refusal
too, but the **envelope** is the gate.

```java
package com.example.apitests.tests;

import com.example.apitests.clients.TokenProvider;
import com.example.apitests.clients.UserGraphQLClient;
import com.example.apitests.models.CreateUserData;
import com.example.apitests.models.CreateUserInput;
import com.example.apitests.models.GraphQLError;
import com.example.apitests.models.GraphQLResponse;
import com.example.apitests.models.User;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.util.UUID;

@Feature("Users")
public class UserGraphQLTest extends BaseApiTest {
    private UserGraphQLClient userClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        userClient = new UserGraphQLClient(new TokenProvider().tokenFor(TokenProvider.OLGA));
    }

    @Test
    public void Should_RefuseTheAccount_When_TheEmailIsTaken() {
        CreateUserInput input = new CreateUserInput("neo-" + UUID.randomUUID() + "@example.com", "Thomas", "Anderson");
        User owner = userClient.createUser(input).readData().createUser();
        cleanup.register("user " + owner.id(), () -> userClient.deleteUser(owner.id()).readData());

        GraphQLResponse<CreateUserData> refusal = userClient.createUser(input);

        GraphQLError error = refusal.readError();
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(refusal.status(), HttpStatus.SC_OK, "status of a refused mutation");
        softly.assertEquals(error.code(), "EMAIL_TAKEN", "reason of the refusal");
        softly.assertEquals(error.field(), "createUser", "field that failed");
        softly.assertNull(refusal.data(), "payload of a refused mutation");
        softly.assertAll();
    }

    @Test
    public void Should_FreeTheEmail_When_TheUserIsDeleted() {
        CreateUserInput input = new CreateUserInput("neo-" + UUID.randomUUID() + "@example.com", "Thomas", "Anderson");
        User first = userClient.createUser(input).readData().createUser();
        userClient.deleteUser(first.id()).readData();

        User second = userClient.createUser(input).readData().createUser();
        cleanup.register("user " + second.id(), () -> userClient.deleteUser(second.id()).readData());

        Assert.assertEquals(second.email(), input.email(), "email of the second account");
    }
}
```

### Who may call

- **No test per operation for a missing token, and none for an unknown id or a blank field**: the backend's unit tests hold the last two, and one
  endpoint needs one anonymous test. The route walk sees a GraphQL API as a single route, so it says nothing about the fields behind it.
- **That one test pins how your server refuses**, the one place a GraphQL response legitimately varies its HTTP status: middleware may answer
  `401` before any resolver runs, or the schema answers `200` with `UNAUTHENTICATED` in `errors[]`. Assert the one your server does, never both
  behind a branch.
- **Whose data and which permission** keep tests of their own, one per decision, since every field can hold one: the partial response in
  `SKILL.md` is such a test.
