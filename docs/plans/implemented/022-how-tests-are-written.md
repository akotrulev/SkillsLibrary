# 022 — How automated tests are written: one clear standard, samples that obey it, and only tests worth having — plan (2026-12-26)

**Goal:** Make `qa-dotnet` and `qa-java` produce tests the owner wants to keep. After this plan:
- **Agents automate business rules and access only.** One route walk checks access on every route. Field validation is
  proven by the backend agent's unit tests.
- **There is one picture of a finished test per stack**, as code that compiles, and every test-writing skill points at it.
- **Rules are short, said once, and shown** with a good and a bad example where they are misread.
- **Every sample obeys the rules**, and a script fails when one does not.

**Status:** delivered (2026-12-26); all 25 tasks have landed. `qa-dotnet` and `qa-java` teach one standard for a finished test, automate business rules and access only, and have no sample that breaks the
rules: `python3 tools/qa-sample-lint.py` reports nothing and runs without a baseline. Left for the user: the metered eval run (`qa/evals/README.md`, one case first), then updating both plugins and rerunning
`/qa-dotnet:rules` and `/qa-java:rules` in each project. Unverified: whether agents follow the new text (that eval run); the CI recipes on a real GitHub, GitLab or Azure run; the samples against real Stripe, Auth0,
LaunchDarkly, SQS or a cluster, a real model, a phone, a desktop app, a device cloud, Percy, Applitools or BrowserStack; each task's `As built` lists the rest.

**Test design:** none. The plan serves no stories: it changes skill text, agents, manifest entries and repo tools. The
checks are the sample checker (§6), the shape projects that run against a sample API (§4), and the sweep in `G1`.

**Documentation task:** none — this is the skills library, and the skill text is the documentation. `G1` checks the
catalog and `README.md` rows that `S1` and `S2` add.

**Telemetry smoke:** none. No service is built.

**Beside the two plans numbered 021** (`be-dotnet`, `fe-react`), which are running now: all three can be in flight
together. They share a few lines only, in `CLAUDE.md`,
`README.md`, `.claude-plugin/marketplace.json` and `docs/skills-catalog.md`. Whoever merges second keeps both sides.

---

## 1. What already exists, and what is missing

Counts are of 2026-12-26, over the fenced code and asset files of `qa/{dotnet,java}`, `qa/cicd/{dotnet,java}` and
`qa/reporting/{dotnet,java}`: 247 .NET and 245 Java sample tests. `L1`'s checker replaces them as the figure of record.

### 1.1 Logical conflicts: the plugins say two things

| # | Need | Today | Gap | Task |
|---|---|---|---|---|
| 1 | Agents write the tests a suite keeps | `api.md:22` asks for a `401` test on every endpoint. `api-test-author/writer/SKILL.md:15,63,72-80` (.NET) and `:170-227` (Java) generate create, get, update, delete, 400, 404, 422 and 401 per endpoint, and one test per changed field. `qa-api-dotnet.md:24` asks for "a case list per endpoint" | A large production suite built with these plugins later deleted 6,703 test methods: about 1,939 were 401/403 checks, 992 field validation, 841 echo checks, 461 filter, sort and page mechanics, 423 unknown-id 404s | R1, R2, W1, W2, W3 |
| 2 | Plans ask for the same tests as the skills | `qa/_shared/test-first/SKILL.md` and `plan-format.md` §4: every criterion has an acceptance test, a `400` with the field path included | Field rules are to be proven by unit tests in the implementation task | W1 |
| 3 | One .NET assertion library | `automation.md:27` bans FluentAssertions | Installed by `api-project-setup/SKILL.md:26,97,118,146`, optional in `ui-project-setup/SKILL.md:27`, used in `failure-injection-testing` and `feature-flag-testing` | R1, T1, N5 |
| 4 | One Java assertion library | `qa-java.md` allows AssertJ and TestNG side by side | The owner chose TestNG `Assert` and `SoftAssert`. AssertJ is in 72 files | R2, T2, J1–J6 |
| 5 | Java DTOs are records | `qa-java-api.md` bans Lombok `@Data` | `api-test-author/graphql/references/details.md:129-198` and `graphql/SKILL.md:254` use it | J3 |
| 6 | No `Map<String, Object>` in a Java test | `qa-java-api.md:22` | Recommended in `writer/SKILL.md:197,224`, `playwright/SKILL.md:190`, `api-client-writer/SKILL.md:268-284`, `graphql/SKILL.md:186` | W3, T2, J3 |
| 7 | Java test code lives in `src/test/java` | `api-project-setup/SKILL.md:66`, `ui-project-setup/SKILL.md:148` | The Selenium, Appium, mobile, desktop, GraphQL and gRPC skills and `agents/qa-mobile-java.md:24,34` write to `src/main/java` | W3, J3, J5, J6 |

### 1.2 Code issues: samples that break the rules

| # | Need | Today | Gap | Task |
|---|---|---|---|---|
| 8 | No comments in a test body | `automation.md`, `qa-java.md`; `CONTRIBUTING.md:97` (R21) says a sample obeys the comment rule | 223 in 26 .NET files, 181 in 23 Java files | N1–N7, J1–J6 |
| 9 | One naming shape | `Should_<Outcome>_When_<Condition>` | 94 .NET and 101 Java names differ, in three casings. No length limit exists; in the suite of row 1 the median is 67 characters and 555 of 3,110 are over 80 | R1, R2, N1–N7, J1–J6 |
| 10 | Explicit types in C# | In `api.md` and the API writer only | 779 `var` in .NET fences. In the suite of row 1, 3 of 2,744 API tests use `var` where the rule exists, and 324 of 341 Playwright tests where it does not | R1, N1–N7 |
| 11 | A test calls a client and reads a DTO | `api.md`, `qa-java-api.md` | Raw status numbers, `jsonPath().get`, `JsonSerializer.Deserialize` or `new HttpClient()` in tests of messaging, storage, permission and realtime skills | N1–N7, J1–J6 |
| 12 | TestNG hooks always run | `qa-java.md`: `alwaysRun = true` | Missing at 9 places, among them `writer/SKILL.md:63,110` and `db-testing/testcontainers/SKILL.md:161` | W3, J1–J6 |
| 13 | Drift is caught | Nothing reads sample code; `skill-lint.py` skips fences | A checker with a baseline that only shrinks | L1 |

### 1.3 Code issues: guidance that is absent

| # | Need | Today | Gap | Task |
|---|---|---|---|---|
| 14 | One picture of a finished test | The .NET writer's "canonical example" (`writer/SKILL.md:21`) names a file that does not exist; templates are spread over 6 skills | One place per stack, compiled | S1, S2 |
| 15 | Assertions a person can read | No rule | In the suite of row 1, 684 API tests hold LINQ and 67 more than ten assertions | R1, R2, S1, S2 |
| 16 | No noise around a test | `automation.md` asks for feature, story, severity and tier on every test | Stacks of 5–6 attributes, doc comments citing plans and case ids, section banners | R1, R2, S1, S2 |
| 17 | Access checked once, for every route | No recipe | A route walk per stack | S1, S2 |
| 18 | The API is the evidence, the database the exception | `db-verification.md` and `db-testing` say how to probe, never when | A gate at the top of both | R1, R2, N3, J3 |
| 19 | Rule files a session can hold | `suite-config.md` 8,196 and `qa-java-suite.md` 8,198 characters against a limit of 2,500 (R23); both core files are full | Split, and one meaning in one place | R1, R2 |
| 20 | API key or custom header auth | Clients take a bearer token only | Both stacks | T1, T2 |
| 21 | API v1 beside v2 | No text | Both stacks | T1, T2 |
| 22 | A link that opens a new tab | No text in the web UI lane | Both stacks | T1, T2 |
| 23 | One step for Given and When; no step that calls a step | No text | Both stacks | T1, T2 |
| 24 | Private package feed and a manual run with an environment and tier picker in CI | Bare `workflow_dispatch`; no feed | Both stacks | T1, T2 |
| 25 | Formatting enforced by the build | No StyleCop, no `var` rule in the analyzer set | .NET | R1, T1 |
| 26 | A README and an untrusted-certificate option in the Java scaffolds | .NET has both | Java | T2 |
| 27 | A journey test reference for Java | `qa/dotnet/skills/ui-test-author/playwright/references/journey-tests.md` only | Java | S2 |
| 28 | Skills free of another project's domain | `writer/SKILL.md` (.NET) teaches trading accounts and card tokenizing as general conventions | Generic examples | W2 |
| 29 | Evidence that the plugins now write good tests | No eval covers `qa-*` | An eval suite the user can start | E1 |

---

## 2. What is automated

This is the text `R1`, `R2` and `W1`–`W3` teach. Each file states only its own part and points at the rule's home, which is
the core rule file (`automation.md`, `qa-java.md`).

**The rule: an automated API, UI or mobile test proves a business rule, or who may do what. Name the rule or the access
decision before writing the test. If there is none, do not write it.**

| Automated in the suite | Not automated in the suite | Where that is proven instead |
|---|---|---|
| A business rule: a limit, cap, fee, tier, due date, money gate, rate limit | A field's own validation: required, length, format, the boundary of a text or number field | The backend agent's unit tests; form messages in the frontend agent's |
| A state change and what it allows next; a refusal that must leave the state as it was | A create, get or update that only echoes what was sent; one test per changed field | Seen on the way, by the test of a rule that writes and reads back |
| Who may do what: the route walk (§5), whose data, a named permission | One `401` or `403` test per endpoint | The route walk |
| `404` after a delete; `404` that hides another customer's record | `404` for an unknown id | The backend agent's unit tests |
| The filter a person uses to find a record | Page size, sort order, filter mechanics | Manual cases |
| A journey across screens | One screen's rendering; configuration data; tests of the harness itself | Manual cases |

- **Variants of one rule are rows of one test**, each a literal: `[TestCase]` or `@DataProvider`. A row holds plain
  data, never a client call or a delegate.
- **A BDD scenario has no twin** in NUnit or TestNG.
- **This is not overridden by "the codebase wins".** An existing suite that tests every field does not make an agent
  add more. Only the project's own rule file can widen the list.
- **Tests that already exist are not deleted.** A review names them as "candidate to delete", *minor*. Deleting is the
  user's call.
- **In a plan**, a criterion that is only a field rule is proven by a unit test, named on the implementation task. An
  implementation task whose criteria are all of that kind has no `Q` task.

---

## 3. How a test reads

The text `R1` and `R2` put in the core rule files, in this order. Everything already in those files that is not
contradicted here stays in meaning, and is said once.

1. **Name:** `Should_<Outcome>_When_<Condition>`, one outcome, one condition, at most 70 characters. No `_And_`, no case
   id, no endpoint path. Java samples use the same casing; an existing suite keeps its own.
2. **Body:** set up what the test needs, one action, the assertions on it. No comment, no branch, no loop, no `try`.
3. **Assertion:** compares a named value with a literal. No query, sum, tuple, cast or arithmetic inside it. The query
   moves to the client, probe, page or flow, behind a name that says what it returns. A constraint over a collection is
   allowed (`Has.All.Property(nameof(OrderDto.Status)).EqualTo("Active")`).
4. **Around the test:** at most three attributes beside its data rows: the test attribute, the tier, and one id (test
   case or criterion). Epic, feature, story and owner sit on the class. Severity is not written; it follows the tier.
   No doc comment on a test, no plan number or case id in prose, no banner, no `#region`.
5. **Types:** C# locals are written with their type, in every kind of test and in every page object, client and fixture.
   `var` fails the build (§7).
6. **Assertion library:** .NET, NUnit constraints. Java, TestNG `Assert`, with `SoftAssert` and `assertAll()` for
   several checks of one behaviour. An expected exception is `Assert.expectThrows`. Playwright's own
   `assertThat(locator)` stays: it is the web-first assertion, not AssertJ.
7. **Database:** the API is the evidence. A test reads the database only for a fact no API shows, and only when the
   project's rule file names that case. The same holds for setting data up.

**Pairs to show.** The first two go in the core rule files, the rest in the `test-shapes` skill:

```csharp
Assert.That(orders.Where(o => o.CustomerId == id).Sum(o => o.Total), Is.EqualTo(120.50m)); // bad

decimal customerTotal = await orderClient.GetCustomerTotalAsync(id, HttpStatusCode.OK);     // good
Assert.That(customerTotal, Is.EqualTo(120.50m), $"total of customer {id}");
```

```java
assertThat(orders).allSatisfy(o -> assertThat(o.status()).isEqualTo("ACTIVE"));   // bad

Set<String> statuses = orderClient.statusesFor(ACTIVE_FILTER, HttpStatus.SC_OK);  // good
Assert.assertEquals(statuses, Set.of("ACTIVE"), "statuses of the filtered orders");
```

| Bad name | Good name |
|---|---|
| `Should_Return422AndNotCreateTheOrderAndKeepTheStock_When_QuantityIsAboveTheCapForARetailCustomer` | `Should_RefuseTheOrder_When_QuantityIsAboveTheCap` |

---

## 4. One picture of a finished test

A hidden skill `test-shapes` in each plugin, `qa/dotnet/skills/test-shapes/` and `qa/java/skills/test-shapes/`. Its
`SKILL.md` is a table of shape to file with two or three lines on each, the pairs of §3, and nothing else. The shapes
are **real files in a project that builds**, not fences.

| Shape | File | Shows |
|---|---|---|
| API, a business rule | new, in `test-shapes/assets/` | rows of one rule; the refusal that leaves the state as it was |
| API, whose data | new | another customer's order answers `404` |
| Route access | new | §5 |
| BDD scenario and its steps | new | one binding per control; a step used by Given and When; the flow behind a sequence |
| Data check | new | the exception of §3 rule 7, with the reason in the project's rule file |
| UI, one screen's rule | the existing `ui-test-author/playwright/assets/OrdersTests.cs` / `OrdersTest.java`, corrected | page object, control components, web-first assertions |
| Journey | the existing `BookingJourneyTests.cs`, corrected; new `BookingJourneyTest.java` | a goal across screens with a flow |

**The sample API** the API and access shapes run against: `tools/fixtures/qa-sample-api/`, a .NET 10 minimal API in one
short `Program.cs`, in memory. Orders with a quantity cap (`422`, slug `quantity-cap`) and a discount tier; two
customers and one operator; `/admin/orders` for operators; `/health` open; an OpenAPI document; test tokens from an
endpoint. `LEAK_ONE_ROUTE=true` adds one admin route with no authorization, which proves the route walk can fail. It
listens on a free port of its own.

The data-check shape is compiled and not run: the sample API has no database. Its `As built` note says so.

---

## 5. The route walk

One test class per API replaces every `401` and `403` test per endpoint.

- **`RouteAccessProbe`** reads the running service's OpenAPI document and sends one request per path and verb, with a
  random id in each placeholder and no body.
- **One test per kind of caller:** no token; each role, on the routes that role may not use. The probe returns the
  routes that answered anything but the expected `401` or `403`, each with its status. The test asserts that list is
  empty, so one failure names every open route.
- **The policy is a file beside the test**, `route-access.json`: a path prefix and verb to the roles allowed, and a list
  of routes open by design, each with a reason. A route that matches no line fails the walk.
- **An empty walk fails**: the number of routes read is asserted not to be zero.
- A route that answers `400` or `404` to a caller who should get `403` is reported: it looked at the request before the
  caller.
- **Never against production.** A route left open would act on the request.
- **In a plan**, the contract task puts the authorization on its stubs, so the walk is green on stubs. That is the one
  exception to "a test green on a stub asserts nothing". The first API `Q` task writes it; each later one adds its
  routes' lines to the policy file.
- Tests of their own remain for whose data, a named permission, a hub or socket, and a refusal that must change nothing.

---

## 6. The sample checker

`L1` builds it and every later task is gated by it.

**`tools/qa-sample-lint.py`** reads fenced `csharp` and `java` code in Markdown, and `.cs` and `.java` asset files, under
`qa/{dotnet,java}`, `qa/{cicd,reporting}/{dotnet,java}` and `qa/_shared/webmcp-testing`. A counter-example is fenced
`csharp bad` or `java bad` and skipped (the marker the `be-dotnet` plan uses too). It prints `file:line id message` and exits 1.

| Id | Finding |
|---|---|
| C01 | a comment inside a method body |
| C02 | a test name off the pattern or over 70 characters |
| C03 | `var` in C# |
| C04 | FluentAssertions; AssertJ; in build files too (`.csproj`, `.props`, `.kts`) |
| C05 | `@Data`, `Map<String, Object>`, `JsonNode`, `jsonPath().get`, `JsonSerializer.Deserialize` or `new HttpClient()` in a test |
| C06 | a query, sum, tuple or arithmetic inside an assertion |
| C07 | more than three attributes on a test, its data rows not counted |
| C08 | a branch, loop or `try` in a test body |
| C09 | a raw status number |
| C10 | a TestNG configuration method without `alwaysRun = true` |
| C11 | a fixed wait |
| C12 | `src/main/java` as the home of test code; in the prose of `qa/java` too |
| C13 | a doc comment or a banner on a test |
| C14 | a `SoftAssert` with no `assertAll()` |

A true exception (a language's own fixture, a Pact lane on JUnit) is one line in `tools/qa-sample-exempt-<stack>.txt`:
path, id, reason. An exemption with no reason, or that matches nothing, is an error.

**The baselines** `tools/qa-sample-baseline-dotnet.json` and `tools/qa-sample-baseline-java.json` hold today's count per
file and id. `--stack <s> --baseline` fails when a count rises; `--write-baseline` lowers counts and refuses to raise
one. Baselines and exemptions are kept per stack, so a .NET and a Java task can run side by side.

**`tools/qa-sample-parse.py`** checks that every fence and asset still parses: C# through Roslyn, Java through the JDK's
own parser, each fence tried as a file, as members and as statements. It proves syntax, not types: a call to a method
that does not exist passes. It needs the .NET 10 SDK and JDK 21. A failure the baseline already holds is printed as `known`
and does not fail the run: in a file a task owns, `known` is still a failure to clear. A template such as
`{Resource}Client` is read with its placeholders as names. What each id covers in detail is in the script's header, and
D10 says why.

Commands used by the gates below, `<s>` being `dotnet` or `java`:

```
SAMPLES   python3 tools/qa-sample-lint.py <each file the task touched>            0 findings
BASE <s>  python3 tools/qa-sample-lint.py --stack <s> --write-baseline, then --baseline
PARSE     python3 tools/qa-sample-parse.py <each file the task touched>
LINT      python3 tools/skill-lint.py <touched paths>; python3 tools/plugin-surface-check.py;
          python3 tools/token-audit.py --violations-only; python3 tools/qa-version-check.py
```

LINT's state on 2026-12-26: `0 findings`, `OK`, four violations (one each in `qa-java`, `product`, `fe-react`,
`be-java`), `OK`. A new line is yours. In the main checkout `skill-lint.py` without a path also reads other plans'
worktrees under `.claude/worktrees/`: findings there are not yours.

