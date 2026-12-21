---
name: unit-testing
description: Use when C# backend logic needs a unit test with NUnit + NSubstitute (seams, fakes, coverage floor). Triggers "unit-test this handler", "fake the clock". Not for HTTP tests (api-tests).
disable-model-invocation: true
---

# .NET — Unit Testing (NUnit 4 + NSubstitute)

Owns **dev-side unit tests of backend logic**: instantiate a class directly, drive it, assert on its return value or its observable effect on a fake collaborator. **In-process only — no HTTP, no container, no real database, no broker, no filesystem, no clock.**

**The boundary, one sentence:** if the test needs a `WebApplicationFactory`, a Testcontainer, or a live dependency, it is not a unit test and it belongs to the **peer** [`qa-api-dotnet`](../../../../qa/dotnet/agents/qa-api-dotnet.md).

**This skill is not a licence to replace integration tests with mocks.** Some things are only provable against a real dependency, and a unit test that fakes them proves nothing:

| Never unit-test this | Because | Belongs to |
|---|---|---|
| An EF Core `IQueryable` (LINQ→SQL translation, `Include`, split queries) | The in-memory provider translates differently from the real one — a green test over it is a false negative | `qa-api-dotnet` `db-testing/testcontainers` |
| A migration | Only a real engine proves it applies | `qa-api-dotnet` + `data-architect` |
| JWT bearer validation, JWKS, RBAC policy evaluation end-to-end | The middleware pipeline is the thing under test | `qa-api-dotnet` `test-login-tokens`, `qa-security` |
| Model binding, filters, middleware order, routing | Transport concerns | `qa-api-dotnet` |
| A raw SQL string's correctness | Only the engine can parse it | `qa-api-dotnet` `db-testing/verification-queries` |

## Version policy

The lane per `CLAUDE.md` 'Version policy'. `TimeProvider` and `FakeTimeProvider` are net8+, so the time seam is available on every supported TFM. Match the test project's TFM to the project under test.

## Stack

Versions pinned once in `Directory.Packages.props` if the repo uses CPM (`PackageReference` without `Version`; a `Version` attribute under CPM triggers `NU1008`).

| Concern | Package | Version | Notes |
|---|---|---|---|
| Runner | `NUnit` | **4.3.2** | NUnit 4 — classic asserts moved to `NUnit.Framework.Legacy`; use the constraint model (`Assert.That`) |
| Adapter | `NUnit3TestAdapter` | **5.0.0** | Required for `dotnet test` discovery |
| Host | `Microsoft.NET.Test.Sdk` | **17.14.1** | |
| Doubles | `NSubstitute` | **6.0.0** | House default. Moq is fine **if the repo already uses it** — don't introduce a second doubles library |
| Doubles analyzers | `NSubstitute.Analyzers.CSharp` | **1.0.17** | Optional but recommended — catches substituting non-virtual members, the #1 silent NSubstitute failure |
| Time | `Microsoft.Extensions.TimeProvider.Testing` | **match the TFM major** (10.x / 9.x / 8.x) | `FakeTimeProvider` |

**Assertions: use NUnit's constraint model** (`Assert.That` + `Assert.Multiple`, as `pattern-writer` emits). FluentAssertions v8 needs a paid licence for commercial use, so add none without a licence review; if the repo already references 6.12.x, match it.

## What deserves a unit test — the selection matrix

