---
name: api-contract-testing
description: Use when setting up consumer-driven contract tests with Pact in a .NET service (PactNet). Triggers "set up Pact". Not for one API's own tests (api-tests).
disable-model-invocation: true
---

# QA — Contract Testing with Pact (.NET / PactNet)

Wires Pact V4 into a .NET service via **PactNet v5+** for consumer-driven contract testing with NUnit. Covers the consumer test, provider verification, state handlers, and CI publish. Load `qa/_shared/contract-testing-pact` for the Broker model, matchers reference, and `can-i-deploy` gate that are shared across all stacks.

## Stack

- **Runtime**: .NET 10 (net8/9 supported — match the service's TFM)
- **Test runner**: NUnit 4.x
- **Pact lib**: `PactNet` v5+ (`PactNet.Output.Xunit` not required for NUnit; the core lib is runner-agnostic)
- **Broker CLI**: `pactfoundation/pact-cli:latest` (containerized — language-independent)

Project layout:

```
src/
├── CartService/                       ← consumer
│   └── CartService.csproj
└── OrdersService/                     ← provider
    └── OrdersService.csproj
tests/
├── CartService.ContractTests/         ← consumer tests
│   ├── CartService.ContractTests.csproj
│   ├── OrdersConsumerTests.cs
│   └── pacts/                         ← generated, gitignored
└── OrdersService.ContractTests/       ← provider verification
    ├── OrdersService.ContractTests.csproj
    └── OrdersProviderTests.cs
```

`pacts/` is generated output — `.gitignore` it. The Broker is the source of truth.

## Consumer test (NUnit)

```csharp
using System.Net;
using PactNet;
using PactNet.Matchers;
using NUnit.Framework;

namespace CartService.ContractTests;

public sealed class OrdersConsumerTests
{
    private IPactBuilderV4 _pact = null!;

    [OneTimeSetUp]
    public void DefineThePact()
    {
        _pact = Pact.V4("cart-service", "orders-service", new PactConfig
        {
            PactDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "pacts"),
            LogLevel = PactLogLevel.Information,
        }).WithHttpInteractions();
    }

    [Test]
    public async Task Should_ReadTheOrder_When_TheProviderAnswersAsAgreed()
    {
        _pact
            .UponReceiving("a request for order 123")
            .Given("order 123 exists for customer cus_alice")
            .WithRequest(HttpMethod.Get, "/orders/123")
            .WithHeader("Accept", "application/json")
            .WillRespond()
            .WithStatus(HttpStatusCode.OK)
            .WithHeader("Content-Type", "application/json; charset=utf-8")
            .WithJsonBody(new
            {
                id         = Match.Type("123"),
                customerId = Match.Type("cus_alice"),
                status     = Match.Regex("paid", "^(pending|paid|cancelled|refunded)$"),
                totalMinor = Match.Integer(9999),
                currency   = Match.Regex("EUR", "^[A-Z]{3}$"),
            });

        await _pact.VerifyAsync(async context =>
        {
            OrdersClient ordersClient = new(context.MockServerUri);
            OrderDto order = await ordersClient.GetOrderAsync("123");
            Assert.That(order, Is.EqualTo(new OrderDto("123", "cus_alice", "paid", 9999, "EUR")), "order read from the agreed answer");
        });
    }
}
```

- `OrdersClient` is the **production** client of the cart service. The test proves that it can read the agreed answer, so it compares every
  field that client maps.
- Assert **types** with `Match.Type` / `Match.Integer` / `Match.Regex` — not exact values, except where the contract truly requires a specific value (e.g. status enum).
- `Given(...)` names a provider state — the provider implements a handler for that name.
- `VerifyAsync` boots the in-process mock, runs the callback against `context.MockServerUri`, then writes the pact file under `PactDir` on success.

## Provider verification (NUnit)

```csharp
using Microsoft.Extensions.Hosting;
using PactNet.Verifier;
using NUnit.Framework;

namespace OrdersService.ContractTests;

public sealed class OrdersProviderTests
{
    private static readonly Uri ProviderUrl = new("http://localhost:5050");

    private IHost _host = null!;

    [OneTimeSetUp]
    public async Task StartProvider()
    {
        _host = Program.CreateHostBuilder([$"--urls={ProviderUrl}", "--environment=Test"]).Build();
        await _host.StartAsync();
    }

    [OneTimeTearDown]
    public async Task StopProvider()
    {
        await _host.StopAsync();
        _host.Dispose();
    }

    [Test]
    public void Should_HonourEveryPact_When_ConsumersCallTheApi()
    {
        using PactVerifier verifier = new("orders-service");

        verifier
            .WithHttpEndpoint(ProviderUrl)
            .WithPactBrokerSource(Env.PactBrokerUrl, options => options
                .TokenAuthentication(Env.PactBrokerToken)
                .ConsumerVersionSelectors(
                    new ConsumerVersionSelector { MainBranch = true },
                    new ConsumerVersionSelector { DeployedOrReleased = true })
                .PublishResults(Env.GitSha, publish => publish.ProviderBranch(Env.BranchName)))
            .WithProviderStateUrl(new Uri(ProviderUrl, "/_pact/provider-states"))
            .Verify();
    }
}
```

- `Verify()` is the assertion: it throws, naming the interaction and the mismatch, when an answer breaks a pact.
- `Env` reads `PACT_BROKER_BASE_URL`, `PACT_BROKER_TOKEN`, `GIT_SHA` and `BRANCH_NAME` when they are asked for, and throws with the variable's
  name when one is missing.
- `--environment=Test` is what switches the state handler below on.

### State handler endpoint (on the provider service)

PactNet expects a `POST /_pact/provider-states` endpoint that receives `{ state: string, action: 'setup' | 'teardown', params: {...} }`. Wire it in `Program.cs` **only in test/CI profiles**:

```csharp
if (app.Environment.IsEnvironment("Test") || app.Environment.IsEnvironment("CI"))
{
    app.MapPost("/_pact/provider-states", async (ProviderStateRequest request, IOrdersRepository orders) =>
    {
        if (request.Action != "setup") return Results.NoContent();

        switch (request.State)
        {
            case "order 123 exists for customer cus_alice":
                await orders.UpsertAsync(new Order("123", "cus_alice", "paid", 9999, "EUR"));
                break;
            default:
                return Results.NotFound($"no handler for state '{request.State}'");
        }

        return Results.NoContent();
    });
}
```

One `case` per `Given(...)` text of the consumers. A state nobody handles is refused, so the verification stops there and not on a puzzling `404`
later.

Never expose this endpoint in `Production` environment configuration.

## CI — consumer side

After `dotnet test`, publish the generated pact:

```bash
# consumer pipeline
dotnet test tests/CartService.ContractTests/CartService.ContractTests.csproj \
  --logger "trx;LogFileName=contract.trx"

docker run --rm \
  -v "$PWD/tests/CartService.ContractTests/bin/Debug/net10.0/pacts:/pacts" \
  -e PACT_BROKER_BASE_URL=$PACT_BROKER_BASE_URL \
  -e PACT_BROKER_TOKEN=$PACT_BROKER_TOKEN \
  pactfoundation/pact-cli:latest \
  broker publish /pacts \
  --consumer-app-version "$GIT_SHA" \
  --branch "$BRANCH_NAME"
```

The path holds the test project's TFM (`net10.0` here).

## CI — provider side

```bash
# provider pipeline
PACT_BROKER_BASE_URL=$BROKER \
PACT_BROKER_TOKEN=$TOKEN \
GIT_SHA=$GIT_SHA \
BRANCH_NAME=$BRANCH_NAME \
  dotnet test tests/OrdersService.ContractTests/OrdersService.ContractTests.csproj
```

Verification results are published back to the Broker via `PublishResults(...)` inside the test.

## `can-i-deploy` gate (both pipelines)

See `qa/_shared/contract-testing-pact` for the shared `can-i-deploy` and `record-deployment` commands. Wire them in the deploy stage of **both** the consumer and the provider pipelines, before `kubectl apply` / `az containerapp update`.

## Rules (.NET-specific)

- **Async all the way down.** `VerifyAsync` callbacks must be `async`; no `.Result` / `.Wait()`.
- **Constructor injection** — the consumer's HTTP client takes an `HttpClient` (or base URL) via constructor; the test passes `context.MockServerUri`. No statics like `OrdersClient.BaseUrl = ...`.
- **`Pact.V4`** for new contracts; do not author V3 unless interoperating with an older Broker.
- **`PactDir` per project**, placed under the test project's working directory and gitignored. Never commit pact files as the source of truth.
- **State handlers via the `POST /_pact/provider-states` endpoint** — implemented in code, gated to non-Production environments.
- **Pact verification logs** captured in CI as artifacts (verbose at minimum on first failure).
- **Nullable reference types enabled**; no `!`-bang scattered through DTOs.
- **`Match.Type` / `Match.Integer` / `Match.Regex`** for variable values — not `Match.Equality` unless the value is part of the contract (enum, fixed identifier).

## What NOT to do

- No verifying against the consumer's `localhost` test instance — always boot the real provider host on a known port (`5050` in examples) and verify against it.
- No leaking the `/_pact/provider-states` route into production.
- No `Match.Equality` everywhere — over-asserting breaks on harmless field additions.
- No pact files committed and treated as the source of truth.
- No `Thread.Sleep` between `VerifyAsync` and the underlying call — the mock is already running.
- No `PactBuilder` reused across tests with conflicting interactions in the same fixture — keep one interaction per `[Test]`.
- No `ConsumerVersionSelectors` set only to `MainBranch` — always include `DeployedOrReleased` so currently-running consumers are honored.
- No publishing without `--branch` and `--consumer-app-version` — Broker becomes incapable of correctly answering `can-i-deploy`.

## Generation steps

1. Add `PactNet` to `tests/{Service}.ContractTests/{Service}.ContractTests.csproj`.
2. For the consumer: scaffold `{Provider}ConsumerTests.cs` with `[OneTimeSetUp]` building `IPactBuilderV4`; add one interaction; run `dotnet test` and confirm a pact file appears under `pacts/`.
3. For the provider: scaffold `{Service}ProviderTests.cs` that boots `Program.CreateHostBuilder`, calls `PactVerifier.WithPactBrokerSource(...)`, and points at `/_pact/provider-states`.
4. Add the `POST /_pact/provider-states` handler in `Program.cs` under a non-Production environment guard.
5. Wire consumer CI: `dotnet test` → `pact-cli broker publish` with `--branch` and `--consumer-app-version`.
6. Wire provider CI: `dotnet test` with `PACT_BROKER_*` and `GIT_SHA` / `BRANCH_NAME` env vars.
7. Add `can-i-deploy` and `record-deployment` to both deploy pipelines (see `_shared`).
8. Smoke a full cycle: change the contract on the consumer → fail provider verification → fix → success.