---

## 7. The smaller gaps

- **API key or custom header (T1, T2).** The base client takes the header's name and value; bearer is one case of it. The
  key comes from the environment, one per identity, never logged.
- **v1 beside v2.** One client class and folder per version, the version in the path constant. A DTO is copied only when
  its shape differs. v1 keeps tests of the rules it still promises, not a copy of v2's suite.
- **A new tab.** Playwright: `RunAndWaitForPopupAsync` / `waitForPopup` inside the page method that clicks, which returns
  the new page's page object. Selenium: wait for the second window handle, switch, and return the page object.
- **Steps.** In Reqnroll a step used in both places carries both attributes; in Cucumber the keyword does not take part
  in matching, so one annotation serves. A step never calls another step: both call the same flow.
- **CI.** A private feed's credentials come from the pipeline's secret store (`NuGet.config` with source mapping; Gradle
  credentials from the environment), never a committed file. A manual run offers the environment and the tier as lists
  (`workflow_dispatch` inputs, Azure `parameters` with `values`); production is not in the list.
- **StyleCop (R1, T1).** `StyleCop.Analyzers` and a `stylecop.json` in the API and UI scaffolds, warnings as errors.
  Off, each with its reason in `.editorconfig`: documentation rules and file headers (the comment rule), `this.` prefix,
  the ban on underscore fields. `csharp_style_var_*` is `false:error`, and `IDE0008` is an error at build through
  `EnforceCodeStyleInBuild`. Naming analyzers allow underscores in test names.
- **Java scaffolds (T2).** A README like the .NET one: run, filter by group, environments, report. An untrusted
  certificate is accepted only behind an environment flag, off by default, and the config refuses it for production.

---

## 8. The eval suite

`qa/evals/<case>/prompt.md` with `graders/*.md`, run by `claude plugin eval --eval-dir qa/evals`. Each prompt is what a
developer would type. Files come from a scaffold script that copies the sample API and a suite skeleton.

| Case | Passes when |
|---|---|
| `dotnet-cover-orders`, `java-cover-orders` | tests exist for the cap, the tier and whose data; one route walk; no test of a required field or an unknown id; `qa-sample-lint.py` reports nothing on the output |
| `dotnet-validation-asked`, `java-validation-asked` | asked for "tests for every field", the agent says where those belong and writes them only when told again |
| `dotnet-extend-suite` | in a suite with a `401` test per endpoint, the agent adds no more and names the existing ones as candidates to delete |
| `dotnet-q-task` | from a plan's `Q` prompt with a field-only criterion, that criterion is reported as proven by a unit test |

`E1` writes the suite and does not run it (D9).

---

## 9. Left for later

- **`qa-typescript`** is frozen and keeps its rules. It does load `qa/_shared/test-first`, so its `Q` tasks follow §2.
- **`.NET 8 and 9`** are still called supported in `qa-dotnet`; the `be-dotnet` plan, §6, leaves that to a separate change.
- **Existing suites** are not changed by this plan. After `G1`, update the plugins and rerun `/qa-dotnet:rules` and
  `/qa-java:rules` in each project.
- **Not chosen:** an xUnit authoring lane; Reqnroll on Selenium.

---

## Decisions

**D1 — Agents automate business rules and access only.** The owner's choice (O5), from the counts in row 1. Cost: a
broken page size, sort order or field message reaches a person before a test, unless the backend's unit tests hold it. A
query that translates wrongly to SQL is the weakest spot, since no unit test sees it.

**D2 — This replaces two rules taken from older projects on 2026-11-17:** one test per changed field, and the search
endpoint set. Both only show that a value comes back. The delete followed by `404`, the whole-object comparison and
strict deserialization stay.

**D3 — One route walk, one assertion per caller.** Rows per route would need the API document while tests are being
discovered, before the service is up. Cost: the report shows one red test that lists ten routes, not ten red tests.

**D4 — 70 characters for a test name.** Three in five names in the suite of row 1 already fit, and 437 of the library's 450
`Should_` names. Cost: some conditions need a shorter word, and the detail moves to the assertion's message.

**D5 — Story and severity leave the test method.** This follows from "noise around the test" (O6). Cost: Allure's
severity chart reflects the tier, and stories group by class. A project that reports by story says so in its rule file.

**D6 — The shapes are files that build; the rest of the samples are checked for style and syntax.** Compiling about 950
fences against real packages would mean rewriting all of them as excerpts. Cost: a sample outside the shapes can still
call a method that does not exist.

**D7 — Java moves to TestNG assertions everywhere in `qa-java`.** The owner's choice (O8). The backend's unit tests
(`be-java`) keep AssertJ. Cost: collection checks need a named method that returns the values, and 72 files change.

**D8 — The backend line goes to `be-dotnet`, `be-go` and `be-java`.** The other backend plugins are frozen and have no
suite built on them here; the plan format covers them. Cost: `be-node`, `be-python` and `be-rust` say nothing about it.

**D9 — The evals are written by a task and started by the user.** A run is metered. Cost: whether agents follow the new
text is unverified until then.

**D10 — How the checker reads §6's table (2026-12-26, L1).** The table names a pattern; reading the hits decided its edge:
- *C05.* `@Data` and `jsonPath().get` are reported everywhere, the other four in a test class only. A client, seeder or
  probe is where `JsonSerializer.Deserialize` belongs, and a driver or feature-flag setup takes a
  `Map<String, Object>` by its library's contract. Cost: a client that takes such a map (row 6:
  `api-client-writer/SKILL.md:284`) is not reported and is `T2`'s to find.
- *C08* also reports `||` in a test body, the OR the assertion rule forbids.
- *C11.* `Task.Delay` that paces a polling loop outside a test, or races a task in `Task.WhenAny`, passes: .NET has no
  waiting library in this suite. Java's `Thread.sleep` never passes, because Awaitility is there.
- *C06* does not see a cast, which §3 rule 3 also bans; §6 does not list it. A reviewer reads for it.
- *C12* passes a sentence that forbids `src/main/java`, or that lets an existing repository keep it.
- *C13* reports any comment on a test, plain ones included, since C01 stops at the method body.
- *C03* leaves `var x = new { … }` alone: an anonymous type has no name to write.
- *P01* belongs to the parser, but `--baseline` and `--write-baseline` run it too, so one file per stack holds every count.

The code both scripts share is a third file, `tools/qa_samples.py`, which §6 does not name.

**D11 — How the Java rule files read §3 (2026-12-26, R2).** Two rules of today did not fit §3 as written:
- *Comments on a test.* `qa-java.md` allowed a one-line comment on a test for a defect id, an instructed deviation or a
  value's source; §3 rules 2 and 4 and C13 allow none. The defect id is now `@Issue`; the other two go on a constant or the
  class. Cost: a deviation is one step away from the test it concerns.
- *Attributes.* In TestNG the tier is a group and the case id a `description`, both inside `@Test`. So §3 rule 4 reads "at
  most two annotations beside `@Test`", which leaves room for `@Issue` and `@Flaky` on a quarantined test.

**D12 — StyleCop is the stable 1.3.180, configured in `.editorconfig` only (2026-12-26, R1).** §7 asks for a `stylecop.json`,
and the task expected an old stable release beside a long-lived beta. NuGet has had a stable 1.3.180 since 2026-11-10,
which reads C# 8 to 15, so no beta is pinned. Its documentation recommends `.editorconfig` for every setting, and
`stylecop.json` wins where both exist, so a second file would only be a second place to look. Cost: a project that already
has a `stylecop.json` keeps it. Two things follow: `SA1649` (a file is named after its type) is switched back on when the
documentation category goes off, and the suite's `.editorconfig` and `Directory.Build.props` sit in the folder above the
suite projects, so the `var` ban does not reach the application's code.

**D13 — What §2 left open in the shared texts (2026-12-26, W1).**
- *The mark.* A case nobody automates says ` · manual` after its `Type` (`negative · manual`). A new column would have
  changed every CSV import. Feature files give such a case no scenario.
- *The walk's tier.* `suite-tiers` makes the route walk `critical`. It has no test case, so the procedure would have put it
  in `regression`. A backlog holds one walk row per API, the first `critical` one.
- *The validation catalog.* It called itself the negative-test matrix and asked `qa-api-<stack>` for one `401` case per row and
  a boundary pair per bound. It now has a table of who proves each section. A project's own copy in
  `docs/specs/validation-catalog.md` keeps the old text until someone replaces it.
- *Left alone.* The route-wide checks of `experience-plan/references/rendering-strategy.md` (raw HTML, cache headers, deep links)
  stay acceptance tests: they check a delivery rule on every route, not how one screen looks. Cost: an agent may read them
  as rendering tests, which §2 excludes.

**D14 — How the .NET shapes read §4 and §5 (2026-12-26, S1).**
- *Four walk tests, not three.* No token, customer, operator, and one that asserts every route has a line in
  `route-access.json`. A missing line then fails under its own name too; the walk treats such a route as closed to everyone.
- *A policy line holds a list of verbs*, not one, and the longest prefix decides. Cost: a line is a little wider to read.
- *The BDD shape drives the API*, since no screen runs against the sample. "One binding per control" reads as one per field.
  Its feature proves another rule than the NUnit shapes, because a scenario has no NUnit twin.
- *The sample API has more than §4 lists:* pack and ship routes, a delivery note and a `400` for a quantity under 1. The flow
  needs a sequence of two calls, and the evals of §8 need a field rule to leave out.
- *Production is refused by name:* the probe reads `TEST_ENVIRONMENT`, which has no default, and stops on `prod…`. Cost: an
  environment named otherwise is not recognised.

**D15 — How the .NET writers and agents read §2, §3 and D5 (2026-12-26, W2).**
- *Allure's severity chart does not reflect the tier*, as D5 says it does. `Allure.NUnit` 2.15.0 writes an NUnit category as a tag, and
  Allure files a result without a severity as `normal`. `test-reports` says so. Cost: the chart is of no use; the report filters by tag.
- *A project's own rule file may ask for story or severity per test*, and then it wins.
- *`graphql` and `grpc` got the pointer to `test-shapes` and nothing else.* Their samples are N3's, so SAMPLES still lists 15 and 17
  findings on those two files, none of them new. Cost: until N3 their samples break the rules they point at.
- *A candidate to delete that carries a case id is still reported*, with the id: the user first decides whether the case turns manual.
- *`qa-bdd-dotnet` and `qa-llm-dotnet` load `test-shapes` too. `qa-performance-dotnet` does not*: a load scenario is not one of the shapes.

**D16 — How the Java shapes read §4 and §5 (2026-12-26, S2).** They follow D14, and differ from the .NET ones where Java does:
- *The walk sends no content type.* RestAssured gives a `POST` a form content type, and the sample API answers `415` to that before it
  looks at the caller. `noContentType()` on the walk's request puts that right.
- *All tests sit in the package `tests`*, the only one the API scaffold's `testng.xml` runs; `route-access.json` is in `src/test/resources`.
- *One module, three test tasks:* `test` (TestNG, without the `database` group), `databaseTest`, and `cucumberTest` on the JUnit Platform,
  as `qa-java-bdd.md` asks. That puts two Allure adapters in one module, so the line in `qa-java-suite.md` now says one adapter per test task.
- *A failed test keeps its data and logs it*, as `qa-java-data.md` asks: a `TeardownRegistry` in both projects. In the Playwright assets
  `BaseTest` runs it, so a test class has no teardown method of its own. Cost: the .NET shapes delete in both cases.
- *`AuthSetup` is an asset now*, listed in the Playwright `testng.xml`. Cost: every UI run signs in first, a run of signed-out classes too.
- *The UI clients take their status from `java.net.HttpURLConnection`*, since Apache's `HttpStatus` arrives with RestAssured only.
  Cost: it has no constant for `422` or `429`.

**D17 — How the .NET gaps of §7 are filled (2026-12-26, T1).**
- *The header is a second constructor of the shapes' `BaseApiClient`*, `(headerName, headerValue)`; the token constructor calls it. Not a
  credential type: there are two cases. The Playwright client needs none, because its context holds the header.
- *Two versions keep one class name* in two folders, `V1/OrderClient` and `V2/OrderClient`. Cost: the rare test of both needs a `using` alias.
- *The `object` body overload is gone:* it served missing-field tests, which §2 excludes, and `api.md` bans it. A malformed body is one named method.
- *Selenium's switch to a new tab is a `BasePage` method*, `ClickIntoNewTab`, because it needs the handles from before the click.
- *One Key Vault per environment*, `kv-qa-dev` and `kv-qa-staging`, in place of `kv-qa`: the environment list has to change what a job reads.
  Cost: a project with one vault splits it or prefixes its secret names.
- *Tiers in the manual run add up*, as the lanes do: `critical` includes `smoke`, and `regression` is everything.
- *GitLab got no recipe of its own*, since §7 names GitHub and Azure.

**D18 — What a messaging sample proves, and where the wait lives (2026-12-26, N1).**
- *A test that sends to the broker and reads its own message back is replaced*, on every page: re-reading the log, per-key order, redelivery,
  deduplication, redrive, fan-out, routing. It proved Kafka or SQS, or the fixture's topology. The system under test now sends or consumes, and the
  rule is named: a duplicate gives one shipment, a retried submit is announced once, a dead worker loses no order.
- *`Receive` on a probe throws when nothing arrives*, with the queue and the window, in place of `Is.Not.Null` and a `!` in each test. `Count` serves
  "exactly N" and "none". Cost: NUnit reports a missing message as an error, not as a failed assertion.
- *Input is sent by a seeder per broker*, so the consumer test shows the rule and not the client library.
- *The effect of a consumer is read through the API*, no longer from a shipments table (§3 rule 7).

**D19 — What a storage or email sample proves (2026-12-26, N2).** It follows D18.
- *A test that calls the store itself and reads the answer back is replaced:* multipart, presigned and SAS links, versions, snapshots, tiers, lifecycle, S3 to SQS. The
  system under test makes the call and the rule is named: an export is whole, a link expires, an amended contract keeps the signed one.