| Unit shape | Test it? | What to assert |
|---|---|---|
| Domain invariant / guard clause | **Yes** | Invalid input → the specific exception/`Result` error; valid input → accepted |
| Strategy implementation | **Yes** | Input → the algorithm's output, per strategy |
| Strategy resolver / keyed lookup | **Yes** | Key → correct implementation; unknown key → the defined failure, not `null` |
| Decorator | **Yes** | Inner called exactly once with the same args **and** the added behavior happened (retry count, cache hit, log-on-failure) |
| Handler / use-case orchestration | **Yes** | Collaborators called in the right way; the returned result; the failure branch |
| Calculation (money, rounding, proration, date math) | **Yes** | Boundary values, the rounding rule, the currency/minor-unit contract |
| Mapper / `Result` translation | **Yes** | Each branch maps to the right shape; unmapped input doesn't silently become a default |
| Validator (FluentValidation) | **Yes** | Rule fires on the invalid case; the error's property name and code |
| Pipeline behavior / middleware-shaped class | **Yes** (as a class, not via the pipeline) | `next` invoked or short-circuited per condition |
| Options/config **validation** | **Yes** | `IValidateOptions<T>` rejects the bad config |
| Record/DTO with no behavior | **No** | Nothing — testing a property setter is a tautology |
| EF `DbContext` / `IEntityTypeConfiguration` | **No** | Integration lane — `qa-api-dotnet` |
| DI registration | **No** (one composition-root smoke test at most, see conformance C10) | That the container resolves the root |
| Controller as pure transport (attribute + one delegating call) | **No** | If there is logic in the action, that's the defect — move it down |
| Anything requiring a real dependency | **No** | See the table at the top |

**The tautology test:** if deleting the assertion still leaves a passing test, delete the test.

## Project layout & setup

Match the repo's existing layout first. If there is none, a unit-test project per testable assembly, named after it:

```
src/Ordering.Application/            # under test
tests/Ordering.Application.Tests/    # this project
  Orders/
    PlaceOrderHandlerTests.cs
    PricingStrategyResolverTests.cs
  Fakes/
    FakeOrderRepository.cs           # hand-written, reusable
  Builders/
    OrderBuilder.cs
```