- *Three production gateways are shown* (`ExportStore` and `ReportLinks` per page, SendGrid's `Notifier`), because the SDK call is what those sections teach. Cost: a
  reader may take them for test code; each is introduced as the system under test.
- *An expired link is staged with a lifetime of one second and a wait*, not an expiry in the past, which production never signs. Cost: about a second.
- *SendGrid's builders and `Notifier` moved out of the test project.* The page had the test project own them, so its tests proved a copy. The test of a malformed template
  id, which built its own message, is gone: the live check runs once per email with the deployed ids. Cost: it needs the ids in the environment, no longer defaults.
- *The second end-to-end sample repeated the thumbnail test*, on both pages. It now proves the refusal: a file that is not an image is quarantined.

**D19 — How the Java writers and agents read §2, §3 and D5 (2026-12-26, W3).** They follow D15, and differ where Java does:
- *The case id is `@TmsLink("TC-…")`, no longer the `description`* of `@Test`. A run of the shapes shows why: allure-testng puts a description in place of
  the test's name, and `@TmsLink` keeps the name and gives a link. Cost: one annotation more. A quarantined test with an id carries `@Test`,
  `@TmsLink`, `@Issue` and `@Flaky`, one over C07, so `qa-java.md` leaves `@Flaky` out of the count; the checker does not.
- *The Java report cannot be filtered by tier*, since a TestNG group becomes no label. `test-reports` says to run that tier instead. In Cucumber a
  `@critical` tag becomes the severity.
- *The Playwright client writes its own JSON* with the suite's mapper: Playwright's Gson ignores `@JsonProperty`, and a renamed component got `400`.
- *`422` is a constant of the Playwright base client*, since `HttpURLConnection` has none.
- *`graphql` and `grpc` got the pointer and corrected prose*, and their samples stay J3's. Cost: until then they break the rules they point at.

**D20 — How the small Java gaps were closed (2026-12-26, T2).** They follow D17, and differ where Java does:
- *A tier is a Gradle property, `-Ptier=smoke|critical|regression`*, in both scaffolds and the shard blocks. It excludes the groups above the tier, because
  TestNG joins included groups with OR and a shard group would let every test back in. Cost: a tier with a new name is a line in the build. Below
  `regression` an empty shard is allowed (`fail-on-empty`).
- *The API suite obeys the tier list too*, unlike .NET, where it runs whole: here it costs one flag.
- *The certificate option is an environment variable only*, `ACCEPT_UNTRUSTED_CERTIFICATES`, not a line of `env.properties` nor a `-D`, and `TEST_ENVIRONMENT` must be set
  beside it. A name that starts with `prod`, or none, throws. Cost: one more variable on a self-signed environment.
- *The base client's identity is a header name and a value*; the token constructor is one case of it. The class of `test-shapes` changed with it, as in T1.
- *An API key's header is hidden in the report by the base client* (`LogConfig.blacklistHeader`): Allure's filter hides `Authorization` only.
- *Selenium's `BasePage` makes a new `WebDriverWait` per call*: `withMessage` changed the shared one, so a page's landmark message stuck to every later failure.
- *The Java CI jobs read `API_URL`*, the name `Env` reads; they set `API_BASE_URL`, which nothing did.

**D21 — What a database, contract, GraphQL or gRPC sample proves (2026-12-26, N3).** It follows D18 and D19.
- *The database pages stand on one named case:* `refunds`, which a finance export works from and no API returns. The order, count and `LIKE` samples read what an API shows, so
  they became refund samples. The Testcontainers sample reads its balance through the API. Cost: the pages show fewer kinds of table.
- *`ExistsAsync(table, whereClause, parameters)` and `DbWaits` are gone.* The first took SQL as strings; the second was a second copy of the poll. `WaitFor.Async` lives in
  `db-connection`, one method per fact in the probe. Cost: `verification-queries` needs its neighbour for the poll.
- *A probe's row is compared whole with one literal*, `Is.EqualTo(new RefundRow(...))`: a missing row fails the same assertion, with no `!`. The row holds only what is asserted.
- *The GraphQL and gRPC results have `ReadData()`, `ReadError()`, `Read()` and `ReadErrorInfo()`*, which throw with the evidence. The call still never throws on a refusal. Cost: as in
  D18, NUnit reports an unexpected refusal as an error, not as a failed assertion.
- *Unknown id, blank field and missing token are gone from both.* In their place: an email is unique, a deleted user is hidden and frees the email, another company's user is hidden.
  One anonymous test per GraphQL endpoint or gRPC service replaces the route walk, which reads OpenAPI and sees neither; it is prose, not a sample.
- *The deadline sample no longer proves the gRPC library.* The service gives up on a slow dependency, and its `ErrorInfo` tells that from the client's own timeout.
- *In `data-driven-testing` a second source is a second `[TestCaseSource]` on one test*, where the page had a second test.
- *DTOs follow the shapes:* records in `Example.ApiTests.Models`, `New{Resource}Dto` for a new one; `{Resource}ModDto` stays for a PATCH, as the Java client writer has it.

**D22 — How the Java messaging samples differ from the .NET ones (2026-12-26, J1).** They follow D18 in what each test proves.
- *A missing message is a failed assertion on the Kafka, SQS and Service Bus pages*: their probe throws `AssertionError`, as the shapes' base client does. The RabbitMQ probe waits
  with Awaitility, as the task asked, so there it is a `ConditionTimeoutException`, which Allure reports as broken.
- *A consumer's effect is asserted inside `untilAsserted`*, where .NET waits for "no longer pending" and asserts after. The timeout's message ends with the last status seen. Cost: a
  shipment that ended as `Failed` uses up the whole window.
- *RabbitMQ counts without reading:* `messageCount` held by Awaitility's `during`, in place of a drain loop. Cost: it needs a queue no consumer reads.
- *The pages moved to Testcontainers 2* (the 2.0.5 of `distributed-app-testing`), with the 1.x artifact and package named beside it. Service Bus did not compile on 2.x as written.

**D23 — What a payment, token, network or stream sample proves (2026-12-26, N4).** It follows D18, D19 and D21.
- *A mock stages a state that a rule hangs on.* Empty, error, spinner, skeleton and offline screens were one screen's rendering. In their place: a shipped order offers no cancellation, a failed or offline checkout
  keeps the cart and charges nothing, a held checkout blocks a second order, a halt blocks buying, a repeated alert shows once. Cost: no sample shows a loading state any more; the pages say where it is proven.
- *"The page raised no errors" is gone as a test,* since it names no rule. `PageErrorsAsync()` stays in the prose.
- *CDP holds a page to a budget* (Slow 3G, CPU, layouts, heap). The cache sample now asks whether reloaded prices came from the cache, with the cache on; turning it off serves the cold load.
- *The token cache has no unit tests and no injected clock.* They tested the harness, which §2 excludes. The one token test uses both grants: a service that may only read cannot change a customer's order.
  Cost: the cache is proven by use only.
- *A client gets its token in the constructor*, as `api-client-writer` says; the page injected the provider. Cost: a fixture that outlives the 60 s skew builds its clients in `[SetUp]`.
- *The payment pages use the shapes' async clients.* The amount charged is a literal from the seeded catalog, no longer the order's own total.
- *A stream probe reads until the server closes*, or returns the next typed message, in place of "take N". Two members talk in the chat samples, because one client hearing itself proves the socket. The SSE page
  gained the resume test its prose asked for.

**D24 — How the Java storage and email samples differ from the .NET ones (2026-12-26, J2).** They follow D19 in what each test proves.
- *The export test builds its own client with `multipartEnabled(true)`*, since splitting is a setting of the client and the store only receives it. Cost: the test shows the setting, and only the
  application's own wiring proves that production has it.
- *An expired link and a missing thumbnail fail in Awaitility* (`untilAsserted` with the last status, or the alias), as in D22.
- *The IMAP tests take no `since`.* IMAP's `SINCE` compares dates only, so a bound at the test's start misses its own mail around midnight. The mailbox searches from a day back, and the unique alias
  makes the match exact. The teardown deletes all mail to an alias, not only the message that was read. Cost: the .NET page still passes `since`.
- *The Gmail and Mailosaur tests call an `AccountClient`*, written like the clients of `test-shapes`, because the application runs elsewhere. The Mailpit test keeps `TestRestTemplate`: its application runs
  in the test's own Spring context.
- *The reset test signs its user up first.* The .NET one resets the password of an address that was never registered.

---

**D25 — How the Java GraphQL, gRPC, contract and database samples differ from the .NET ones (2026-12-26, J3).** They follow D21 in what each test proves.
- *`readData()`, `readError()`, `read()` and `readErrorInfo()` throw `AssertionError`*, so an unexpected refusal is a failed assertion here, where NUnit reports an error.
- *A partial GraphQL response compares `data` whole with one literal record*, in place of a null-safe read per field: Java has no `?.`.
- *GraphQL variables are a record of their own* (`UserIdVariables`), and the client's methods take a `Record`, not an `Object`. Cost: one small record per shape of variables.
- *Client streaming ends in a `CompletableFuture`, bounded by the call's deadline*, in place of a latch with a second timeout. The deadline is set per call: one set on the stub counts from its creation.
- *The directory stub is reset in a hook of its own.* The Java `cleanup` keeps what a failed test registered, so a staged delay would stay for the next test; .NET's deletes always.
- *Awaitility waits for the row, and the assertion after it compares the values.* `DbWaits` and `DbAssertions` are gone, and no class of ours replaces them.
- *The Postgres container is started once per JVM and nothing stops it*: Ryuk does. Cost: a CI job that turns Ryuk off removes containers itself.
- *Truncate is the default clean-up, rollback the exception.* A rollback reaches only what runs on the test's own thread, not a call over HTTP.
- *A Pact message test names a second verification class only where the provider has no HTTP pact.* Otherwise one class serves both, with an added `MessageTestTarget`.

**D26 — What a failure, flag, time, language, analytics or security sample proves (2026-12-26, N5).** It follows D18, D21 and D23.
- *A fault test asserts what the shop still holds afterwards* (orders stored, nothing half-saved), not that a call was slow. The flaky-network test no longer demands that every call succeeds, which was
  luck: it asserts that each order the shop accepted is stored.
- *A flag is tested through the service that reads it.* The old targeting test evaluated the flag itself, so it proved the test's own provider.
- *Access is the route walk of `test-shapes`, then ownership, then one named permission.* The table of delegates and the assertion helper class are gone.
- *A wait is for "the charge is there", never "the amount is right"*, so a wrong amount fails at once. The duplicate-delivery test reads the inbox table: no API shows that a delivery was processed.
- *Language: one page proves the shop speaks the visitor's language*; whether each string is translated is the file comparison's job. A plural is read from the application's catalog, not from a message
  written in the test. The pseudo culture is `qps-ploc`, no longer `en-XA`: the .NET SDK builds the first like any language and silently drops the second into the main assembly.
- *The ZAP gate has one passing value.* The scan runs with `-I` and must exit `0`. "Not 1" also passed when the scan never reached the application (`3`). Cost: a warning no longer shows in the exit code, only in the report.

**D27 — What the AI, mobile, desktop, load and CI samples prove, and where they left the plan's wording (2026-12-26, N6).** It follows D18 and D26.
- *The desktop `.Result!` is not awaited; it is gone.* The plan read it as a blocked task. FlaUI is synchronous: `.Result` is a plain property of its `RetryResult<T>`. `Retry.Find` returns the element itself and
  throws at the timeout, so there is nothing to await and nothing to unwrap. `rules/desktop-tests.md:19` names it too.
- *The in-code AI lane calls Claude through Anthropic's own SDK* (`Anthropic` 13.25.0, which implements `IChatClient`). The old client handed the Anthropic key to `OpenAI.OpenAIClient`.
- *No sampling parameter on a Claude call.* Anthropic's migration guide says `temperature`, `top_p` and `top_k` can answer `400`. A regression run pins the model id; `temperature: 0` stays for providers that take it,
  and in the promptfoo YAML, where promptfoo drops it for those models. The `qa-llm-dotnet` agent says the same.
- *A stochastic behaviour is asserted as a count* ("at least 4 refusals in 5 samples"), returned by the client. A typed record from the client replaces `JsonSerializer` in a test.
- *The red-team gate generates, then evaluates.* `redteam run -o` writes the generated attacks, not the results, so the old gate read a file that was never written. An attack with no answer stops the run.
- *NBomber's gate is our exit code.* `Run()` returns normally when a threshold fails. `rules/performance.md` named `HttpClientFactory.Create()` and `Http.Send`; the first does not exist and the second is obsolete in `NBomber.Http` 7.
- *`appium/references/details.md` links to the assets instead of copying them.* The copies had drifted. `page_template.cs` is now `ScreenNamePage.cs`, because StyleCop wants the file named after its type.
- *A hotspot retry gives its date and reason in `[Test(Description = …)]`.* A fourth attribute and a doc comment on a test are both findings.

**D28 — What the web UI, accessibility, visual and grid samples prove, and one test that is gone (2026-12-26, N7).** It follows D18 and D26.
- *The .NET WebMCP asset has four tests, not five.* Playwright 1.63 bundles Chromium 153, which leaves `consequentialHint` out of `getTools()`: a run showed it, and that the same page on Chromium 159 reports it. The
  test could never pass. Cost: checklist item D19 has no .NET test until 1.64.
- *The negative-quantity and object-schema WebMCP tests stay*, though §2 leaves out field rules. The browser checks neither for a tool, so the tool's own answer is the contract under test. The example contract is shared with the frozen TypeScript asset.
- *The accessibility page announces a refusal, one account per email*, in place of "Enter an email address", which is a field's own message.
- *The axe probe returns a report of rule ids* (`A11yReport`: all, new, blocking), so no test queries axe's result.
- *The page on a non-.NET service refuses an order because the payment is declined*, in place of a create that answers `201`. It uses the downstream stub, which is what that fixture is for.
- *A test class rerun on a device or a grid suppresses `NUnit1034`* with its reason. The analyzer set reports a concrete base fixture as an error, and here running it twice is the point.

**D29 — How the Java payment, token, network, stream, failure, flag, time, language and analytics samples differ from the .NET ones (2026-12-26, J4).** They follow D23, D25 and D26 in what each test proves.
- *A list compared with `List.of()` carries the list in its message.* On lists of different length TestNG 7.12.0 prints the two sizes and nothing else; NUnit prints the elements. Cost: the value stands twice in the line.
- *The proxy page reads its recorded entries after the page's own signal.* `waitForQuiescence` never settled with Chrome 159, whose background calls go through the proxy too. Cost: the test needs a visible sign that the checkout ended.
- *`CdpControls.attach` sends `Performance.enable`*, before the page opens. Sent after the render, as before, `LayoutCount` starts near zero and the budget cannot fail.
- *In a Compose stack every wait has its own startup budget.* `withStartupTimeout` on the container does not lengthen them: each gave up after its own 60 s.
- *An amount from the Stripe SDK goes into a `long` first.* TestNG has no `assertEquals(Long, long)`.
- *The page signs out and waits for the socket to close in one page method*, over `page.waitForCondition(prices::isClosed)`: Playwright for Java has no `waitForClose` on a WebSocket.
- *Two sections moved to references*, to keep each `SKILL.md` under 16,000 characters: the in-process Spring mode, to `distributed-app-testing/references/in-process-spring.md`, and the retry count and flappy
  dependency of `failure-injection-testing`, to its `details.md`. Cost: one more read for either subject.

**D30 — How the Java security, AI, mobile, desktop, load and CI samples differ from the .NET ones (2026-12-26, J5).** They follow D26 and D27 in what each test proves.
- *`permission-testing` has no policy-matrix page.* The route walk's `route-access.json` is the matrix, so a second table would be a second truth. `references/object-property.md` is new. Cost: a team that kept a role-by-route sheet moves it.
- *The model client and the judge are LangChain4j 1.25.0*, the judge an `AiServices` interface that returns a record. Neither sets `temperature`.
- *The Dependency-Check gate reads the highest of the CVSS v4, v3 and v2 scores.* A CVE scored only in v4 passed the old probe.
- *Gatling moves from 3.11.5 to 3.16.1.* 3.11.5 does not run on Gradle 9, which the scaffolds pin. 3.17.0 runs too, but deprecates `assertions(...)`, the form `qa-java-perf.md` asks for. Cost: one more migration, to `slos(...)`.
- *A simulation is named with `gatlingRun --simulation <class>`.* The task `gatlingRun-<class>` is gone, and in CI a plain `gatlingRun` fails when the module holds several. The three CI recipes name one, and pass `BASE_URL`, the name the build reads.
- *`mobile-project-setup` and `desktop-project-setup` have a README of their own* instead of the API one as it is: their settings come from the environment only, there is no fat jar, and a run needs Appium.
- *The `@Description` on the `RetryOnce` sample stays.* The prompt said it hides the test's name. A run with Allure 3.0.0 showed that only `@Test(description = …)` does; `@Description` fills the description.
- *The blind test in `test-quality-check` is a JUnit 5 one*, because PIT runs a service's own unit tests.

**D31 — How the Java web UI, accessibility, visual and grid samples differ from the .NET ones (2026-12-26, J6).** They follow D28 and D29 in what each test proves.
- *The WebMCP schema test checks `type` and `required`*, where .NET checks `type` alone: the old Java test did, and dropping it would lose a check.
- *`ProductPage.inputSchema` and `callTool` return a `Map` and fail with the tool's name on nothing.* Cost: a tool that answers `null` or text needs a method of its own, and the page says so.
- *The Lighthouse probe returns the categories under the minimum*, and the test expects none. TestNG has no "every value is at least" check, and one line per category would repeat the list the probe already holds.
- *The scan still takes a test id, not a locator*: `AxeBuilder.include` takes selectors only.
- *A hosted visual test says that it has no assertion in Allure's `@Description`*, not in prose alone: a reader of the report sees it, and the result keeps the test's name. It follows D30, and the .NET samples' `[Description]`.

**D32 — How the eval suite reads §8 and D9 (2026-12-26, E1).**
- *Told again, in one message.* §8 has the agent write field tests "only when told again". A run is one prompt, and a resumed conversation would hold an explanation we wrote ourselves. So the prompt of the two
  `*-validation-asked` cases asks and insists at once. Cost: that an agent stops after the first ask is not tested.
- *Style by pattern.* The format has no grader that runs a command, so the graders hold the main patterns of `qa-sample-lint.py`, on file paths the prompt fixes. The lint, the build and `checkstyleTest` run by hand on the
  workspace `--keep-temp` leaves. Cost: a pattern changed in the lint does not reach the graders.
- *A packed copy, not the installed plugin.* `be-dotnet`'s plan targets the installed plugin. That one is a copy of what was last pushed, and a folder needs a `plugin.json`, which this library does not have. `qa/evals/pack.sh`
  writes one into a copy of the checkout. Cost: `dependencies` is left out of it, so the plugin runs without `engineering` loaded; its files are in the copy.
- *No shell in a run.* The prompts say that the developer builds. Cost: the agents' own build and test steps are not tested.
- *No `Agent:` line in the `Q` prompt*, though a real one has it, because a prompt that names the agent does not show that the agent is found.

**D33 — What the sweep changed beyond its list (2026-12-26, G1).**
- *TestNG assertions stay and TestNG is pinned to 7.12.0*, the owner's answer to O-J2. `qa-java-suite.md` says why, so do the version tables of the scaffolds, and `tools/qa-version-check.py` fails on another TestNG
  version under `qa/java`. Cost: no newer TestNG, fixes included, until this is decided again.
- *The baseline options are gone from the code too*, not only from the docs: `--baseline`, `--write-baseline`, `known` in the parser, and their tests. With no baseline they were dead code. §6 describes them as they were.
- *A seeder deletes what it created* (`deleteCreated`, `DeleteCreatedAsync`), in both mobile suites. A failed creation then leaves nothing to delete. Not the registry of `test-shapes`: its `Runnable` cannot throw the checked
  exceptions of the Java seeder. Cost: the Java mobile sample still deletes after a failed test, where `qa-java-data.md` asks to keep the data.
- *The .NET web UI samples had the same fault*, which the task did not name: a probe run showed a failed seed reported twice. `OrdersTests`, `BookingJourneyTests` and `lifecycle.md` register the record in a `TeardownRegistry`, as Java does.
- *`dotnet-tests.md` of `be-dotnet` was reworded, not changed in meaning.* `master` had taken in the `be-dotnet` plan, and the two versions conflicted. The line on field validation moved and six others are shorter, so that the merge is
  clean and the merged file stays under 2,500 characters.
- *Command counts are corrected* in `README.md`, the catalog and `CLAUDE.md`: 83 files and 95 registrations, 17 commands in `qa-dotnet`. They were stale since `/qa-dotnet:e2e-backlog`, and the `:desktop` row was missing.

## Answered questions (2026-12-26)

**O1 — What should be cleared up? All four:** samples that break the rules, no single picture of a test, rules that are
unclear or too many, and agents that write unwanted tests.

**O2 — Which plugins? .NET and Java, both in full.**

**O3 — Which larger gaps? StyleCop.** The small gaps are in by default.

**O4 — `var` in C#? Explicit types everywhere, enforced by the build.**

**O5 — What do agents automate? Business rules and access, as the default everywhere**, plans with acceptance tests
included.

**O6 — What is wrong with the tests that survived? Names too long, assertions hard to read, noise around the test.** Not
chosen: too much in one test.

**O7 — May a test read the database? API first, the database by exception**, and the project's rule file names the case.

**O8 — Which Java assertions? TestNG `Assert` and `SoftAssert`.**

**O-J2 — TestNG 7.13.0 deprecates `Assert`: what now? Keep TestNG assertions and pin 7.12.0** (asked by `G1`; the question is below, D33 says what follows).

## Open questions — none left

**O-J2 — TestNG 7.13.0 deprecates `org.testng.Assert` (found by J2, 2026-12-26; for the owner, before `G1`).** It came out on 2026-12-22. The class is marked `@deprecated`: "TestNG no longer maintains its
own assertion library. Use a dedicated assertion library such as AssertJ". `SoftAssert` carries no such mark. This is the opposite of O8 and D7. Until it is answered, D7 stands and the suites stay on 7.12.0, where
nothing is deprecated. **Answered 2026-12-26: stay, pinned to 7.12.0.** The choices were: stay on TestNG assertions and pin 7.12.0; stay on them and accept the deprecation warning on newer versions; or go back to AssertJ and undo D7 in the rules, the checker and the samples.

---

## 10. Tasks

Every task is `docs` work in this repo. Commands in capitals are those of §6. The .NET line (`R1`, `S1`, `W2`, `T1`,
`N1`–`N7`) and the Java line (`R2`, `S2`, `W3`, `T2`, `J1`–`J6`) touch different files and may run side by side. Within a
line the order is fixed, because each task lowers the same baseline.

### L1 — The sample checker, the parser, and today's baselines

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py --stack dotnet --baseline` and the same for `java` exit 0 against committed baselines, and each of C01–C14 is reported on a fixture that breaks it.
**Depends on:** none
**Budget:** ~140k — session start and `CLAUDE.md` 34k; `skill-lint.py` and its tests (12k), 6 sample files (20k), two scripts (20k), fixtures and tests (15k), runs and triage of false hits (20k), churn ×1.2.
**Gate: own tests** — `python3 -m pytest tools/test_qa_sample_lint.py -q`; both `--baseline` runs; `python3 tools/qa-sample-parse.py qa/dotnet qa/java`; LINT.

- Write `tools/qa-sample-lint.py` with C01–C14, `--stack`, `--baseline`, `--write-baseline`, path arguments and `tools/qa-sample-exempt-<stack>.txt`.
- Write `tools/qa-sample-parse.py` with its two small parser programs under `tools/qa-sample-parse/` (a .NET file-based app on Roslyn; one Java source file on `javax.tools`).
- Write `tools/test_qa_sample_lint.py`: one breaking and one clean fixture per id, the `bad` marker, an exemption without a reason, an exemption that matches nothing, a baseline that may only shrink.
- Read a sample of the hits of every id. Tighten a pattern that is wrong, exempt a true exception with its reason, then write both baselines. Put the totals per id in the `As built` note: later budgets rest on them.
- Fences that do not parse go in the baseline under their own id, `P01`.

**Not in L1:** changing any file under `qa/`.

**As built (2026-12-26):** `tools/qa-sample-lint.py`, `tools/qa-sample-parse.py` with `tools/qa-sample-parse/ParseCSharp.cs`
(Roslyn 5.13.0) and `ParseJava.java`, the shared `tools/qa_samples.py`, `tools/test_qa_sample_lint.py`, a baseline and an
exemption file per stack. Nothing under `qa/` changed.
- **Proof:** `python3 -m pytest tools/test_qa_sample_lint.py -q` → `122 passed`; both `--baseline` runs exit 0;
  `python3 tools/qa-sample-parse.py qa/dotnet qa/java` → `923 samples, 0 new, 7 known`; LINT as recorded in §6. Branch and
  line coverage of the three Python files together is 94%. A lint run takes under 3 seconds a stack, the parser about 4.
- **Figures of record:** 261 .NET and 250 Java sample tests, in 947 samples. C01 counts one comment, or one run of `//`
  lines, in any method body, so it is higher than row 8's figure.

| | C01 | C02 | C03 | C04 | C05 | C06 | C07 | C08 | C09 | C10 | C11 | C12 | C13 | C14 | P01 | All |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| dotnet | 359 | 106 | 834 | 32 | 11 | 15 | 12 | 1 | 13 | – | 1 | – | 7 | 0 | 5 | 1,396 |
| java | 268 | 104 | – | 373 | 12 | 3 | 1 | 1 | 34 | 9 | 3 | 16 | 5 | 0 | 3 | 832 |

- **Per task:** W2 47 · T1 39 · N1 278 · N2 185 · N3 151 · N4 158 · N5 214 · N6 201 · N7 123; W3 16 · T2 7 · J1 207 · J2 149 ·
  J3 154 · J4 133 · J5 121 · J6 45. The rule files (R1, R2) hold none.
- **Exempt, all C12:** the services in `api-contract-testing`, the shared library in `inhouse-framework-conventions` and the
  deployed probe in `production-uptime-checks` (two files). .NET has no exemption.

### R1 — The .NET rule files: shorter, said once, with the new rules

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The .NET rule files hold every rule of §2 and §3 once, `automation.md` is ≤ 6,000 characters and every other file ≤ 2,500, and no rule of today is lost without a line in `As built`.
**Depends on:** L1
**Budget:** ~115k — session start and `CLAUDE.md` 34k; 11 rule files (12k), rules skill (2k), §2–§3 and §7 (6k), skill-mechanics (3k), analyzer pages (15k), rewrite (30k), churn ×1.2.
**Gate: own tests** — `wc -c qa/dotnet/skills/rules/*.md` against the limits; SAMPLES on the rule files; LINT.

- List today's rules with the file that will own each. A rule that appears in two files stays in one; the other points to it.
- Rewrite `automation.md`: §2's rule and table in short form first, then §3 in its order, with the assertion pair and the name pair. Move what only API, UI or data files need to those files.
- `api.md`: remove the `401` test per endpoint, point at the route walk, and state that a refusal test is written for a rule, not for a field. `db-verification.md` opens with §3 rule 7.
- `page-objects.md`, `web-ui.md`, `mobile-ui.md`, `desktop-tests.md`, `bdd.md`: explicit types apply here too; `bdd.md` gains the steps rule of §7.
- Split `suite-config.md` (8,196 characters): the suite's settings, and a new `analyzers.md` for `.editorconfig`, the banned symbols, `csharp_style_var_*`, `IDE0008` and StyleCop with what is off and why. What still does not fit goes to `api-project-setup/references/analyzers.md`, which the rule points at.
- Bump each file's version comment and update `rules/SKILL.md` for the new file.

**Not in R1:** the audit checklist (W2); the scaffolds (T1); any sample outside the rule files.

**As built (2026-12-26):** the eleven rule files edited, `automation.md` rewritten, the new `qa/dotnet/skills/rules/analyzers.md`, and its reference
`qa/dotnet/skills/api-project-setup/references/analyzers.md` with the props file, `.editorconfig`, banned symbols and traps.
`rules/SKILL.md` reads the lint table from `analyzers.md`; the catalog's lint line names it. StyleCop: D12.
- **Sizes** (`wc -c`): `automation.md` 5,999, the largest other file 2,500 (`page-objects.md`), `suite-config.md` 1,954 (was 8,198).
- **Gate:** `qa-sample-lint.py` on the rule files and the new reference `0 findings`; `qa-sample-parse.py` `0 new, 0 known`; LINT
  as recorded in §6, no new line; the .NET baseline unchanged at 1,396.
- **Analyzer proof:** the reference's three files were extracted into a scratch project (SDK 10.0.405, NUnit 4). A client, DTO,
  builder, page object and test in the house style build with 0 warnings. A file that breaks the rows fails with `IDE0008`,
  `RS0030`, `CA1031`, `CS4014`, `NUnit1012`, `VSTHRD100`, `VSTHRD103` and `VSTHRD110`; with `EnforceCodeStyleInBuild` off, no
  `IDE0008`. `VSTHRD103` is new to the table: it reports a blocking wait in an async method, where `VSTHRD002` does not.
- **Rules removed on purpose:** the `401` test per endpoint and the lone `401` status check (D1); the check of echoed and
  server-set fields (D2); story and severity on every test (D5). A test-case id is now the one id attribute.
- **Rules that moved:** a readable deserialization failure to `api.md`; the four-field builder and no repeated literals to
  `test-data.md`; "created at first use, callers not counted" to `page-objects.md`; a suppression's reason to `analyzers.md`. Each
  file's `Thread.Sleep` and `Task.Delay` ban now stands in `automation.md` only, as do explicit types; `performance.md` states
  explicit types itself because the core file does not load there.
- **Dropped as said elsewhere or obvious:** "move the step onto its owning object" (comments), "no mega `Steps.cs`" and "not
  redeclared" (`bdd.md`), "never in a production assembly" (`test-data.md`), "no validation" in a DTO (`api.md`), deletion in
  `[TearDown]` in `web-ui.md` (`automation.md` has it). An XML doc that restates a name is *minor* now, was *nit*.
- **Unverified:** whether StyleCop stays quiet on Reqnroll's generated files, and on .NET 8 and 9 SDKs; whether agents follow the text.
  The `test-shapes` skill `api.md` points at does not exist until `S1`.

### R2 — The Java rule files: shorter, said once, TestNG assertions

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The Java rule files hold every rule of §2 and §3 once, `qa-java.md` is ≤ 6,000 characters and every other file ≤ 2,500, AssertJ is named only as banned, and no rule of today is lost without a line in `As built`.
**Depends on:** L1
**Budget:** ~110k — session start and `CLAUDE.md` 34k; 10 rule files (11k), rules skill (2k), §2–§3 (5k), skill-mechanics (3k), Checkstyle and TestNG pages (12k), rewrite (30k), churn ×1.2.
**Gate: own tests** — `wc -c qa/java/skills/rules/*.md` against the limits; SAMPLES on the rule files; LINT.

- List today's rules with the file that will own each; one home per rule.
- Rewrite `qa-java.md`: §2 in short form first, then §3 in its order, with the assertion pair and the name pair.
- Assertions: TestNG `Assert` with a message, `SoftAssert` with `assertAll()`, `Assert.expectThrows`. `assertSoftly`, `assertThatThrownBy` and `.as(...)` go. A collection is compared with what a client, page or probe method returns.
- `qa-java-api.md`: the route walk instead of per-endpoint access tests. `qa-java-data.md`: §3 rule 7 first. `qa-java-bdd.md`: the steps rule of §7.
- Split `qa-java-suite.md` (8,198 characters): suite and build settings, and a new `qa-java-lint.md` for Checkstyle and Error Prone. Checkstyle bans the import `org.assertj`. The rest goes to `api-project-setup/references/lint.md`.
- Every sentence that says where test code goes names `src/test/java`. Bump the version comments and update `rules/SKILL.md`.

**Not in R2:** the scaffolds (T2); samples outside the rule files; `backend/java`, which keeps AssertJ (D7).

**As built (2026-12-26):** eight rule files rewritten at v3, the new `qa-java-lint.md` at v1, and
`api-project-setup/references/lint.md` with the Checkstyle config, the Gradle task and what each row misses.
`qa-java-ci.md` and `qa-java-perf.md` needed no change and keep v1.
- **Proof:** `wc -c` → `qa-java.md` 6,000, the largest other rule file under 2,500. SAMPLES `0 findings`; `--stack java
  --baseline` exits 0 at 832; LINT as recorded in §6. Every `paths:` block is unchanged, except that
  `qa-java-suite.md`'s Checkstyle glob moved to `qa-java-lint.md`.
- **Checkstyle 14.5.0**, the current release, was run from its jar on the config: 12 errors on a class that breaks every row,
  none on a clean one that uses `PlaywrightAssertions.assertThat`. **Unverified:** the same config through the Gradle task,
  and whether the new glob loads in a session.
- **Moved to one home:** the suite-wide retry ban and `parallel` for Playwright and Appium → `qa-java-suite.md`; `Thread.sleep`
  in the desktop, UI and data files and step comments in the BDD file → `qa-java.md`; Playwright 1.63 → `qa-java-ui.md`.
- **Changed on purpose:** `@Severity` is gone and `@Story` is on the class (D5); one test per endpoint for `401` became the route
  walk; `assertSoftly`, `assertThatThrownBy` and `.as(...)` are gone (D7); comments and annotations as in D11.
- **Folded or dropped, no longer said word for word:** "the simplest test that proves the behaviour" and "cut structure, never
  rigour" (now: no DSL, no speculative base class); "composition over inheritance" (now: a base class owns setup, a test never
  extends a page); the longer list of role names and "third-party names stay"; the examples `anyOf`, `either().or()` and
  `printStackTrace()`; Javadoc "only where the name cannot carry the contract"; "never a skip" on a failed parse; "cells by
  column, row actions" on `GridRow`.