- **One test class per class under test**, mirroring the namespace. `<ClassName>Tests`.
- `<IsPackable>false</IsPackable>`, `<Nullable>enable</Nullable>` (a test project with nullable off hides the API's real shape).
- `[TestFixture]` is optional in NUnit 4; be consistent with the repo.
- **No `InternalsVisibleTo`** to reach private behavior (conformance **M3**). NUnit parallelizes, so a shared mutable field is an order-dependent flake.

## Naming

`Should_<Outcome>_When_<Condition>` or `Given_<Y>_When_<X>_Then_<Z>`. The name states behavior, never implementation (`Should_CallRepository` asserts a mechanism):

```csharp
Should_RejectOrder_When_CartIsEmpty
Given_ExpiredCard_When_Charging_Then_ReturnsPaymentDeclined
```

## The five seams — what makes logic untestable

The constructive half of conformance check **M2** (`standards-audit`). If you cannot write the test without one of these, **fix the seam first** — no static mocking tool.

| Seam | Untestable | Injectable | Fake it with |
|---|---|---|---|
| **Time** | `DateTime.UtcNow`, `DateTimeOffset.Now`, `Stopwatch` | `TimeProvider` (net8+) | `FakeTimeProvider` — `SetUtcNow`, `Advance` |
| **Identity** | `Guid.NewGuid()` | `IIdGenerator` (or pass the id in) | a stub returning a fixed sequence |
| **Randomness** | `Random.Shared`, `RandomNumberGenerator` | an injected abstraction | a deterministic stub |
| **Config / env** | `Environment.GetEnvironmentVariable`, `IConfiguration` reads in logic | `IOptions<T>` / the settings record | `Options.Create(new T { … })` |
| **Outbound I/O** | `new HttpClient()`, `File.*`, direct SMTP/SDK calls | a typed client interface owned by you | a hand-written fake, or a substitute of *your* interface |

A fake-clock test and a test over `Options.Create` → read `references/seam-examples.md`.

**Never substitute a type you don't own** — no `Substitute.For<HttpClient>()`, no substituting `DbContext`, `TimeProvider`, or an SDK client. Wrap it in your own interface and fake that. (`TimeProvider` ships its own fake: use `FakeTimeProvider`.)

## Test doubles

**Preference order: real object → hand-written fake → stub → substitute (mock).** Reach one step further only when the previous can't express the case.

| Use | When |
|---|---|
| **The real collaborator** | It's a pure value/calculator with no I/O — faking it hides real integration bugs between the two |
| **Hand-written fake** (an in-memory `IOrderRepository` backed by a `Dictionary`) | The collaborator is stateful and used by many tests. Cheaper and clearer than re-stubbing per test |
| **Stub** (`Substitute.For<T>()` + `Returns`) | You need to feed a value in and don't care how it was called |
| **Mock assertion** (`Received()`) | The *call itself* is the observable behavior — a message published, an email sent, an audit written |

```csharp
[Test]
public async Task Should_PublishOrderPlaced_When_OrderIsAccepted()
{
    var repository = Substitute.For<IOrderRepository>();
    var publisher = Substitute.For<IEventPublisher>();
    var clock = new FakeTimeProvider(FixedNow);
    var sut = new PlaceOrderHandler(repository, publisher, clock);

    var result = await sut.HandleAsync(new PlaceOrder(CustomerId, Items), CancellationToken.None);

    Assert.That(result.IsSuccess, Is.True);
    await publisher.Received(1).PublishAsync(
        Arg.Is<OrderPlaced>(e => e!.CustomerId == CustomerId),
        Arg.Any<CancellationToken>());
}
```

**Note the `e!` in the `Arg.Is` predicate.** `Arg.Is<T>` types its predicate as accepting a possibly-null `T`, so `e => e.CustomerId == …` raises **CS8602** in a nullable-enabled test project, and a warning fails the 0-warning gate. Null-forgive (`e!.`) or guard (`e => e != null && e.…`); never disable nullable in the test project.

**Prefer a state assertion over a call assertion** where both are possible: `Assert.That(fakeRepo.Saved, Has.Count.EqualTo(1))` survives a refactor that `Received(1).SaveAsync(...)` does not.

### NSubstitute traps

- **A non-virtual member on a concrete class silently returns `default`** — `Returns` appears to work and does nothing. Substitute **interfaces**, and install `NSubstitute.Analyzers.CSharp` so this fails at build.
- `Returns` on an async method: `Returns(Task.FromResult(value))` or `Returns(value)` both work; for throwing use `Returns<Task<T>>(_ => throw new …)` or `ThrowsAsync` from `NSubstitute.ExceptionExtensions`.
- `Received()` with no argument means "at least once" — say `Received(1)` when you mean exactly once, and `DidNotReceive()` for the negative.
- **Don't assert on `ILogger`** — logs are not the contract. The one exception is a class whose *sole* job is producing an audit/log record.
- Never `Substitute.For<ConcreteService>()` to stub one method while running the rest — that's a partial mock, and it means the class does two jobs. Split it.

## Parameterized tests

NUnit's data attributes replace `if`/`for` around assertions:

```csharp
[TestCase(0.005, 0.01)]      // half-up at the boundary
[TestCase(0.004, 0.00)]
[TestCase(-0.005, -0.01)]    // sign symmetry
public void Should_RoundHalfAwayFromZero_When_ThirdDecimalPresent(decimal input, decimal expected)
    => Assert.That(Money.Round(input), Is.EqualTo(expected));
```

`[TestCaseSource]` for cases that need construction, `[Values]`/`[Combinatorial]` for small matrices. **One boundary per case.**

## Beyond example tests

- [`references/property-based-testing.md`](references/property-based-testing.md) — a rule over a whole input range or a stateful unit vs a model (CsCheck).
- [`references/snapshot-testing.md`](references/snapshot-testing.md) — a large output's whole shape is the contract (Verify).
- [`references/risk-hotspots.md`](references/risk-hotspots.md) — rank thinly covered methods by CRAP to choose what to test first.

## Test data

- 1–3 fields: inline literals, named via local constants when the value carries meaning.
- **4+ fields: a builder**, fluent, with sane defaults so each test overrides only its subject:

```csharp
var order = new OrderBuilder().WithStatus(OrderStatus.Shipped).Build();
```

- Suite-scale test data — ObjectMother, shared fixtures across many projects, DB seeding — is the **peer** `qa-dotnet:test-data-builder`'s lane.

## Async & concurrency

- `Assert.ThatAsync` / `Assert.MultipleAsync` for async constraint groups; `Assert.ThrowsAsync<T>` for expected failures.
- **`CancellationToken` propagation is behavior worth a test** on anything long-running: pass a canceled token, assert `OperationCanceledException`.

## Rules

The standards a test must meet are the be-dotnet rule file `dotnet-tests.md`, not a list here. Read the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has not installed them (`/be-dotnet:rules` does). Where it and this skill disagree, the rule file wins. The coverage floor below is how its 80% rule is measured.

## Coverage floor — ≥ 80% of the branches you wrote

The tests cover **at least 80% of the branches in the code the change wrote**: every file it created, whole, and the methods it changed in a file that already existed. The scope is the change, never the repo — a legacy module's low number is not the excuse, and the repo-wide number is not the target.

- **Design for every branch; 80% is what gets measured.** Before writing tests, list the branch outcomes in the code you wrote — each `if`/`else` arm, `switch` arm and its default, ternary, `??` and `?.`, short-circuit `&&`/`||`, guard-clause return, `catch`, a loop run zero times and many — and give each a test or a `[TestCase]` row that asserts its effect. The slack under 100% is for branches no honest unit test reaches: compiler-generated ones (async state machines, record equality) and a guard the type system already excludes.
- **Only an asserting test counts.** A test that runs a branch without asserting what it did is a **major** finding; mutation score catches hollow coverage.
- **Leave out what the matrix says not to test, by name.** DTOs, EF configurations, DI registration, migrations and generated code stay out of the measured file list, and the report names each one left out. Never reach 80% by lowering the number or by putting `[ExcludeFromCodeCoverage]` on code that has behavior.
- **Measure.** Inside a plan task you do not measure it: design the tests branch by branch, and the gate task measures the floor once over the plan's change. Outside a plan, run it before you report:

  The commands and where to read the number → read `references/coverage-measure.md`.
- **Below 80%, write the missing tests.** The report's uncovered branches are the list.
- **90% where a defect is costly**: money, authorization and deletion code. A branch no behaviour test can reach is usually dead code: delete it rather than test it.

## Generation steps

1. **Detect** the TFM, the existing test project (if any), its runner and doubles library — **the repo's existing choice wins** over this file's defaults.
2. **Identify the units** from the selection matrix — for each type the `pattern-writer` / `database-code` run just produced, decide test / no-test and say why for the no-tests. For each tested unit, **list its branch outcomes**: that list is the test plan (*Coverage floor*).
3. **Fix the seams first** — if a unit reads the clock, a GUID, config, or does I/O directly, inject it (that's a `pattern-writer` edit, not a test edit) before writing the test.
4. **Write the failing test** (behavior name, AAA, one logical assertion), watch it fail for the right reason (the run a `Gate: own tests` task may make), then make it pass. A test written after the code is proven the same way: break the guarded line, see the test go red, restore it. For a bug fix, the test fails on the code before the fix.
5. **Add the boundary cases** as `[TestCase]` rows — nulls, empties, min/max, the rounding boundary, the state that must be refused.
6. **Verify, once, at close:** `dotnet build` 0 warnings, `dotnet test --no-build` green, `dotnet format --include` over the changed files then one `dotnet format --verify-no-changes`, branch coverage of the changed code ≥ 80% (*Coverage floor*). Report the counts and the coverage figure. Inside a plan task, `Gate: own tests` runs this task's tests — step 4's red run, then green —, the acceptance tests bound to its deliverable and the static checks over its files, nothing else; the gate task runs everything together, the *Coverage floor* measure included.
7. **Sweep:** any sibling of the same shape left untested? A strategy family with one tested member is a gap.