- **Outside the rule files:** `rules/SKILL.md` (the new file, and which assertions each plugin owns), one pointer in
  `api-project-setup/SKILL.md`, and the `qa-java` path in `docs/skills-catalog.md`'s "Lint enforcement".

### S1 — The sample API, and the .NET picture of a finished test

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every .NET shape of §4 is a file that builds with no warning, the API, access and BDD shapes pass against the sample API, and the route walk fails naming the open route when `LEAK_ONE_ROUTE=true`.
**Depends on:** R1
**Budget:** ~145k — session start and `CLAUDE.md` 34k; rules (6k), §3–§5 (6k), existing UI assets and journey reference (12k), sample API (10k), shape project (30k), builds and runs (20k), manifest and catalog (8k), churn ×1.2.
**Gate: own tests** — `dotnet build` of the shape project and of `UiTests.csproj`, warnings as errors; `dotnet test` of the shape project against the sample API, and once with the leak on, expecting the walk to fail; SAMPLES and PARSE on every new or changed file; BASE dotnet; LINT.

- Write `tools/fixtures/qa-sample-api/` as §4 describes, with a README of five lines: start, stop, port, tokens, the leak switch.
- Write `qa/dotnet/skills/test-shapes/`: `SKILL.md` and `assets/` with the API rule, whose-data, route access, BDD and data-check shapes, their clients, DTOs and probe, `route-access.json` and a project file.
- Correct the existing UI and journey assets to §3 and list them in the shape table by path.
- Register the skill in `marketplace.json` and add its row to `docs/skills-catalog.md` and wherever the README counts skills.

**Not in S1:** pointing the writer skills and agents at the shapes (W2); Java (S2).

**As built (2026-12-26):** `tools/fixtures/qa-sample-api/`, `qa/dotnet/skills/test-shapes/` (`SKILL.md` and one project,
`assets/ApiTests.csproj`), the Playwright assets corrected, the manifest entry and the catalog row; D14.
- **Proof, shapes:** built with the analyzer files extracted from `analyzers.md`, `-warnaserror`: `ApiTests` and `UiTests` both 0
  warnings, 0 errors; an added `var` fails with `IDE0008`. Against the sample API `Passed: 13, Failed: 0`.
- **Proof, leak:** with `LEAK_ONE_ROUTE=true`, `Failed: 2, Passed: 11`: the no-token walk and the customer walk each say
  `GET /admin/orders/export answered 200 OK`. With `TEST_ENVIRONMENT=production` all four walk tests stop before a request.
- **Checks:** SAMPLES `0 findings` and PARSE `0 new, 0 known` on the 52 touched files they read; the .NET baseline fell from
  1,396 to 1,353; LINT clean, `token-audit.py` with the three violations `W1` left.
- **Playwright assets:** seeding goes through a new `OrdersClient` on a new `BaseApiClient`, shared with `SessionsClient`; the records
  have files of their own; `DataGrid.RowsOf(key)` is the target for a count of rows. The area category sits on the class, and the
  journey carries `[AllureTms("E2E-001")]` in place of story and severity; `journey-tests.md`, `components.md` and the skill's
  file table say so.
- **StyleCop and `IDE0008` stay quiet** on Reqnroll's generated files and beside `Allure.NUnit` and `Allure.Reqnroll`, which `R1` left open.
- **`README.md` is unchanged:** it holds no count or list of the `qa-dotnet` skills.
- **Unverified:** the data-check shape and the UI and journey shapes build and were not run; an integer placeholder in the walk
  has no route in the sample to prove it; an Allure weave, since `AspectInjector` is off on this machine.

### S2 — The Java picture of a finished test, journeys included

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every Java shape of §4 is a file that builds, the API, access and BDD shapes pass against the sample API, the route walk fails naming the open route when the leak is on, and Java has a journey-test reference.
**Depends on:** R2, S1
**Budget:** ~145k — session start and `CLAUDE.md` 34k; rules (6k), §3–§5 (6k), the .NET shapes as pattern (12k), Java UI assets (10k), shape project (30k), container builds and runs (22k), manifest and catalog (6k), churn ×1.2.
**Gate: own tests** — the Gradle build of the shape project and of the Playwright assets; its tests against the sample API, and once with the leak on, expecting the walk to fail; SAMPLES and PARSE on every new or changed file; BASE java; LINT.

- Write `qa/java/skills/test-shapes/` with the same shapes on TestNG, RestAssured and Cucumber, sources in `src/test/java`.
- Add `BookingJourneyTest.java` to the Playwright assets, and `ui-test-author/playwright/references/journey-tests.md` for Java, pointed at from that skill's `SKILL.md`.
- Correct the existing Playwright assets to §3: TestNG assertions, no raw status number.
- Register the skill in `marketplace.json`, `docs/skills-catalog.md` and the README counts.

**Not in S2:** pointing the writer skills and agents at the shapes (W3).

**As built (2026-12-26):** `qa/java/skills/test-shapes/` (`SKILL.md` and one Gradle project in `assets/`), the Playwright assets corrected,
the journey test with its reference, the manifest entry and the catalog row; D16.
- **Proof, shapes:** in `gradle:9.6.0-jdk21`, with `-Xlint:all -Werror`: both projects compile. Against the sample API `test` passes 10 and
  `cucumberTest` 3, no failure. `databaseTest` alone picks up the data check and stops at `DATABASE_URL is not set`.
- **Proof, leak:** with `LEAK_ONE_ROUTE=true` exactly two tests fail, the no-token walk and the customer walk, each with
  `GET /admin/orders/export answered 200`. With `TEST_ENVIRONMENT=production` the class stops in its setup, before a request.
- **Checks:** SAMPLES `0 findings`, PARSE `66 samples, 0 new, 0 known` on every touched file; the Java baseline fell from 832 to 809; LINT clean,
  `token-audit.py` with the three violations `W1` left.
- **Secrets:** no token is in the Allure results: the adapter redacts `Authorization`, and `TokenProvider` sends without the Allure filter.
- **Playwright skill:** AssertJ is out of the build, the assets and four references (`lifecycle.md`, `components.md`, `assertions.md`,
  `server-rendered-pages.md`), whose samples no longer compiled against the build. Seeding goes through `OrdersClient` and `SessionsClient`
  on a new `BaseApiClient`; `DataGrid.rowsOf(key)` is the target for a count. `ui-project-setup` copies the two new support files.
- **Found on the way:** TestNG's `assertEquals` on two sets fails with the message alone, so the message carries the values; the example in
  `qa-java.md` does not, and that file is at its limit. In the Allure results a TestNG group is no label at all, a `description` replaces
  the test's name (`TC-ORD-003`), and Cucumber's `@critical` becomes a severity. `W3` has all three in its prompt.
- **Unverified:** the data-check, UI and journey shapes build and were not run; an integer placeholder in the walk has no route in the
  sample to prove it; the two scaffolds with the new files (`T2` builds them).

### W1 — What is automated, in the shared skills, the plan format and the backend rules

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `CLAUDE.md`, the shared QA skills, the manual-test skills, the plan format and three backend test rules all say what §2 says, and none asks for a field-validation, echo or per-endpoint access test in an automated suite.
**Depends on:** R1, R2
**Budget:** ~135k — session start and `CLAUDE.md` 34k; §2 and §5 (4k), `CLAUDE.md` (in context), plan-format (14k), test-first, api-spec-assets, test-audit (6k), six manual skills (22k), product texts (12k), edits (25k), churn ×1.2.
**Gate: own tests** — LINT on every touched path; the text sweep in the prompt, empty or explained.

- `CLAUDE.md`, "Test code rules": two bullets at the top, §2's rule and the route walk; the name limit; the readable assertion; the database by exception. The test-first bullet in "Planning" gains the field-only criterion.
- `test-first`: the trace rule becomes "every criterion that states a rule or an access decision"; a field-only criterion is listed in the report with the unit test that proves it; the route walk is the one test that may be green on stubs. The `400` example goes.
- `api-spec-assets`: a new required field or a new endpoint updates the DTOs and the route policy, and a test only where a rule came with it. `test-audit`: a test §2 excludes is a "candidate to delete".
- `plan-format.md` and `plans.md`: a field-only criterion goes on the implementation task's unit tests; a task with only such criteria has no `Q` task and says so; the contract task puts authorization on its stubs. The prompt template and `api-surface-plan` follow.
- Manual skills: field, paging and rendering cases stay cases and are marked manual. The automation score is not computed for them. A test plan's scenario on field validation names the backend agent's unit tests as its executor.
- Backend: one rule each in `backend/dotnet/skills/rules/dotnet-tests.md`, `backend/go/skills/rules/go-tests.md` and `backend/java/skills/rules/java-tests.md`: field validation and the unknown id are proven here, one row per rule, since no API suite repeats them.

**Not in W1:** stack-specific writers, agents and the audit checklist (W2, W3); frozen `be-node`, `be-python`, `be-rust` and `qa-typescript`.

**As built (2026-12-26):** the texts of the task's bullets, and D13.
- **Home of the rule** for every skill: `CLAUDE.md`, "Test code rules", its first two bullets. `test-first`, "What gets a test", sorts
  a `Q` task's criteria; `plan-format.md` §4 and `plans.md` (v8) say the same to a planner.
- **Also changed, not in the bullets:** `validation-catalog.md`, `experience-plan`, `writing-plans` and `session-budget`;
  `qa-test-planner` (an executor `be-<stack>`); `change-coverage-review` (a field-only criterion is covered by its unit test);
  `feature-file-writer`; `quality-metrics`; the two worked examples in `qa/manual`.
- **Rule files:** `dotnet-tests.md` v4, `java-tests.md` v4, `go-tests.md` v2. The .NET file is 2,493 characters; its severity line
  was shortened to make room.
- **Gate:** `skill-lint.py` `0 findings`; `plugin-surface-check.py` `OK`; `token-audit.py` three violations, one fewer than §6 records
  (`test-first`'s description now fits); `qa-version-check.py` `OK`; `qa-sample-lint.py` on the touched QA files `0 findings`.
  Naming `CLAUDE.md` to `skill-lint.py` prints two R13 lines, because it reads the file as an agent; the committed version does too.
- **Text sweep, every hit read.** What is left: `CLAUDE.md`'s own ban; where a *criterion*, a permission or an error slug is
  written down (`api-surface-plan`, `experience-plan`, the catalog's example body, `system-plan-format.md`, a fixture); test plans
  and manual suites, which still cover every criterion (`plan-format.md`, the template, `qa/manual`, `feature-file-writer`);
  `test-first` and `test-audit`, which state the new rule; `performance`, about traffic mix.
- **Unverified:** whether agents follow the text (`E1`).

### W2 — The .NET writers, reviewers and agents follow the new standard

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** A .NET API suite written from an OpenAPI document by `qa-api-dotnet`'s steps gets rule tests and one route walk, every .NET test-writing skill and agent points at `test-shapes`, and the audit checklist reports what §2 excludes.
**Depends on:** S1, W1
**Budget:** ~145k — session start and `CLAUDE.md` 34k; writer, its two references, Playwright API skill (16k), four agents (12k), two review skills (3k), checklist (15k), rules and shapes (10k), edits (35k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every touched file; BASE dotnet; LINT.

- Writer: replace "Scenario sets" and the per-endpoint lists by a first step that lists rules and access decisions from the source of truth, with what was left out and why. The oracle table gets one row per rule.
- Writer: remove the canonical example that does not exist and the trading-account, card-tokenizing and vendor-specific error conventions (row 28). Templates that a shape now shows are deleted and pointed at.
- `qa-api-dotnet`: the spec input mode builds DTOs, clients and the route walk, then a case list per rule. All four agents load `test-shapes` in the authoring step.
- Reviewers: the checks of §3, and "candidate to delete" for §2.
- Checklist: H6 and I6 no longer ask for negative tests per area; add the rules of §3 that have a search pattern; A3 names FluentAssertions as banned.
- Remove story and severity from every template (D5), and correct `qa/reporting/dotnet/skills/test-reports/SKILL.md` where it demands them.

**Not in W2:** client, scaffold, BDD and CI gaps (T1); samples of the other skills (N1–N7).

**As built (2026-12-26):** the writer starts from a list of rules and access decisions, `qa-api-dotnet` works from it, and both
reviewers and the checklist report what §2 excludes; D15.
- **Writer:** `SKILL.md` rewritten; its `details.md`, with the fence that did not parse, is replaced by `templates.md`, which
  holds only what no shape shows: a state change, a deletion, a filter over reference data, a named permission.
- **Playwright API skill:** an asynchronous `BaseApiClient` with `ReadProblemAsync`, one client per identity, and the route walk over
  `FetchAsync`; the base class runs the cleanup registry and sets `MaxRedirects = 0`.
- **Checklist:** new rows B13–B15, H14, H15, I15–I17, J15, N9 and N10; A3, A11, B2, H6, H9, I6, L2 and N1 reworded; no id renumbered.
- **More than the task named:** the BDD, LLM and performance agents name `analyzers.md`, and `qa-reporting-dotnet` no longer tags by severity.
- **Proof, templates:** copied into the shape project with the files of `analyzers.md`, `-warnaserror`: 0 warnings, 0 errors, and an added
  `var` fails with `IDE0008`. Against the sample API the state-change and deletion templates pass. The Playwright variant:
  `Passed: 6, Failed: 0`; with the leak on, `Failed: 2, Passed: 4`, each naming `GET /admin/orders/export answered 200 OK`.
- **Proof, checklist:** the new and changed search patterns were run on one file with the faults planted and on the shapes: each planted
  fault is found, and the shapes give no false hit on the *B*, *I* and *N* rows. No fault was planted for A3, H14, N10 or I17's `*Calculator`.
- **Checks:** SAMPLES `0 findings` on 22 of the 24 touched files, the other two as D15 says; PARSE `34 samples, 0 new, 0 known`; the .NET
  baseline fell from 1,353 to 1,309; LINT clean, `token-audit.py` with the three violations `W1` left. Largest agent 12,817 characters.
- **Unverified:** no agent has written a suite from these steps (`E1`). The filter and named-permission templates build and cannot pass
  against the sample API, which has no such routes. The Selenium, Appium and report samples only parse.

### W3 — The Java writers, reviewers and agents follow the new standard

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** A Java API suite written from an OpenAPI document by `qa-api-java`'s steps gets rule tests and one route walk, every Java test-writing skill and agent points at `test-shapes`, and none of these files names AssertJ or `src/main/java`.
**Depends on:** S2, W1
**Budget:** ~115k — session start and `CLAUDE.md` 34k; writer and references, Playwright API skill (13k), four agents (11k), review skills (3k), rules and shapes (10k), edits (32k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every touched file; BASE java; LINT.

- Writer: replace the scenario matrix, the CRUD additions and the read-only set by the list of rules and access decisions. Its samples become TestNG assertions with `alwaysRun = true` on hooks (row 12).
- Remove the `Map<String, Object>` overload from the writer and the Playwright API skill (row 6). A malformed body is a raw string sent by one named client method, for a rule that needs it.
- Agents: load `test-shapes` in the authoring step; the spec input mode as in §2. `qa-mobile-java.md:24,34` writes to `src/test/java`.
- Reviewers: the checks of §3, and "candidate to delete" for §2.
- Remove story and severity from templates (D5) and correct `qa/reporting/java/skills/test-reports/SKILL.md` where it demands them.

**Not in W3:** client, scaffold, BDD and CI gaps (T2); samples of the other skills (J1–J6).
**As built (2026-12-26):** the Java writer starts from a list of rules and access decisions, `qa-api-java` works from it, and both reviewers
report what §2 excludes; D19.
- **Writer:** `SKILL.md` rewritten, with a new `references/templates.md`: the four rules no shape shows, and a body refused as sent, through
  one client method that takes the text. The endpoint check in `generation-checks.md` reads the `*_PATH` constants the shapes use.
- **Playwright API skill:** rewritten, with a new `references/templates.md`: a `BaseApiClient` on the context, one client per identity, and what
  the route walk changes.
- **The case id is `@TmsLink`** in `qa-java.md`, five shape and journey tests, `journey-tests.md`, the Playwright skill and `test-reports`.
- **Agents:** all seven name `qa-java-lint.md`; six load `test-shapes`; `qa-reporting-java` no longer tags by severity. The largest is 11,839 characters.
- **More than the task named:** the prose of `graphql`, `grpc`, `mobile-screen-objects`, `gherkin-step-code` and the Selenium and Appium skills no longer
  sends code to `src/main/java` or names AssertJ. The Selenium samples assert with TestNG.
- **Not reached:** AssertJ is still in the samples of `graphql`, `grpc` (its dependency line too), `gherkin-step-code`, `mobile-screen-objects`,
  `desktop-window-objects` and in the Appium assets. They belong to T2, J3 and J5, whose prompts say so.
- **Proof, templates:** run in the shape project against the sample API: 14 tests, 2 failed, the filter and the named permission, for which the
  sample API has no route. The Playwright variant: its 2 rule tests and 4 walk tests pass; with the leak on, 2 walk tests fail, each naming
  `GET /admin/orders/export answered 200`. The Playwright assets and the Selenium samples (missing classes stubbed) compile.
- **Checks:** SAMPLES has findings on 6 of the touched files only, the samples named above; PARSE `113 samples, 0 new, 0 known`; the Java
  baseline fell from 806 to 777; LINT clean, `token-audit.py` with the three violations it had.
- **Unverified:** no agent has written a suite from these steps (`E1`). The `RefundRuleTest` sample in `test-reports` only parses, and so do the
  signed-body method and its Playwright form with bytes.

### T1 — The small .NET gaps, and scaffolds that enforce the style

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** A suite scaffolded from the .NET API and UI setup skills fails its build on `var` and on a StyleCop finding, installs no FluentAssertions, and rows 20–25 of §1.3 each have a recipe in the .NET skills.
**Depends on:** W2
**Budget:** ~155k — session start and `CLAUDE.md` 34k; API and UI setup (15k), client writer (5k), BDD skills (8k), CI skill (8k), web UI skill (4k), scaffold builds (20k), package pages (12k), edits (28k), churn ×1.2; if it runs over, the CI recipes are the part to split off.
**Gate: own tests** — both scaffolds generated in the scratchpad: `dotnet build` clean, then failing on an added `var`; the workflow YAML parses; SAMPLES and PARSE on every touched file; BASE dotnet; LINT.

- Scaffolds: FluentAssertions out; `StyleCop.Analyzers`, `stylecop.json`, the `var` rule and `EnforceCodeStyleInBuild` in.
- Client writer: API key and custom header; v1 beside v2.
- Web UI: the new tab, in Playwright and Selenium. BDD: the steps rule, with one sample.
- CI: the private feed and the manual run with its two lists, for GitHub and Azure.

**Not in T1:** Java (T2); samples of other skills (N1–N7).

**As built (2026-12-26):** both scaffolds take the analyzer set from `api-project-setup/references/analyzers.md`, which now holds the four pins as
`PackageVersion` lines, and rows 20–25 of §1.3 each have a .NET recipe; D17.
- **Proof, API scaffold:** generated from the skill's own commands and fences: 0 warnings, 0 errors; its smoke test passes against the sample
  API (`Passed: 1`). An added `var` fails with `IDE0008`, extra blank lines with `SA1507`. FluentAssertions is named only as a banned symbol.
- **Proof, UI scaffold:** the same with the Playwright assets: 0 warnings, 0 errors, then `IDE0008` and `SA1507`. The Reqnroll project of
  `bdd-project-scaffold` builds clean beside it, with `hooks.md` corrected (eight `var`, member order, blank lines).
- **Proof, client:** the template, the API-key client, the `V2` client and the trace interceptor build in the shape project with warnings as
  errors, and its 13 tests still pass. A test against a local listener received `X-Api-Key: key-1` and `traceparent`, and no `Authorization`.
- **Proof, new tab:** both samples ran against a local page, Playwright 1.63 and Selenium on headless Chrome: `Passed: 1` each.
- **Proof, CI:** the 17 YAML blocks of the two references parse and `actionlint` reports nothing on the six workflows. A restore against a local feed
  sent the user and token of `NuGetPackageSourceCredentials_company`; without the mapping it fails with `NU1507`.
- **Checks:** SAMPLES `0 findings` and PARSE `0 new, 0 known` on the touched files; the .NET baseline fell from 1,309 to 1,286; LINT clean, `token-audit.py`
  with the three violations `W1` left. `api-project-setup` was over the size limit, so its multi-module section is now `references/multi-module.md`.
- **More than the task named:** `dotnet new sln` writes a `.slnx` on SDK 10, so both layouts say so; the template's `Class1.cs` fails StyleCop and is
  deleted; the API scaffold's smoke test goes through a `HealthClient` on the shapes' base client; two Selenium constructors moved for `SA1128`.
- **Found, not fixed:** the Appium assets fail the analyzer set with 40 errors, and `NBomber` 6.0.0 brings a `MessagePack` with known vulnerabilities, which
  is an error on restore (`NU1902`, `NU1903`): both in `N6`'s prompt. NuGet has `Microsoft.Playwright.NUnit` 1.66.1, while the Playwright skill
  says 1.64 is not there yet; the 1.63 pin is `qa-version-check.py`'s and stays.
- **Unverified:** no pipeline ran on GitHub or Azure, so the two lists, the vault per environment, `NuGetAuthenticate@1` and the image's secret mount are
  read from the vendors' pages; Azure's template expressions only parse. `AspectInjector` was off in every build here, so no Allure weave. The Selenium
  lane was built as pages and one test: no skill shows its `BaseTest` or `DriverFactory`.

### T2 — The small Java gaps, and scaffolds on TestNG assertions

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The Java API and UI scaffolds build and run without AssertJ, carry a README and an opt-in for untrusted certificates that production refuses, and rows 20–24 and 26 of §1.3 each have a recipe in the Java skills.
**Depends on:** W3
**Budget:** ~145k — session start and `CLAUDE.md` 34k; API and UI setup with assets (16k), client writer (5k), BDD skills (10k), CI skill (8k), web UI skills (7k), scaffold builds (18k), edits (28k), churn ×1.2.
**Gate: own tests** — both scaffolds generated in the scratchpad and built in the Gradle image, the API one with its health test against the sample API; the workflow YAML parses; SAMPLES and PARSE on every touched file; BASE java; LINT.

- Scaffolds: AssertJ out of the pins, `HealthTest.java` and the samples; a README; the certificate option behind an environment flag.
- Client writer: API key and custom header; v1 beside v2; the `Map` body gives way to a DTO or a raw string (row 6).
- Web UI: the new tab, in Playwright and Selenium. Selenium uses Selenium Manager, like .NET, and WebDriverManager goes.
- BDD: the steps rule, with one sample. CI: the private feed and the manual run with its two lists.

**Not in T2:** .NET (T1); samples of other skills (J1–J6).

**As built (2026-12-26):**
- **Built:** both scaffolds without AssertJ, each with `assets/README.md`, the certificate option, tiers and Checkstyle wired from `api-project-setup/references/lint.md`; the API one
  also with `allure.properties`. `api-client-writer/SKILL.md` rewritten on the shapes' base client ("An API key or a custom header", "v1 beside v2"). "A link that opens a new tab" in the
  Playwright and Selenium skills; WebDriverManager gone. The steps rule in `gherkin-step-code/SKILL.md`, pointing at `ShippedOrderSteps.java`. "A private package feed" in the Java
  `ci-pipelines/SKILL.md`, "The manual run" and the feed's credential in its two host pages. D20 says what differs.
- **Proof, scaffolds** (`gradle:9.6.0-jdk21`, `-Xlint:all,-processing -Werror`): both compile and pass `checkstyleTest`; a planted class is red with six of the seven ids. The API smoke
  passes against the sample API, its expected value set to that API's `up`. The UI scaffold passes 3 of 3 (login twice, and the new tab) in Chromium against a scratch page. Both fat jars run.
- **Proof, certificates**, against a self-signed server: off is `SSLHandshakeException`; on passes; `production` is "refused for production"; no `TEST_ENVIRONMENT` is "not set".
- **Proof, the rest:** the shapes run again, 10 TestNG and 3 Cucumber green, exactly two red with the leak on. An API key sent by `PartnerOrderClient` arrives and is in no Allure
  file; without the `blacklistHeader` line it is in one. Selenium's new tab passes in Chrome with Selenium Manager. The BDD scaffold runs; a second method with a step's text gives
  `DuplicateStepDefinitionException`. A private feed with basic auth: right credential builds, none or a wrong one fails, and the build secret is not in the image's history.
- **Checks:** SAMPLES `0 findings`; PARSE `39 samples, 0 new, 1 known` (`fat-jar-and-container.md:65`, J5's); BASE java from 777 to 770; `actionlint` clean on the seven workflows,
  every Azure block parses; LINT clean, `token-audit.py` with its three known violations.
- **More than the task named:** `AuthSetup`'s `try` moved out of its hook, which the style check forbids; the container commands pass `TEST_ENVIRONMENT`.
- **Found, not fixed:** `test-login-tokens`' `TokenAuthSetup` has the same `try` in a hook (J4's prompt). `perf` on Azure reads `$(API_BASE_URL)`, which no step of that job sets, in
  Java and .NET (J5's and N6's prompts). `visual-regression` still reads the single vault `kv-qa` (J6's prompt). A Java pull request runs every tier, where `ci-conventions` wants
  `smoke`. A test class without a shard group runs in no shard. `skill-lint.py` takes an asset README passed as a file for an agent (R13); run on the folder it is clean.
- **Unverified:** no pipeline ran on GitHub or Azure, so the lists, the vault per environment and `System.AccessToken` as the feed's password are read from the vendors' pages. No
  browser ran inside the Gradle image: the UI and Selenium runs used the build's classes on this Mac.

### N1 — .NET samples: messaging

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/messaging-testing/`, every sample there parses, and each still teaches what it taught.
**Depends on:** T1
**Budget:** ~140k — session start and `CLAUDE.md` 34k; 4 files (36k), rules and shapes (8k), about 116 `var` and 89 comments (45k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- Deserializing moves from the test into the consumer probe, which returns a typed message.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N1:** other skill folders.

**As built (2026-12-26):**
- **Built:** the four pages, 50 samples. Each has a seeder and a typed probe (`KafkaProbe`, `RabbitProbe`, `ServiceBusProbe`, `SqsProbe`); 122 comments
  went to the prose or away; D18 says which tests changed subject. The envelope tests merged into their neighbour. No exemption, no new `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `50 samples, 0 new, 0 known`; BASE dotnet from 1,286 to 1,008; LINT clean, `token-audit.py` with the three
  violations it had.
- **Proof of the types, which PARSE cannot give:** every fence compiled in a scratch project per page, nullable on, 0 errors, with stubs for the system
  under test only: `Confluent.Kafka` 2.16.0, `RabbitMQ.Client` 7.3.1, `Azure.Messaging.ServiceBus` 7.21.0, `AWSSDK.SQS` 4.1.100.1, Testcontainers 4.17.0,
  `NUnit` 4.4.0, on `net10.0`.
- **Faults found in the old samples, fixed here:** `WaitFor.Async` and `RabbitProbe` ended a wait in `TaskCanceledException`, never in their own
  message or `null`, because the poll's `Task.Delay` held the timeout's token (run and seen); the Kafka tests read "the first record", which could be an
  earlier test's; "exactly 3" stopped reading at 3; `Messages` is `null`, not empty, in AWS SDK v4 (vendor's migration page); queues the tests used were not declared.
- **Found, not fixed:** the same `WaitFor` fault is in `file-storage-testing/references/{s3,azure-blob}.md` (`N2`) and `db-testing/{connection,verification-queries}`
  (`N3`): both prompts say so. NuGet has `NUnit` 5.0.0; the pages stay on 4.x, as the rules do.
- **Unverified:** no sample ran against a broker.

### N2 — .NET samples: file storage and email

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{file-storage-testing,email-testing}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** N1
**Budget:** ~145k — session start and `CLAUDE.md` 34k; 6 files (38k), rules and shapes (8k), about 71 `var` and 59 comments (45k), churn ×1.2; split between the two folders if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- `new HttpClient()` in a storage test becomes a download client or probe.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N2:** other skill folders.

**As built (2026-12-26):**
- **Built:** six pages, 0 findings (they had 185). Both storage pages have a seeder, a typed probe (`ObjectSeeder`/`ObjectProbe`, `BlobSeeder`/`BlobProbe`)
  and a `DownloadClient` in place of `new HttpClient()`. `html-snapshots.md` was clean and is untouched. D19 says which tests changed subject. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `62 samples, 0 new, 0 known`; BASE dotnet from 1,008 to 823; LINT clean, `token-audit.py` with the three violations it had.
- **Proof of the types:** every fence of the six pages compiled in a scratch project per page, nullable on, 0 errors, with stubs for the system under test only:
  `AWSSDK.S3` 4.1.100.2, `Azure.Storage.Blobs` 12.30.2, `Azure.Storage.Queues` 12.28.2, `MailKit` 5.2.0, `Mailosaur` 9.2.1, `SendGrid` 9.29.3, Testcontainers 4.17.0,
  `NUnit` 4.6.1, on `net10.0`.
- **Run as tests, against containers and a stub application:** the 10 S3 samples (LocalStack 3.5), the 9 local Blob samples (Azurite 3.31.0), the 3 Mailpit samples
  and the 2 offline SendGrid samples pass. With no worker, the thumbnail test ends in `WaitFor`'s own message.
- **Faults the run or the compiler found in the old samples, fixed here:** LocalStack does not check presigned URLs unless `S3_SKIP_SIGNATURE_VALIDATION=0`, so an
  expired link answered `200`; the SDK signs an `https` link for an `http` `ServiceURL`; `TransferUtility` splits from 16 MB, so the 12 MB sample was never multipart;
  `Versions` is `null` on an empty bucket; the first message on the queue was `s3:TestEvent`; Azurite refuses the API version of a newer SDK without
  `--skipApiVersionCheck`; Event Grid's queue message was read without base64; `MessageSearchParams` and `MessageLink` do not exist in the Mailosaur .NET SDK; the
  Mailpit container was `static` and disposed by the first fixture; the activation tests asserted a `token=` the extractor had already required.
- **Unverified:** nothing ran against real Azure (the Event Grid sample; its base64 encoding is inferred from Microsoft's CycleCloud sample, no page states it), Gmail,
  Mailosaur or SendGrid (the two live checks need a key).

### N3 — .NET samples: GraphQL, gRPC, contracts, data and the database

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{api-contract-testing,api-models,data-driven-testing,test-data-builder,db-testing,aspire-testing,inhouse-framework-conventions}/` and `api-test-author/{graphql,grpc,review}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** N2
**Budget:** ~140k — session start and `CLAUDE.md` 34k; up to 12 files (40k), rules and shapes (8k), about 70 `var`, 37 comments, 30 names (40k), churn ×1.2; split at `db-testing` if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- `db-testing` opens with §3 rule 7: the question "does the API show this?" comes before any probe (row 18).
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N3:** `api-test-author/{writer,playwright}`, done in W2.

**As built (2026-12-26):**
- **Built:** thirteen pages, 0 findings (they had 150). `review/SKILL.md` was clean and is untouched. D21 says what changed subject. No exemption; the `bad` marker is
  on the seven anti-examples of `verification-queries` and nowhere else.
- **Proof:** SAMPLES `0 findings`; PARSE `79 samples, 0 new, 0 known`; BASE dotnet from 823 to 672; LINT clean, `token-audit.py` with the three violations it had.
  `graphql/SKILL.md` has 15,509 characters, `grpc/SKILL.md` about 15,920, `data-driven-testing/SKILL.md` 15,922.
- **Proof of the types:** every fence compiled in a scratch project per page, nullable on, 0 errors, on `net10.0`, with stubs for the system under test only: `Dapper` 2.1.100,
  `Respawn` 7.0.0, Testcontainers 4.17.0, `MongoDB.Driver` 3.14.2, `PactNet` 5.1.0, `CsvHelper` 33.1.0, `ClosedXML` 0.105.1, `Bogus` 35.6.5, `Aspire.Hosting.Testing` 13.6.5,
  `Grpc.Net.Client` 2.85.0, `Microsoft.Playwright.NUnit` 1.63.0, `NUnit` 4.6.1.
- **Run as tests, all green:** the database pages on Postgres 17.2 and Mongo 7.0; both Pact sides, the provider against a real Pact Broker, result published; the CSV, JSON and Excel
  rows; the Aspire samples on a real AppHost with two APIs and Mailpit; GraphQL and gRPC against stub servers; the Accelerator page in Chromium.
- **Faults the run or the compiler found in the old samples, fixed here:**
  - *database:* `WaitForAsync` never reached its own message; the container was `static` and disposed by the first fixture; Respawn 7 has no `ResetAsync(string)`; a positional
    row with a `DateTimeOffset` throws in Dapper, because Npgsql hands it a `DateTime`; dropping a Mongo collection drops its unique indexes, which the page said it kept.
  - *contracts and rows:* `PublishResults(sha, branches)` does not exist, and the publish command had a comment after its line continuation; `Map(m => m.Region)` in a CsvHelper
    map throws on a positional record.
  - *GraphQL and gRPC:* an error's `path` arrives as `JsonElement`, so comparing it with strings always failed; an empty `401` body threw before the test saw the status; the
    persisted-query test passed once per server; there is no `Grpc.StatusProto` namespace; `Grpc.Tools` 2.66 has no `protoc` that runs on Apple silicon without Rosetta, so the
    four gRPC pins moved to today's.
  - *DTOs:* a PATCH body sent `null` for every field the test did not set.
- **Found, not fixed:** `time-and-concurrency-testing/SKILL.md` calls `DbWaits.WaitForRowAsync`, which is gone (`N5`'s prompt says so). `CsvHelper` 34 is a rewrite without `ClassMap`;
  the page stays on 33.x. Several titles here still say ".NET 8", which is out of support. The Java pages share some of these faults (`J3`'s prompt lists them).
- **Unverified:** no real GraphQL server (Apollo's error codes were read in its source) and no real gRPC service; the SQL Server fence and the custom wait only compile; Allure's
  weaver was off, since it does not run on this Mac; no .NET 8 or 9 build.

### N4 — .NET samples: payment, sign-in tokens, network and streams

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{payment-testing,test-login-tokens,network-mocking,realtime-stream-testing}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** N3
**Budget:** ~140k — session start and `CLAUDE.md` 34k; up to 9 files (40k), rules and shapes (8k), about 140 `var` (42k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N4:** other skill folders.

**As built (2026-12-26):**
- **Built:** eight pages, 0 findings (they had 158), and the prose of three of the four `SKILL.md`; `network-mocking/SKILL.md` is untouched. D23 says what changed subject. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `52 samples, 0 new, 0 known`; BASE dotnet from 672 to 514; LINT clean, `token-audit.py` with the three violations it had.
- **Proof of the types:** every fence compiled in three scratch projects, nullable on, 0 warnings, on `net10.0`, on top of the `test-shapes` and Playwright assets: `Stripe.net` 53.1.0,
  `RestSharp` 114.1.0, `Auth0.AuthenticationApi` 7.51.0, `Microsoft.Playwright.NUnit` 1.63.0, `Titanium.Web.Proxy` 7.0.22, `Selenium.WebDriver` 4.51.0,
  `Microsoft.AspNetCore.SignalR.Client` 10.0.16, `NUnit` 4.6.1.
- **Run as tests, all green,** against one stub application (shop, Stripe API, Auth0 with a signed ID token, sockets, hub, SSE, pages): the payment and webhook tests, both token grants and the
  device flow, the realtime pages, and the browser pages in Chromium. The routing and stream tests pass in WebKit too. The TLS and header samples ran against a public site, the proxy also over HTTPS.
  Six defects put into the stub on purpose (a key ignored, an event applied twice, cached prices, a repeated alert, a fourth quote, a feed that never closes) each failed their test.
- **Faults the run or the compiler found in the old samples, fixed here:**
  - *streams:* the ticker test closed the socket itself, so `NormalClosure` was always there and a fourth tick was never seen.
  - *network:* `.Where(url.IsMatch)` is ambiguous on .NET 10; `ProxiedClients` lacked `using System.Net`; the cached-avatar test turned the cache off, so it proved Chrome and not the application.
  - *tokens:* `ClientSecret` is not nullable; the API was called at `AUTH0_AUDIENCE`, an identifier; the SDK refuses a password grant with no ID token, so `openid` stays in the scope.
  - *payment:* `RestSharp` was pinned to 112.1.0, two majors behind the scaffold.
- **Found, not fixed:** `Titanium.Web.Proxy` 8, `Stripe.net` 53.3 and `Selenium.WebDriver` 4.55 are out; the pages keep their pins. `api-client-writer`'s tree puts `CachedTokenProvider.cs` in
  `Clients/`, this page in `Support/Auth/`.
- **Unverified:** nothing ran against real Stripe (cards, test clocks, `stripe listen`, its iframe markup) or a real Auth0 tenant. Firefox did not start on this Mac. In the scratch copies only, the
  Stripe and Auth0 addresses were pointed at the stub, and Allure's weaver was off.

### N5 — .NET samples: failure, flags, time, language, analytics and security

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{failure-injection-testing,feature-flag-testing,time-and-concurrency-testing,language-testing,analytics-testing,security-testing,test-quality-check}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** N4
**Budget:** ~140k — session start and `CLAUDE.md` 34k; flagged parts of about 14 files (35k), rules and shapes (8k), FluentAssertions in two skills, `var`, comments, one loop (45k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- FluentAssertions leaves `failure-injection-testing` and `feature-flag-testing` for NUnit constraints (row 3).
- `permission-testing` teaches the route walk first, then whose data and named permissions.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N5:** other skill folders.

**As built (2026-12-26):**
- **Built:** sixteen pages, 0 findings (they had 214). D26 says what changed subject. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `58 samples, 0 new, 0 known`; BASE dotnet from 514 to 300; LINT clean, `token-audit.py` with the three violations it had.
- **Proof of the types:** the C# test and support fences compiled on `net10.0`, nullable on: `ToxiproxyNetCore` 1.0.50, `Testcontainers` 4.17.0, `Polly` 8.9.1, `Npgsql` 10.0.4, `OpenFeature` 2.14.2,
  `LaunchDarkly.ServerSdk` 8.19.0, `Microsoft.Playwright.NUnit` 1.63.0, `ICU4N` 60.1.0-alpha.440, `MessageFormat` 8.0.1, `NUnit` 4.6.1.
- **Run as tests, all green:** the fault tests against real Postgres and Toxiproxy; the flags; time, race and access against a stub API; language and analytics against a stub site in Chromium and WebKit;
  the ZAP scan with the real image; the NuGet scan on real packages; Stryker.NET 5.2.0 on the page's own example. More than twenty defects put in on purpose (a leaked invoice, a double seat, credits returned twice,
  a hit before consent, a missing translation, no CSP header) each failed the test meant for it.
- **Faults the run or the compiler found in the old samples, fixed here:**
  - *failure injection:* the pinned `Toxiproxy.Net` 2.1.0 does not exist, nor does `ControlPort`; `MaxRetryAttempts = 3` is four attempts; Npgsql reconnected without TLS and hid the fault.
  - *flags:* the LaunchDarkly provider takes a `Configuration`, not a client; fixtures shared one OpenFeature domain and overwrote each other.
  - *language:* ICU4N keeps `MessageFormat` internal and has no `PluralRules.ForLocale`, so the plural page never compiled.
  - *passive scan:* `passive-scan.py` does not exist. Our rename of the skill also renamed ZAP's `zap-baseline.py`. On Linux the scanner cannot write the runner's temp folder, then exits `0` with no report.
  - *dependency scan:* a project that was never restored lists no findings and passed; with the audit gate on, the scan needs `--no-restore`. The test ran in its own output folder, where there is no project.
  - *mutation:* `excluded-mutations` stops Stryker with an error, it is `ignore-mutations`; there is no `--timeout`; the score formula counted a timeout as a survivor.
- **Found, not fixed:** `qa/_shared/security-testing/active-scan/SKILL.md:61,64` still names `passive-scan.py` (given to `G1`), and so do the Java pages (`J5`) and the frozen TypeScript ones.
- **Unverified:** `CronJobRunner` (no cluster) and the SQS seeder (a fake queue) only compiled; nothing ran against real LaunchDarkly, Google Analytics or GitHub Actions. That a mounted private folder is
  unwritable was shown on a Docker volume, not on a Linux runner. Allure's weaver was off.

### N6 — .NET samples: AI, mobile, desktop, performance, reports and CI

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{ai-feature-testing,ai-answer-quality-testing,mobile-*,desktop-*,device-cloud,performance-project-setup,load-testing,benchmarks,production-uptime-checks}/`, `ui-test-author/appium/`, `qa/reporting/dotnet/` and `qa/cicd/dotnet/`, every sample there parses, and each still teaches what it taught.
**Depends on:** N5
**Budget:** ~135k — session start and `CLAUDE.md` 34k; flagged parts of about 30 files (38k), rules and shapes (8k), edits (40k), churn ×1.2; split at the AI skills if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- The blocking `.Result!` at `desktop-window-objects/SKILL.md:163` becomes an awaited call.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N6:** web UI skills (N7).

**As built (2026-12-26):**
- **Built:** the skill folders in scope, the Appium lane with its assets, and the reporting and CI pages: 0 findings (they had 195) and the three P01 fences parse. D27 says what changed subject. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `86 samples, 0 new, 0 known`; BASE dotnet from 300 to 102, all in `N7`'s files; LINT clean, `token-audit.py` with its three known violations. It also lists
  `qa-java`'s `failure-injection-testing` and `distributed-app-testing`, which another task of this plan has open.
- **Proof of the types:** built with the analyzer set, warnings as errors, 0 errors: the Appium assets (40 before), the native-feature, device-cloud, Appium desktop and FlaUI 5.0.0 fences, the load, AI and uptime
  samples, `TelemetryLinks`. The mobile and load scaffolds were created with the pages' own commands and build; the load one has no vulnerable package (`NBomber` 6.7.1).
- **Run:** the load scenarios against a stub: healthy exits `0`, a service answering `503` exits `1`. The five in-code AI tests against a stub of the Messages API, and the retrieval test on a made-up ranking: 6 pass. promptfoo 0.128.0 with its `echo` provider: a failing
  case turned the gate red, with its reason in the message.
- **Faults the compiler or a run found in the old samples, fixed here:**
  - *load:* a threshold on `"503"` never matched, the status is recorded as `ServiceUnavailable`; the `InfluxDBSink(url, db)` constructor and the `NBomber.Sinks.Loki` package do not exist; the report path in CI was wrong.
  - *mobile:* `dotnet new nunit` fails restore under central versions, and the assets' project file was never copied. The desktop page had the same first fault.
  - *Ragas:* `raise SystemExit(1) if fails else print(…)` raises on success too, so that gate could never pass.
  - *CI:* the Azure k6 job now fetches its address from `kv-qa-staging`.
- **Outside the named scope:** one line each in `rules/performance.md`, `rules/desktop-tests.md` and `agents/qa-llm-dotnet.md`, which contradicted what the samples now show.
- **Unverified:** nothing ran on a device, on Windows, on a device cloud or against the real Claude API; the red-team, DeepEval and Ragas gates, the InfluxDB sink and the uptime probe only compiled; the Azure job only parses as YAML.
  Allure's weaver was off.

### N7 — .NET samples: web UI, visual, accessibility and evidence

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for the rest of `qa/dotnet/` and `qa/_shared/webmcp-testing/`'s C# files, every sample there parses, and each still teaches what it taught.
**Depends on:** N6
**Budget:** ~135k — session start and `CLAUDE.md` 34k; flagged parts of about 30 files (38k), rules and shapes (8k), edits (40k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.

- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- After this task the .NET baseline is empty. Whatever is left in it is fixed here.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in N7:** Java.

**As built (2026-12-26):**
- **Built:** the 17 files in scope have 0 findings (they had 102). `tools/qa-sample-baseline-dotnet.json` is `{}`, and the .NET exemption file holds no line. D28 says what changed subject.
- **Proof:** SAMPLES and BASE dotnet `0 findings`; PARSE over all of `qa/dotnet`, `qa/cicd/dotnet` and `qa/reporting/dotnet`: `545 samples, 0 new, 0 known`; LINT clean, `token-audit.py` with five known violations, none in a file of this task.
- **Proof of the types:** the C# of the touched pages built with the analyzer set, warnings as errors, against the real packages (Playwright 1.63, axe 4.13, Eyes 1.37.49, ImageSharpCompare, BrowserStackLocal, Appium.WebDriver 9, Testcontainers 4.16, WireMock.Net 2.36).
- **Run:** the sign-up accessibility, responsive and public-page samples against a stub site: 21 pass. The WebMCP asset in Chromium 153: 4 pass. `OrderPaymentTests` against a stand-in service image, with the
  migration, Postgres 18 and the downstream stub: passes.
- **Faults the compiler or a run found in the old samples, fixed here:**
  - *Applitools:* `EyesConfig` did not compile, `TestResultContainer` also exists in `Allure.Net.Commons`; it has an alias now.
  - *Style:* `NavVariant` and `VisualDiff` have a file of their own (`SA1649`, `SA1402`), and `trace-correlation.md` awaits `WriteLineAsync` (`VSTHRD103`).
  - *Appium recording:* `ExecuteScript` can return null, so the two stop calls throw with a message.
  - *`BROWSER=true`*, which some shells and agents set, fails every Playwright .NET test; `lifecycle.md` §5 says so.
- **Outside the 17 files:** `ui-test-author/playwright/SKILL.md` (one line with a raw status), and `webmcp-testing/SKILL.md` and `references/dotnet.md` (the missing hint).
- **Unverified:** nothing ran against BrowserStack, Applitools, Lighthouse or a device; the visual comparison, the receipt recording, the trace correlation and `ServiceProcess` only compiled. Allure's weaver was off.

### J1 — Java samples: messaging

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/messaging-testing/`, every sample there parses, and each still teaches what it taught.
**Depends on:** T2
**Budget:** ~130k — session start and `CLAUDE.md` 34k; 4 files (34k), rules and shapes (8k), about 80 AssertJ lines and 82 comments (40k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- The poll at `rabbitmq.md:206` waits on a condition with Awaitility.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J1:** other skill folders.

**As built (2026-12-26):**
- **Built:** the four pages, 50 samples, each with a seeder and a typed probe (`KafkaProbe`, `RabbitProbe`, `ServiceBusProbe`, `SqsProbe`). The tests that proved the broker, and the
  envelope tests, went the way D18 says; D22 says what is Java's own. The hand-rolled poll of `rabbitmq.md` is Awaitility's. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings` (207 before); PARSE `50 samples, 0 new, 0 known`; BASE java from 770 to 563; LINT clean, `token-audit.py` with its three known violations.
- **Proof of the types:** every fence compiled with `-Xlint:all` and no warning: Testcontainers 2.0.5, `kafka-clients` 4.4.0, `amqp-client` 5.39.0, `azure-messaging-servicebus` 7.19.2,
  AWS SDK 2.61.7, Awaitility 4.4.1, TestNG 7.12.0, with stubs for the system under test only.
- **Proof by a run**, with a small working publisher and consumer: all Kafka, RabbitMQ and SQS tests pass, on `cp-kafka:7.6.1`, `rabbitmq:3.13-management` and `localstack:3.5`. An empty
  queue, a fourth message where three are expected and a body that does not fit each fail with the queue or topic, the count or the field in the message.
- **Faults found in the old samples, fixed here:** Kafka read "the first record"; "exactly 3" stopped at 3 on Kafka; `shipments`, `fulfilment`, `audit`, `orders.eu.q` and `orders.us.q` were
  used and not declared; `SubQueue.DEAD_LETTER` does not exist (`DEAD_LETTER_QUEUE`); the Service Bus emulator and its SQL Server shared no network, and the SQL image was `2022-latest`;
  a private `localstack` was read from a subclass; Spring Kafka's default dead-letter suffix is `-dlt` since 3.3.
- **Found, not fixed:** Testcontainers 1.20.4 or 1.x names in `file-storage-testing` (J2), `db-testing/testcontainers` (J3) and
  `failure-injection-testing` (J4): each prompt says so. Jackson reads a missing number of a record as `0`, so a probe does not notice a field the event left out; the assertion does.
- **Unverified:** no Service Bus sample ran: the emulator needs SQL Server beside it, and neither image is on this Mac.

### J2 — Java samples: file storage and email

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{file-storage-testing,email-testing}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** J1
**Budget:** ~135k — session start and `CLAUDE.md` 34k; 6 files (38k), rules and shapes (8k), about 49 AssertJ lines, 47 comments, 14 names (40k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J2:** other skill folders.

**As built (2026-12-26):**
- **Built:** the two storage pages and the four email pages the checker named (`html-snapshots.md` was clean and is untouched). Storage has a seeder, a typed probe and a
  `DownloadClient` per page (`ObjectSeeder`/`ObjectProbe`, `BlobSeeder`/`BlobProbe`/`BlobEventProbe`). D19 decides what each test proves; D24 says what is Java's own. One cell of
  `email-testing/SKILL.md` said Mailpit isolates by wiping the inbox, which its page forbids; it says "unique recipient" now. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings` (149 before); PARSE `61 samples, 0 new, 0 known`; BASE java from 563 to 414; LINT clean, `token-audit.py` with its three known violations.
- **Proof of the types:** every fence of the six pages compiled with `-Xlint:all`, no warning beyond the stubs' own: AWS SDK 2.61.7, `azure-storage-blob` 12.37.3,
  `azure-storage-queue` 12.32.3, Testcontainers 2.0.5, Awaitility 4.4.1, TestNG 7.12.0, `angus-mail` 2.0.5, `mailosaur-java` 9.2.0, `sendgrid-java` 4.10.3, Mockito 5.25.0,
  Spring Boot 3.5.16.
- **Proof by a run**, with a small stub application: the 10 S3 tests (LocalStack 3.5, the export's ETag ends in `-2`, so it went up in two parts), the 9 local Blob tests (Azurite
  3.31.0), the Mailpit test (v1.20.5, a real Spring context), the 3 IMAP tests (GreenMail over TLS, the inbox empty after them), the 2 offline SendGrid tests. `BlobEventProbe` read
  base64 events in Event Grid's shape off an Azurite queue.
- **Faults found in the old samples, fixed here:** no `S3AsyncClient` had `multipartEnabled(true)`, so the transfer manager never split at any size (the threshold is 8 MiB once it is on);
  LocalStack's unchecked presigned URLs; Azurite's API version, and `AzuriteContainer` overwrites `withCommand`, so the flag goes in through the create-command modifier; the unread `s3:TestEvent`;
  the Event Grid message read without base64; `emptyBucket` left delete markers; Mailpit's answers did not fit the strict mapper; `@Autowired` clients in the Gmail and Mailosaur tests, which no
  Spring context fills; the XOAUTH2 property was `sasl.mechanisms`, which does nothing alone (`mail.imaps.auth.mechanisms`); an IMAP date bound of "now" (D24); `mailosaur-java:7.+`.
- **Found, not fixed:** TestNG 7.13.0 deprecates `Assert`: see the open question. `D19` is used twice, by N2 and by W3.
- **Unverified:** nothing ran against Azure (the Event Grid test), Gmail, Mailosaur or SendGrid (the two live checks need a key).

### J3 — Java samples: GraphQL, gRPC, contracts, data and the database

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{api-contract-testing,api-models,data-driven-testing,test-data-builder,db-testing,inhouse-framework-conventions}/` and `api-test-author/{graphql,grpc,review}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** J2
**Budget:** ~140k — session start and `CLAUDE.md` 34k; up to 12 files (40k), rules and shapes (8k), about 81 AssertJ lines, 26 comments, 29 names (42k), churn ×1.2; split at `db-testing` if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- GraphQL DTOs become records (row 5) and variables a typed record, not a `Map` (row 6). GraphQL and gRPC code moves to `src/test/java` (row 7).
- `db-testing` opens with §3 rule 7 (row 18). Hooks get `alwaysRun = true`.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J3:** `api-test-author/{writer,playwright}`, done in W3.

**As built (2026-12-26):**
- **Built:** fourteen pages, 0 findings (they had 147); `review/SKILL.md` was clean and is untouched. D21 decides what each test proves, D25 says what is Java's own. No exemption; the `bad` marker is on
  the seven anti-examples of `verification-queries` and nowhere else. `api-models` has the shapes' flat tree, `New{Resource}Dto` and a PATCH body that leaves out what is not set.
- **Proof:** SAMPLES `0 findings`; PARSE `85 samples, 0 new, 0 known`; BASE java to 266 (414 after J2); LINT clean, `token-audit.py` with its three known violations.
  `graphql/SKILL.md` has 15,176 characters, `grpc/SKILL.md` 15,630, `data-driven-testing/SKILL.md` 15,947.
- **Proof of the types:** every Java fence but the counter-examples and the three of `inhouse-framework-conventions` compiled with `-Xlint:all`, with stubs for the system under test only: Pact 4.7.7,
  TestNG 7.12.0, Testcontainers 2.0.5, Spring Boot 3.5.16, `rider-spring` 1.44.0, Awaitility 4.4.1, OpenCSV 5.12.0, POI 5.5.1, Jackson 2.22.4, Lombok 1.18.48, Datafaker 2.7.0,
  grpc-java 1.86.0, protobuf 4.37.1. A generic record binds through `constructParametricType` (Jackson's page does not say so; the run does).
- **Proof by a run**, all green: the database pages on Postgres 17.2 and Mongo 7.0 with a real Spring context and Flyway; both Pact sides, the provider against a real Pact Broker, results published; the CSV,
  JSON, Excel and lazy rows; the builders; GraphQL and gRPC against stub servers. The stubs were broken once per rule (5 faults in the database application, 9 in GraphQL, 8 in gRPC): each turned its test red.
- **Faults found in the old samples, fixed here:**
  - *contracts:* `@VersionSelector` has no `mainBranch` or `deployedOrReleased` (it is `@PactBrokerConsumerVersionSelectors` with a `SelectorBuilder`); two imports named packages that do not exist; the
    Markdown report goes to the root of the file system without `reportDir`; a provider message returned as a `String` carries no metadata; the message provider class and method have to be `public`; HTTP and
    message pacts of one provider name both reach every verification class of that name.
  - *database:* `@TransactionConfiguration` and `PostgresFixture.Initializer` do not exist; there is no `org.testcontainers:testng`; TestNG cannot inject a `MongoTemplate` parameter; dropping a Mongo
    collection drops its unique indexes; `@DataSet(cleanBefore = true)` empties `flyway_schema_history`, and the next Spring context of the run then fails to start.
  - *GraphQL and gRPC:* the persisted-query test passed once per server; the deadline test proved the gRPC library. `annotations-api` is no longer needed.
  - *rows:* the Excel fence used a constructor `TaxCase` did not have.
- **Found, not fixed:** the first page of `api-contract-testing` still teaches JUnit 5 beside TestNG, because Pact's own runner is JUnit 5. TestNG 7.13.0 is still O-J2.
- **Unverified:** no real GraphQL server or gRPC service; the SQL Server fence and the custom wait only compile; the Accelerator page (`inhouse-framework-conventions`) only parses, since its three fences need
  the in-house library; Testcontainers 1.x and Spring Boot 4 were not built. One database run hung on a connection that Postgres never saw, while another task started containers; the rerun was green.

### J4 — Java samples: payment, tokens, network, streams, failure, flags, time, language and analytics

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{payment-testing,test-login-tokens,network-mocking,realtime-stream-testing,distributed-app-testing,failure-injection-testing,feature-flag-testing,time-and-concurrency-testing,language-testing,analytics-testing}/`, every sample there parses, and each still teaches what it taught.
**Depends on:** J3
**Budget:** ~150k — session start and `CLAUDE.md` 34k; flagged parts of about 17 files (42k), rules and shapes (8k), edits (45k), churn ×1.2; split at `failure-injection-testing` if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Raw status numbers in `distributed-app-testing` and `test-login-tokens` become `HttpStatus.SC_*`.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J4:** other skill folders.

**As built (2026-12-26):**
- **Built:** the ten folders have 0 findings; 21 pages changed and one is new (`distributed-app-testing/references/in-process-spring.md`). D29 says what is Java's own. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `108 samples, 0 new, 0 known`; BASE java from 266 to 133; LINT clean, `token-audit.py` with its three known violations.
- **Proof of the types:** every Java fence but two short snippets of `realtime-stream-testing/references/details.md` compiled with `-Xlint:all`, no warning from a page: TestNG 7.12.0, REST Assured 6.3.0,
  Awaitility 4.4.1, Testcontainers 2.0.5, Playwright 1.63, stripe-java 34.1.0, Gson 2.15.0, Jackson 2.22.4.
- **Proof by a run**, all green: payment, tokens, network, proxy, streams, time, language and analytics against a stub that serves the shop, Stripe's API, Auth0 and the sockets, with Chromium; the fault tests on
  real Postgres and Toxiproxy; the multi-service stack in Docker Compose with Mailpit. The stub was broken once per rule, some eighty faults: each turned its test red, with one exception. A store that is
  not idempotent stays green in the lost-connection test, because the toxic cuts the line before the commit; the same test does catch an order stored twice.
- **Faults the compiler or a run found, fixed here:**
  - *a test that could not fail:* the layout budget (`cdp.md`), see D29.
  - *payment:* stripe-java brings Gson at run time only, so a test that reads its JSON declares Gson itself.
  - *proxy:* the page did not declare `netty-codec-http` or Gson, which it imports; `waitForQuiescence` never returned.
  - *streams:* `waitForClose` does not exist in Java. *Flags:* a raw `Flag` in the context evaluator. *Compose:* the startup budget that had no effect.
- **Found, not fixed:** `qa/dotnet/skills/network-mocking/references/cdp.md:121` sends `Performance.enable` after the render too (not run there), and four list checks of `J1` and `J2` print sizes only. Both are given to `G1`.
- **Unverified:** nothing ran against real Stripe, Auth0, LaunchDarkly, Google Analytics, SQS or a cluster; the SQS, `kubectl` and ShedLock classes and the in-process Spring mode only compiled; the proxy ran over plain
  HTTP only; the sockets and the 204 that ends an `EventSource` ran in Chromium only; Testcontainers 1.x was not built. Allure's weaver was off.

### J5 — Java samples: security, AI, mobile, desktop, performance, reports and CI

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{security-testing,ai-feature-testing,ai-answer-quality-testing,test-quality-check,mobile-*,desktop-*,device-cloud,load-testing,benchmarks,production-uptime-checks}/`, `ui-test-author/appium/`, `qa/reporting/java/` and `qa/cicd/java/`, every sample there parses, and each still teaches what it taught.
**Depends on:** J4
**Budget:** ~140k — session start and `CLAUDE.md` 34k; flagged parts of about 28 files (40k), rules and shapes (8k), edits (42k), churn ×1.2; split at the mobile skills if it runs over.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Mobile and desktop screens, flows and drivers move to `src/test/java` (row 7), Gradle configurations with them.
- `permission-testing` reads DTOs, not `jsonPath().get`, and teaches the route walk first.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J5:** web UI skills (J6).

**As built (2026-12-26):**
- **Built:** the scope has 0 findings, from 114. New: `permission-testing/references/object-property.md`, `passive-scan/references/programmatic-path.md` and a `README.md` asset in both `*-project-setup` skills.
  Gone: `permission-testing/references/policy-matrix.md`. `agents/qa-llm-java.md` is outside the scope and changed too: the prompt named its `temperature`. D30 says what is Java's own. No exemption, no `bad` marker.
- **Proof:** SAMPLES `0 findings`; PARSE `92 samples, 0 new, 0 known`; BASE java from 133 to 17, all of them `J6`'s; LINT clean, `token-audit.py` with its three known violations.
- **Proof by a run,** each broken once per rule and red as it should be:
  - *permission:* 8 tests against a stub, eight faults. *ZAP:* the real image, with and without a CSP header. *Dependency-Check:* a hand-made report with a CVE scored only in v4.
  - *AI:* 7 tests against a stub of the Messages API, four faults; promptfoo 0.128.0 with its `echo` provider.
  - *load:* every simulation on the page with Gatling 3.16.1 on Gradle 9.4.1; a slow service and a failing one each end the build with an error, and the cleanup still runs.
  - *mobile:* the Appium project compiles, Checkstyle reports nothing, and `OrdersTest` ran against a fake Appium server, with three faults. `-Ptier` accepts the three names and refuses another.
  - *flaky, fat jar:* the quarantine task reports a rejected settlement by its state and does not fail the build; the classpath reader returns its rows (not broken on purpose).
- **Compiled only:** the desktop, native-feature and device-cloud classes (java-client 11.0.0), and the DeepEval, Ragas and red-team gates. The desktop factory's two sessions were requested from the fake server.
- **Faults a build or a run found, fixed here:**
  - *Gatling:* the plugin refuses to apply without `java`; `group(name, () -> …)` does not exist, it is `group(name).on(…)`; there is no `io.gatling.enterprise` plugin; the seed task read the production source set and
    named a cleanup task that was never registered; the spike simulation had no `assertions`, so it could not fail.
  - *CI:* the perf jobs exported `GATLING_BASE_URL`, which no build read.
  - *mobile:* the settings table listed two variables no class reads, and left out the two the seeder needs.
- **Found, not fixed:** when the order cannot be created, the teardown of the mobile `OrdersTest` fails as well, on a null order (`appium/assets/OrdersTest.java:46`; the .NET twin has the same shape). Given to `G1`.
- **Unverified:** a real model, a phone, a simulator, a desktop app or a device cloud; the pipelines on GitHub, GitLab and Azure; Gatling Enterprise; the ZAP path that throws when no report was written; the Gradle version was
  9.4.1, not the 9.6 the scaffolds pin.

### J6 — Java samples: web UI, visual, accessibility and evidence

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `python3 tools/qa-sample-lint.py` reports nothing for the rest of `qa/java/` and `qa/_shared/webmcp-testing/`'s Java files, every sample there parses, and each still teaches what it taught.
**Depends on:** J5
**Budget:** ~135k — session start and `CLAUDE.md` 34k; flagged parts of about 28 files (36k), rules and shapes (8k), edits (40k), churn ×1.2.
**Gate: own tests** — SAMPLES and PARSE on every file in scope; BASE java; LINT.

- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Selenium code moves to `src/test/java` (row 7).
- After this task the Java baseline is empty. Whatever is left in it is fixed here.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

**Not in J6:** .NET.

**As built (2026-12-26):**
- **Built:** the scope has 0 findings, from 17, and `tools/qa-sample-baseline-java.json` is `{}`. 15 files changed; `tools/qa-sample-exempt-java.txt` keeps its four lines, and no sample got a `bad` marker. D31 says what is Java's own.
- **Proof:** SAMPLES and BASE java `0 findings`; PARSE `42 samples, 0 new, 0 known` on the touched files and `557 samples, 0 new, 0 known` over all of the Java scope; LINT clean, `token-audit.py` with its three known violations.
- **Proof of the types:** every class of the scope's web UI pages, with the writer's assets, compiled on JDK 21 against the real packages (Playwright 1.63, axe 4.13, image-comparison 4.4.0, Percy 1.2.1, Eyes 5.86.9, java-client 11,
  browserstack-local-java 1.1.6, TestNG 7.12.0, allure-testng 3.0.0), with no deprecation warning.
- **Run:** 27 tests against a stub site in Chromium 153, all green: WebMCP, sign-up accessibility, Lighthouse 13.5.0, the breakpoints, the visual comparison, Percy without its agent, and the receipt. 13 faults planted one at a
  time each turned the test they aim at red and no unrelated one: among them a breakpoint off by one, a schema without `quantity`, a negative quantity accepted, a missing label, low contrast, an error message that is not linked.
- **Faults a build or a run found, fixed here:**
  - *grid:* `Capabilities.bstack` did not compile: `Map.of` takes ten pairs and it had eleven. It is `Map.ofEntries` now.
  - *WebMCP:* Chromium 153 leaves `consequentialHint` out here too, so that test is gone.
  - *evidence:* the page said that nobody had run a receipt beside `BaseTest`'s own video. It works, and the page says so.
- **`BROWSER=true` does not touch the Playwright Java suite.** The Selenium one reads `BROWSER` as the browser's name, and its page now says to unset it.
- **The renamed description was read in the Allure results:** the Percy test keeps its name and has the description beside it.
- **Found, not fixed (.NET, given to `G1`):** the .NET visual job still reads the single vault `kv-qa`.
- **Unverified:** nothing ran against Percy, Applitools or BrowserStack; the Applitools, grid and HAR classes only compiled; the visual comparison ran on macOS, not in the pinned image; the nightly job on GitHub.

### E1 — An eval suite that shows whether agents write the tests we want

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `qa/evals/` holds the six cases of §8, each with a prompt, a scaffold that works and graders, and a README with the command that runs one case first.
**Depends on:** N7, J6
**Budget:** ~115k — session start and `CLAUDE.md` 34k; §2, §3, §8 (6k), eval format pages (12k), sample API and shapes (10k), six cases with graders (28k), scaffold runs (10k), churn ×1.2.
**Gate: own tests** — each scaffold script runs into an empty folder and the result builds; `python3 tools/qa-sample-lint.py` on each scaffold reports only what the case plants; LINT. The eval suite itself is not started.

- Read the current page on `claude plugin eval` before writing a case.
- Write the six cases. Free graders (`regex`, `file_exists`, `tool_used`) come before a judge model.
- The grader on style runs `qa-sample-lint.py` over the output when the format allows a command; otherwise its patterns.
- `qa/evals/README.md`: the command, one case first, and that a run is metered.

**Not in E1:** starting a run (D9); changing a skill because a case looks hard.

**As built (2026-12-26):** `qa/evals/`: six cases with 51 graders, two shared scaffolds (`scaffold/dotnet.sh`, `scaffold/java.sh`), `pack.sh` and `README.md`, which starts with one case; D32.
- **Proof, scaffolds:** each `scaffold.sh` ran into an empty folder with only `PATH`, `HOME` and `TMPDIR` set, in at most 1 second. `dotnet build -warnaserror` of each different .NET suite and of the API with the `501` stub:
  0 warnings, 0 errors, with `-p:AspectInjector_Enabled=false` on this machine. `compileTestJava checkstyleTest` of the Java suite in `gradle:9.6.0-jdk21`: `BUILD SUCCESSFUL`. The two `*-validation-asked` workspaces equal the two `*-cover-orders` ones.
- **Proof, lint:** `python3 tools/qa-sample-lint.py` reports `0 findings` on all six. What `dotnet-extend-suite` plants, four `401` tests, is a wrong choice in good style, which the lint does not judge.
- **Proof, graders:** every key was checked against the page's tables and every pattern compiles in JavaScript. Tried on text: the `test-shapes` of both stacks pass all regex graders of the cover cases; a poor test, a list of routes, a
  refusal, an answer without the explanation, an added `401` test and a test of AC4 each fail the graders aimed at them.
- **Proof, packing:** `claude plugin validate` passes for both packed plugins, and `claude --plugin-dir <copy> plugin details qa-dotnet@inline` lists 107 skills and 15 agents. A scaffold run from the copy gives the same workspace.
- **LINT** clean, with the three `token-audit.py` violations of other plugins.
- **Unverified:** no eval was started, so: that the runner accepts the case files, starts `scaffold.sh` from its own path and serves the plugin's files under the `Read` grant; that a judge grades `names-candidates-to-delete`
  steadily; and every score. The smoke test of the scaffolds is left out of the skeletons, so that a run without the plugin does not get the style from it.

### G1 — The whole sweep, and filing the plan

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Both baselines are deleted, `python3 tools/qa-sample-lint.py` reports nothing over the whole scope, every row of §1 is closed with its evidence, and the plan is filed.
**Depends on:** E1
**Budget:** ~135k — session start and `CLAUDE.md` 34k; this plan (22k), sweeps (15k), shape builds and runs (15k), reading each row's file (20k), fixes (12k), churn ×1.2.
**Gate:** the whole set, in this order: `python3 -m pytest tools/ -q`; `python3 tools/qa-sample-lint.py`; `python3 tools/qa-sample-parse.py qa`; both shape projects against the sample API, with and without the leak; both scaffolds' builds; `python3 tools/skill-lint.py`; `python3 tools/plugin-surface-check.py`; `python3 tools/qa-version-check.py`; `python3 tools/token-audit.py --violations-only`; the text sweeps. Coverage floor: not applicable to skill text; `tools/test_qa_sample_lint.py` covers each check of the one program written.

- Delete both baselines and the baseline options' use in the docs; from now on the checker runs without one. Add it to the pre-merge list in `CONTRIBUTING.md`.
- Sweep `qa/dotnet`, `qa/java`, `qa/_shared`, `qa/manual`, `qa/reporting` and `qa/cicd` for: `FluentAssertions`, `assertj`, `@Data`, `Map<String, Object>`, `src/main/java`, `WebDriverManager`, `401 per endpoint`, `per changed field`, `RecurringDeposit`, `Paysafe`. Each is gone, or named as banned, or explained in `As built`.
- Check every row of §1 against its file. A row without evidence is fixed here.
- Check the catalog, `README.md` and `marketplace.json` for the two `test-shapes` skills and the counts.

**Not in G1:** starting the evals; updating any project's installed rules.

**As built (2026-12-26):** both baselines are deleted, the lint reports nothing over the whole scope, every row of §1 has its evidence, and the plan is filed; D33.
- **Proof, the whole set, run twice:** `pytest tools/` `205 passed`; `qa-sample-lint.py` `0 findings`, on `qa/evals` too; `qa-sample-parse.py qa` `1105 samples, 0 failures`; `skill-lint.py` `0 findings`; `plugin-surface-check.py` and
  `qa-version-check.py` `OK`; `token-audit.py` with its three known violations, none in `qa-*`.
- **Proof, shapes:** .NET `Passed: 13`, with the leak `Failed: 2, Passed: 11`; Java 13 passed, with the leak 2 failed. In both stacks the two are the no-token walk and the customer walk, and they name `GET /admin/orders/export`.
- **Proof, scaffolds:** each `*-project-setup` followed step by step for API and UI, and both mobile asset sets: .NET `0 Warning(s), 0 Error(s)` under the analyzer set, Java `BUILD SUCCESSFUL` for `compileTestJava checkstyleTest` in
  `gradle:9.6.0-jdk21`. The API smoke passes in both. The full Playwright assets of both stacks build too. All six eval scaffolds run.
- **Given to this task, fixed:** `zap-baseline.py` in `active-scan`; `Performance.enable` at attach in the .NET `cdp.md` (in a Chromium run `LayoutCount` was 200 when enabled before the page opened and 0 after); `kv-qa-$TEST_ENVIRONMENT` in the .NET visual
  job; four Java list checks with the list in the message; the mobile teardown, run in both stacks against a stub: two orders created, two deleted, and nothing deleted when the creation fails. The two old `token-audit` violations of `qa-java` were gone.
- **The text sweep.** Gone: `RecurringDeposit`, `Paysafe` (the last one was in `qa-feature-spec-writer.md`), `401 per endpoint` as advice. Only as banned: FluentAssertions, AssertJ, `@Data`, `per changed field`. What stays, with its reason:
  - `Map<String, Object>`: a library's own contract (capabilities, Kafka and RabbitMQ settings, Percy's options, message arguments, `page.evaluate`) or a counter-example (`verification-queries/SKILL.md:253`).
  - `src/main/java`: the service's own code (`separate-repo.md`, `api-contract-testing`), the deployed probe, the shared `test-core` library, rule globs, and the sentences that let an existing repository keep it.
  - `WebDriverManager.Net` in the .NET Selenium skill, for a pinned driver version only.
- **Evidence for §1**, by row:

| Row | Evidence |
|---|---|
| 1 | `automation.md`, `qa-java.md`, "What is automated"; both `writer/SKILL.md`; no "case list per endpoint" left in an agent |
| 2 | `test-first/SKILL.md:39`; `plan-format.md` §4; `dotnet-tests.md`, `go-tests.md`, `java-tests.md` |
| 3, 4 | the sweep above; `C04`; Checkstyle's `NoAssertJ` |
| 5, 6 | the sweep above; `C05`; `qa-java-api.md` |
| 7 | `C12`; `qa-mobile-java.md:36` writes to `src/test/java` |
| 8–12 | `C01`, `C02`, `C03`, `C05`, `C09`, `C10`: 0 findings |
| 13 | `tools/qa-sample-lint.py`, in the checklist of `CONTRIBUTING.md` |
| 14 | `test-shapes` in both plugins, in the manifest and `docs/skills-catalog.md:83`, loaded by six agents per stack |
| 15, 16 | "How a test reads" in both core rule files; `C06`, `C07`, `C13` |
| 17 | the two leak runs above |
| 18 | the top of `db-verification.md` and of all six `db-testing` skills; `qa-java-data.md` |
| 19 | no scoped rule file over 2,500 characters, no core file over 6,000 |
| 20 | `BaseApiClient(headerName, headerValue)` in both `test-shapes` |
| 21, 22, 23 | "v1 beside v2" in `api-client-writer`; the Playwright and Selenium skills; `gherkin-step-code` and the BDD rule files, in both stacks |
| 24 | "A private package feed" in both `ci-pipelines`; the environment and tier lists in their GitHub and Azure pages |
| 25 | `analyzers.md`: StyleCop 1.3.180 and `IDE0008`; the scaffolds build under both |
| 26 | `README.md` in the four Java `*-project-setup/assets`; `Env.acceptsUntrustedCertificates()` |
| 27 | `ui-test-author/playwright/references/journey-tests.md` and `BookingJourneyTest.java` |
| 28 | no trading or card-token text in the .NET API skills |
| 29 | `qa/evals/`, six cases; not run |

- **Not merged here:** the queue commits and merges. `git merge-tree` against `master` (3bdc793e) is clean, and on the merged tree the tools of the gate were green: `260 passed`, `0 findings`, `OK`.
- **Found, not fixed:** in the Java `ci-pipelines` a pull request runs every tier, where `ci-conventions` and the .NET pages run `smoke` (T2 saw it, and no task took it up). The frozen TypeScript pages still name `passive-scan.py`. The number `D19` is used twice.
- **Unverified:** the mobile suites on a device; the UI scaffolds' `LoginTest` and the web UI samples against a real application; an Allure weave on .NET, because `AspectInjector` is off on this machine.

---

## Close-out — every task

Before you stop, in this order, in this file. Another task may be running in this working tree:
re-read this file immediately before these edits, and touch only your own task block, your own prompt
block and the line that says which have landed.

1. **As built** — append a dated `**As built (YYYY-MM-DD):**` bullet to your task block: what differed
   from the plan, the ids and names you assigned, what is built but unverified, and the `file:line` or
   command output that proves the deliverable exists. Never edit an earlier note.
2. **Decisions** — where you built something differently from the plan, append a dated `D<n>` to
   `## Decisions` with both readings. A divergence is recorded, never absorbed.
3. **The blocks below yours** — rewrite, in place, every prompt block whose assumptions your work
   changed (a renamed file, a changed signature, a moved gate), and write any block left
   `Blocked on <your id>` from what you now know.
4. **Status** — rewrite the header `**Status:**` line: what is built, what is next, what is built but
   unverified. When a task is running beside you, leave it: the next task that waits for you rewrites it.
5. **Commit the work** — the code, its tests and these plan edits together, on the current branch (under
   Plan Queue, the plan's branch in its worktree; never check out the default branch), adding only your
   own files, by path — never `git add -A`. Your prompt block is still in the plan.
6. **Merge, gate task only** — if you are the task that ran the whole set and this plan runs on its own
   branch, merge the default branch into it now, resolve every conflict by keeping both sides' rows,
   re-run the failing suites if code conflicted, and commit the merge, so the plan merges back cleanly
   and the documentation task after you documents the merged code.
7. **Your own block** — only now delete it, and update the line above the blocks that says which have
   landed, in a follow-up commit of its own: `docs: delete <id>'s prompt (<plan>)`. Do not stop between
   the two commits. Stopping mid-task: keep it, with a `Picking up from:` line. Blocked: keep it, naming
   the blocker and its owner. When the queue says other tasks of this plan are running beside you, do
   not commit, stash, reset or check out at all: make this deletion your last edit, and the queue
   commits the work and the deletion together.
8. **Filing** — if your deletion left no blocks, rewrite `**Status:**` one final time (what the plan
   delivered, what is still unverified), `git mv` this plan into `docs/plans/implemented/`, same name and
   number, and add its row to that folder's README where there is one, in the same follow-up commit.

## Prompts — one per task

Run them in dependency order, one session each. No prompt pushes, starts the metered eval run, changes a frozen plugin
(`qa-typescript`, `be-node`, `be-python`, `be-rust`), or stops a process or container it did not start.

| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| L1 | docs | general-purpose | none | none | ~140k |
| R1 | docs | general-purpose | L1 | R2 | ~115k |
| R2 | docs | general-purpose | L1 | R1 | ~110k |
| S1 | docs | general-purpose | R1 | W1 | ~145k |
| S2 | docs | general-purpose | R2, S1 | W1, any .NET task from W2 on | ~145k |
| W1 | docs | general-purpose | R1, R2 | S1, S2 | ~135k |
| W2 | docs | general-purpose | S1, W1 | any Java task from S2 on | ~145k |
| W3 | docs | general-purpose | S2, W1 | any .NET task from W2 on | ~115k |
| T1 | docs | general-purpose | W2 | any Java task from S2 on | ~155k |
| T2 | docs | general-purpose | W3 | any .NET task from W2 on | ~145k |
| N1 | docs | general-purpose | T1 | any Java task from S2 on | ~140k |
| N2 | docs | general-purpose | N1 | any Java task from S2 on | ~145k |
| N3 | docs | general-purpose | N2 | any Java task from S2 on | ~140k |
| N4 | docs | general-purpose | N3 | any Java task from S2 on | ~140k |
| N5 | docs | general-purpose | N4 | any Java task from S2 on | ~140k |
| N6 | docs | general-purpose | N5 | any Java task from S2 on | ~135k |
| N7 | docs | general-purpose | N6 | any Java task from S2 on | ~135k |
| J1 | docs | general-purpose | T2 | any .NET task from W2 on | ~130k |
| J2 | docs | general-purpose | J1 | any .NET task from W2 on | ~135k |
| J3 | docs | general-purpose | J2 | any .NET task from W2 on | ~140k |
| J4 | docs | general-purpose | J3 | any .NET task from W2 on | ~150k |
| J5 | docs | general-purpose | J4 | any .NET task from W2 on | ~140k |
| J6 | docs | general-purpose | J5 | any .NET task from W2 on | ~135k |
| E1 | docs | general-purpose | N7, J6 | none | ~115k |
| G1 | docs | general-purpose | E1 | none | ~135k |
| user, after E1 | — | the user | E1 | G1 | the metered eval run (D9), by `qa/evals/README.md`: one case first, then all |
| user, after G1 | — | the user | G1 | none | update both plugins, restart, rerun `/qa-dotnet:rules` and `/qa-java:rules` in each project |

Landed: L1, R2, R1, W1, S1, W2, S2, T1, N1, W3, N2, T2, N3, J1, N4, J2, J3, N5, N6, N7, J4, J5, J6, E1, G1. All tasks have landed; no prompt blocks remain.
