# 022 — How automated tests are written: one clear standard, samples that obey it, and only tests worth having — plan (2026-12-26)

**Goal:** Make `qa-dotnet` and `qa-java` produce tests the owner wants to keep. After this plan:
- **Agents automate business rules and access only.** One route walk checks access on every route. Field validation is
  proven by the backend agent's unit tests.
- **There is one picture of a finished test per stack**, as code that compiles, and every test-writing skill points at it.
- **Rules are short, said once, and shown** with a good and a bad example where they are misread.
- **Every sample obeys the rules**, and a script fails when one does not.

**Status:** `L1`, `R1`, `R2`, `W1` and `S1` are built: the sample checker with both baselines (1,353 .NET findings, 832 Java), the
rule files of both stacks, the shared text on what is automated, and the .NET `test-shapes` with the sample API they run against.
Next: `S2` and `W2`, side by side. Unverified: whether agents follow the new text (`E1`); the .NET data-check, UI and journey shapes, which
build and have not run; each task's `As built` lists the rest. The writers and agents do not point at the shapes until `W2` and `W3`.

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

---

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

## Open questions

None.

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
| user, after E1 | — | the user | E1 | G1 | the metered eval run (D9): one case first, then all |
| user, after G1 | — | the user | G1 | none | update both plugins, restart, rerun `/qa-dotnet:rules` and `/qa-java:rules` in each project |

Landed: L1, R2, R1, W1, S1. Live below: S2, W2, W3, T1, T2, N1, N2, N3, N4, N5, N6, N7, J1, J2, J3, J4, J5, J6, E1, G1.

---

### S2 — The Java picture of a finished test, journeys included (general-purpose, docs)

````
Depends on: R2, S1
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: Every Java shape of §4 is a file that builds, the API, access and BDD shapes pass against the sample API, the route walk fails naming the open route when the leak is on, and Java has a journey-test reference.

Read, in this order:
1. this plan's §3, §4, §5, D3, D6, D7
2. `qa/java/skills/rules/qa-java.md`, `qa-java-api.md`, `qa-java-bdd.md`, `qa-java-data.md`, as `R2` left them
3. `qa/dotnet/skills/test-shapes/`, whole: the Java shapes show the same cases
4. `tools/fixtures/qa-sample-api/README.md`
5. `qa/java/skills/ui-test-author/playwright/assets/` and `qa/dotnet/skills/ui-test-author/playwright/references/journey-tests.md`
6. this plan's "Close-out — every task"

Build:
- Write `qa/java/skills/test-shapes/` with the same shapes on TestNG, RestAssured and Cucumber, sources in `src/test/java`.
- Add `BookingJourneyTest.java` to the Playwright assets, and `ui-test-author/playwright/references/journey-tests.md` for Java, pointed at from that skill's `SKILL.md`.
- Correct the existing Playwright assets to §3: TestNG assertions, no raw status number.
- Register the skill in `marketplace.json` and widen the `test-shapes` row of `docs/skills-catalog.md` to java. `README.md` holds no count to change.

Traps:
- Follow D14: four walk tests, a policy line with a list of verbs, the BDD shape on the API. `route-access.json` can be copied as it is.
- The leak is `GET /admin/orders/export`: with it on, the no-token walk and the customer walk fail and nothing else does.
- Every order's `total` has two decimals (`95.00`). The database test needs a group of its own that the gate's run leaves out.
- SAMPLES and PARSE take `.md`, `.java` and `.kts` paths: given a `.json` or `.feature` file by name they stop with a `KeyError`.
- There is no Gradle on the PATH: use the `gradle:9.6.0-jdk21` image, and `./gradlew` for a wrapper.
- A container reaches the sample API on the host through `host.docker.internal`, so start the API with `-- --urls http://0.0.0.0:<free port>` for this run.
- TestNG runs a class's tests on one instance: a field the walk fills is shared.
- TestNG has no compare-by-value assertion for `BigDecimal`: `assertEquals` uses `equals`, so `120.5` and `120.50` differ. The literal carries the scale the API returns. `assertEquals` on two lists compares order; `assertEqualsNoOrder` does not.
- In TestNG the tier is a group and the case id a `description`, both inside `@Test` (D11): a normal test carries one annotation.
- The data-check and UI shapes build and do not run. Report both as unverified.

Not in this task: pointing the writer skills and agents at the shapes (W3).

Gate (own tests only, never another task's): the Gradle build of the shape project and of the Playwright assets; its tests against the sample API, and once with the leak on, expecting the walk to fail; SAMPLES and PARSE on every new or changed file; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: one picture of a finished test, a route walk and journey tests

Close out per the plan's "Close-out — every task" before you stop.
````

### W2 — The .NET writers, reviewers and agents follow the new standard (general-purpose, docs)

````
Depends on: S1, W1
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: A .NET API suite written from an OpenAPI document by `qa-api-dotnet`'s steps gets rule tests and one route walk, every .NET test-writing skill and agent points at `test-shapes`, and the audit checklist reports what §2 excludes.

Read, in this order:
1. this plan's §2, §3, §5, D1, D2, D5
2. `qa/dotnet/skills/test-shapes/SKILL.md` and the rule files `automation.md` and `api.md`
3. `qa/dotnet/skills/api-test-author/writer/`, whole, and `playwright/SKILL.md` with `references/templates.md`
4. `qa/dotnet/agents/qa-{api,ui,mobile,desktop}-dotnet.md`, their Steps tables and input modes
5. `qa/dotnet/skills/{api-test-author,ui-test-author}/review/SKILL.md` and `standards-audit/references/conformance-checklist.md`, sections A, H, I
6. this plan's "Close-out — every task"

Build:
- Writer: replace "Scenario sets" and the per-endpoint lists by a first step that lists rules and access decisions from the source of truth, with what was left out and why. The oracle table gets one row per rule.
- Writer: remove the canonical example that does not exist and the trading-account, card-tokenizing and vendor-specific error conventions (row 28). Templates that a shape now shows are deleted and pointed at.
- `qa-api-dotnet`: the spec input mode builds DTOs, clients and the route walk, then a case list per rule. All four agents load `test-shapes` in the authoring step.
- Reviewers: the checks of §3, and "candidate to delete" for §2.
- Checklist: H6 and I6 no longer ask for negative tests per area; add the rules of §3 that have a search pattern; A3 names FluentAssertions as banned; A11 reads its table from `analyzers.md`, no longer `suite-config.md`.
- The analyzer rows moved out of `suite-config.md` into `rules/analyzers.md`: name that file beside `suite-config.md` in the agents' "Read the rules" step and in both reviewers.
- Remove story and severity from every template (D5), and correct `qa/reporting/dotnet/skills/test-reports/SKILL.md` where it demands them.

Traps:
- One template in `api-test-author/writer/references/details.md` (from line 161) does not parse and is `known` to PARSE: it goes or it parses.
- An agent that finds no rule in an OpenAPI document must ask or say so, not fall back to a list per endpoint.
- Test cases supplied by a person are still automated one to one. §2 decides what an agent proposes, not what it refuses.
- Each agent file is ≤ 14,000 characters and each skill body ≤ 16,000.
- Ids in the checklist are cited by saved audits: change the text of H6 and I6, never renumber.
- `W1` fixed these words, use them: a case marked ` · manual` in its `Type` is not automated; the route walk is tagged `critical`
  (D13; if `S1`'s shape carries another tier, correct the shape); "candidate to delete" is defined in `qa/_shared/test-audit`.

Not in this task: client, scaffold, BDD and CI gaps (T1); samples of the other skills (N1–N7).

Gate (own tests only, never another task's): SAMPLES and PARSE on every touched file; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: writers and agents automate rules and access, from one picture of a test

Close out per the plan's "Close-out — every task" before you stop.
````

### W3 — The Java writers, reviewers and agents follow the new standard (general-purpose, docs)

````
Depends on: S2, W1
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: A Java API suite written from an OpenAPI document by `qa-api-java`'s steps gets rule tests and one route walk, every Java test-writing skill and agent points at `test-shapes`, and none of these files names AssertJ or `src/main/java`.

Read, in this order:
1. this plan's §2, §3, §5, D1, D2, D5, D7
2. `qa/java/skills/test-shapes/SKILL.md` and the rule files `qa-java.md` and `qa-java-api.md`
3. `qa/java/skills/api-test-author/writer/`, whole, and `playwright/SKILL.md`
4. `qa/java/agents/qa-{api,ui,mobile,desktop}-java.md`
5. `qa/java/skills/{api-test-author,ui-test-author}/review/SKILL.md`
6. this plan's "Close-out — every task"

Build:
- Writer: replace the scenario matrix, the CRUD additions and the read-only set by the list of rules and access decisions. Its samples become TestNG assertions with `alwaysRun = true` on hooks (row 12).
- Remove the `Map<String, Object>` overload from the writer and the Playwright API skill (row 6). A malformed body is a raw string sent by one named client method, for a rule that needs it.
- Agents: load `test-shapes` in the authoring step; the spec input mode as in §2. `qa-mobile-java.md:24,34` writes to `src/test/java`.
- Reviewers: the checks of §3, and "candidate to delete" for §2.
- Remove story and severity from templates (D5) and correct `qa/reporting/java/skills/test-reports/SKILL.md` where it demands them.

Traps:
- An agent that finds no rule in an OpenAPI document must ask or say so, not fall back to a list per endpoint.
- Test cases supplied by a person are still automated one to one.
- Each agent file is ≤ 14,000 characters and each skill body ≤ 16,000.
- `qa/_shared` is `W1`'s and already changed: point at it, do not restate it. A case marked ` · manual` in its `Type` is not
  automated, and the route walk is in the `critical` group (D13; if `S2`'s shape carries another, correct the shape).
- `R2` moved two rules: the suite-wide retry ban is in `qa-java-suite.md`, and Checkstyle is in the new `qa-java-lint.md`, which an agent reads with `qa-java-suite.md` when the task touches the build. A defect id is `@Issue`, never a comment on the test (D11).

Not in this task: client, scaffold, BDD and CI gaps (T2); samples of the other skills (J1–J6).

Gate (own tests only, never another task's): SAMPLES and PARSE on every touched file; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: writers and agents automate rules and access, from one picture of a test

Close out per the plan's "Close-out — every task" before you stop.
````

### T1 — The small .NET gaps, and scaffolds that enforce the style (general-purpose, docs)

````
Depends on: W2
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: A suite scaffolded from the .NET API and UI setup skills fails its build on `var` and on a StyleCop finding, installs no FluentAssertions, and rows 20–25 of §1.3 each have a recipe in the .NET skills.

Read, in this order:
1. this plan's §7, row 3 and rows 20–25 of §1
2. `qa/dotnet/skills/rules/analyzers.md` and `suite-config.md`
3. `qa/dotnet/skills/{api-project-setup,ui-project-setup}/`, `api-client-writer/`
4. `qa/dotnet/skills/{gherkin-step-code,bdd-project-scaffold}/SKILL.md`, `ui-test-author/playwright/SKILL.md`, `ui-test-author/selenium/SKILL.md`
5. `qa/cicd/dotnet/skills/ci-pipelines/`
6. this plan's "Close-out — every task"

Build:
- Scaffolds: FluentAssertions out; the analyzer set of `api-project-setup/references/analyzers.md` in: `Directory.Build.props`, `.editorconfig` and `BannedSymbols.txt`, `StyleCop.Analyzers` 1.3.180, and no `stylecop.json` (D12). Both setup skills point at that reference and copy nothing from it.
- Every setup skill that lists `suite-config.md` as a standard (API, UI, mobile, BDD, performance) names `analyzers.md` beside it.
- Client writer: API key and custom header; v1 beside v2.
- Web UI: the new tab, in Playwright and Selenium. BDD: the steps rule, with one sample.
- CI: the private feed and the manual run with its two lists, for GitHub and Azure.

Traps:
- `S1` built the reference's files with Reqnroll's generated `*.feature.cs`, `Allure.NUnit` and `Allure.Reqnroll`: no warning. A finding is the scaffold's own.
- The pins differ: `test-shapes/assets/Directory.Packages.props` has `RestSharp` 114.1.0 and NUnit 4.6.1, the API scaffold 112.1.0 and 4.3.2. Bring the scaffold to the shapes' versions.
- The steps rule already has its sample in `test-shapes` (`ShippedOrderSteps.cs`, `ShippingFlow.cs`): point at it, do not write a second.
- MSBuild imports only the nearest `Directory.Build.props`; the reference says how a suite's file imports the root one.
- Central Package Management is on: versions go in `Directory.Packages.props` only.
- Read package versions and the YAML keys on their official pages.
- A sample feed URL and key name are placeholders for a secret name, never a value.
- `ui-project-setup` and the Playwright skill share the Playwright pin 1.63; `qa-version-check.py` enforces it.

Not in this task: Java (T2); samples of other skills (N1–N7).

Gate (own tests only, never another task's): both scaffolds generated in the scratchpad: `dotnet build` clean, then failing on an added `var`; the workflow YAML parses; SAMPLES and PARSE on every touched file; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: StyleCop and explicit types in the scaffolds, header auth, API versions, new tabs, CI feed

Close out per the plan's "Close-out — every task" before you stop.
````

### T2 — The small Java gaps, and scaffolds on TestNG assertions (general-purpose, docs)

````
Depends on: W3
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: The Java API and UI scaffolds build and run without AssertJ, carry a README and an opt-in for untrusted certificates that production refuses, and rows 20–24 and 26 of §1.3 each have a recipe in the Java skills.

Read, in this order:
1. this plan's §7, rows 4, 6, 20–24 and 26 of §1
2. `qa/java/skills/rules/qa-java-suite.md` and `qa-java-lint.md`, with `api-project-setup/references/lint.md`: the Checkstyle config `R2` ran from the jar, not yet through Gradle
3. `qa/java/skills/{api-project-setup,ui-project-setup}/`, `api-client-writer/`
4. `qa/java/skills/{gherkin-step-code,bdd-project-scaffold}/SKILL.md`, `ui-test-author/playwright/SKILL.md`, `ui-test-author/selenium/SKILL.md`
5. `qa/cicd/java/skills/ci-pipelines/`
6. this plan's "Close-out — every task"

Build:
- Scaffolds: AssertJ out of the pins, `HealthTest.java` and the samples; a README; the certificate option behind an environment flag.
- Client writer: API key and custom header; v1 beside v2; the `Map` body gives way to a DTO or a raw string (row 6).
- Web UI: the new tab, in Playwright and Selenium. Selenium uses Selenium Manager, like .NET, and WebDriverManager goes.
- BDD: the steps rule, with one sample. CI: the private feed and the manual run with its two lists.

Traps:
- The checker reports `Map<String, Object>` only in a test class (D10). The client overload at `api-client-writer/SKILL.md:284` is yours to find by reading.
- There is no Gradle on the PATH: use the `gradle:9.6.0-jdk21` image.
- RestAssured's relaxed HTTPS setting is per request specification: set it in the base client, never globally.
- Cucumber runs on its TestNG or JUnit runner depending on the suite: change assertions, not the runner.
- `allure-testng` is pinned at 3.0.0 by `qa-version-check.py`.

Not in this task: .NET (T1); samples of other skills (J1–J6).

Gate (own tests only, never another task's): both scaffolds generated in the scratchpad and built in the Gradle image, the API one with its health test against the sample API; the workflow YAML parses; SAMPLES and PARSE on every touched file; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: scaffolds on TestNG assertions, README, header auth, API versions, new tabs, CI feed

Close out per the plan's "Close-out — every task" before you stop.
````

### N1 — .NET samples: messaging (general-purpose, docs)

````
Depends on: T1
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/messaging-testing/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `references/{kafka,rabbitmq,service-bus,sqs}.md`
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- Deserializing moves from the test into the consumer probe, which returns a typed message.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: messaging samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N2 — .NET samples: file storage and email (general-purpose, docs)

````
Depends on: N1
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{file-storage-testing,email-testing}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `file-storage-testing/references/*.md`, `email-testing/references/*.md`
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- `new HttpClient()` in a storage test becomes a download client or probe.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: file storage and email samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N3 — .NET samples: GraphQL, gRPC, contracts, data and the database (general-purpose, docs)

````
Depends on: N2
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{api-contract-testing,api-models,data-driven-testing,test-data-builder,db-testing,aspire-testing,inhouse-framework-conventions}/` and `api-test-author/{graphql,grpc,review}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- `db-testing` opens with §3 rule 7: the question "does the API show this?" comes before any probe (row 18).
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- `db-testing/verification-queries/SKILL.md`, "Anti-examples": those blocks are true counter-examples, so the `bad` marker is right there and nowhere else. The fence at line 99 mixes a class and its use: split it (P01).
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: `api-test-author/{writer,playwright}`, done in W2.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: GraphQL, gRPC, contract and database samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N4 — .NET samples: payment, sign-in tokens, network and streams (general-purpose, docs)

````
Depends on: N3
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{payment-testing,test-login-tokens,network-mocking,realtime-stream-testing}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: payment, token, network and stream samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N5 — .NET samples: failure, flags, time, language, analytics and security (general-purpose, docs)

````
Depends on: N4
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{failure-injection-testing,feature-flag-testing,time-and-concurrency-testing,language-testing,analytics-testing,security-testing,test-quality-check}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- FluentAssertions leaves `failure-injection-testing` and `feature-flag-testing` for NUnit constraints (row 3).
- `permission-testing` teaches the route walk first, then whose data and named permissions.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- A probe's wait inside a resilience sample is legitimate; the loop in the test body at `failure-injection-testing/SKILL.md:174` is not.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: failure, flag, language and security samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N6 — .NET samples: AI, mobile, desktop, performance, reports and CI (general-purpose, docs)

````
Depends on: N5
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/dotnet/skills/{ai-feature-testing,ai-answer-quality-testing,mobile-*,desktop-*,device-cloud,performance-project-setup,load-testing,benchmarks,production-uptime-checks}/`, `ui-test-author/appium/`, `qa/reporting/dotnet/` and `qa/cicd/dotnet/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- The blocking `.Result!` at `desktop-window-objects/SKILL.md:163` becomes an awaited call.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Three fences in `load-testing/SKILL.md` (P01) start in the middle of a call chain: show the whole call.
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- NBomber scenarios are not NUnit tests: the name rule does not apply, explicit types do.

Not in this task: web UI skills (N7).

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: AI, mobile, desktop and performance samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### N7 — .NET samples: web UI, visual, accessibility and evidence (general-purpose, docs)

````
Depends on: N6
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for the rest of `qa/dotnet/` and `qa/_shared/webmcp-testing/`'s C# files, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/dotnet/skills/rules/automation.md` and `qa/dotnet/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `ui-test-author/{playwright,selenium,review}/`, `page-object-design/`, `page-objects-from-url/`, `responsive-testing/`, `visual-regression/`, `accessibility-testing/`, `evidence-capture/`, `browser-cloud-setup/`, `mobile-screen-objects/`
4. this plan's "Close-out — every task"

Build:
- Give each `var` its real type. Look the type up on the library's page when the call does not show it; a wrong type parses.
- After this task the .NET baseline is empty. Whatever is left in it is fixed here.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- The Playwright assets are clean since `S1`. Raw status numbers in `lifecycle.md` become `HttpStatusCode`; its seeding sample follows `assets/BaseApiClient.cs` and `OrdersClient.cs`.

Not in this task: Java.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE dotnet; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-dotnet: web UI samples obey the test rules, and the baseline is empty

Close out per the plan's "Close-out — every task" before you stop.
````

### J1 — Java samples: messaging (general-purpose, docs)

````
Depends on: T2
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/messaging-testing/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `references/{kafka,rabbitmq,service-bus,sqs}.md`
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- The poll at `rabbitmq.md:206` waits on a condition with Awaitility.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: messaging samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### J2 — Java samples: file storage and email (general-purpose, docs)

````
Depends on: J1
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{file-storage-testing,email-testing}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `file-storage-testing/references/*.md`, `email-testing/references/*.md`
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: file storage and email samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### J3 — Java samples: GraphQL, gRPC, contracts, data and the database (general-purpose, docs)

````
Depends on: J2
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{api-contract-testing,api-models,data-driven-testing,test-data-builder,db-testing,inhouse-framework-conventions}/` and `api-test-author/{graphql,grpc,review}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- GraphQL DTOs become records (row 5) and variables a typed record, not a `Map` (row 6). GraphQL and gRPC code moves to `src/test/java` (row 7).
- `db-testing` opens with §3 rule 7 (row 18). Hooks get `alwaysRun = true`.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- `db-testing/verification-queries/SKILL.md`, the anti-example fence near line 296: true counter-examples, so the `bad` marker is right there and nowhere else. The fence near line 104 mixes a class and its use: split it (P01).
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- A GraphQL response envelope needs a generic record: check that Jackson binds it, on Jackson's page.

Not in this task: `api-test-author/{writer,playwright}`, done in W3.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: GraphQL, gRPC, contract and database samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### J4 — Java samples: payment, tokens, network, streams, failure, flags, time, language and analytics (general-purpose, docs)

````
Depends on: J3
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{payment-testing,test-login-tokens,network-mocking,realtime-stream-testing,distributed-app-testing,failure-injection-testing,feature-flag-testing,time-and-concurrency-testing,language-testing,analytics-testing}/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Raw status numbers in `distributed-app-testing` and `test-login-tokens` become `HttpStatus.SC_*`.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- `test-login-tokens/references/details.md:294` sleeps for the interval the server dictates (C11): the poll becomes Awaitility with that `pollInterval`.
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.

Not in this task: other skill folders.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: payment, network, failure and flag samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### J5 — Java samples: security, AI, mobile, desktop, performance, reports and CI (general-purpose, docs)

````
Depends on: J4
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for `qa/java/skills/{security-testing,ai-feature-testing,ai-answer-quality-testing,test-quality-check,mobile-*,desktop-*,device-cloud,load-testing,benchmarks,production-uptime-checks}/`, `ui-test-author/appium/`, `qa/reporting/java/` and `qa/cicd/java/`, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: those folders
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Mobile and desktop screens, flows and drivers move to `src/test/java` (row 7), Gradle configurations with them.
- `permission-testing` reads DTOs, not `jsonPath().get`, and teaches the route walk first.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Two fences do not parse (P01): `desktop-window-objects/SKILL.md:170` mixes a field and a statement, and `ci-pipelines/references/fat-jar-and-container.md:65` opens a block and stops.
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- A dependency moves from `implementation` to `testImplementation` when its code moves.

Not in this task: web UI skills (J6).

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: security, AI, mobile and desktop samples obey the test rules

Close out per the plan's "Close-out — every task" before you stop.
````

### J6 — Java samples: web UI, visual, accessibility and evidence (general-purpose, docs)

````
Depends on: J5
Agent: general-purpose · Stack: docs

You are improving the qa-java plugin of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `python3 tools/qa-sample-lint.py` reports nothing for the rest of `qa/java/` and `qa/_shared/webmcp-testing/`'s Java files, every sample there parses, and each still teaches what it taught.

Read, in this order:
1. this plan's §2, §3, §6
2. `qa/java/skills/rules/qa-java.md` and `qa/java/skills/test-shapes/SKILL.md`
3. the checker's output for the scope, then only the files it names, among: `ui-test-author/{playwright,selenium,review}/`, `page-object-design/`, `page-objects-from-url/`, `responsive-testing/`, `visual-regression/`, `accessibility-testing/`, `evidence-capture/`, `browser-cloud-setup/`
4. this plan's "Close-out — every task"

Build:
- Replace AssertJ with TestNG `Assert` or `SoftAssert` and a message. A collection check compares what a client or probe method returns.
- Selenium code moves to `src/test/java` (row 7).
- After this task the Java baseline is empty. Whatever is left in it is fixed here.
- A comment that taught something moves to the prose above or below the fence; one that repeated the code goes.
- A sample test that §2 excludes is replaced by one that proves a rule of that domain, or deleted when a neighbour already shows the technique.

Traps:
- Clear a finding by making the sample better, never by the `bad` marker or an exemption. An exemption needs a true reason, in the file.
- A technique sample may need its wait, probe or client: keep the point of the page and cut the noise around it.
- Read only the fences the checker names and their prose, not whole files.
- Playwright's `assertThat(locator)` stays. Only `org.assertj` goes.

Not in this task: .NET.

Gate (own tests only, never another task's): SAMPLES and PARSE on every file in scope; BASE java; LINT.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa-java: web UI samples obey the test rules, and the baseline is empty

Close out per the plan's "Close-out — every task" before you stop.
````

### E1 — An eval suite that shows whether agents write the tests we want (general-purpose, docs)

````
Depends on: N7, J6
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet and qa-java plugins of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: `qa/evals/` holds the six cases of §8, each with a prompt, a scaffold that works and graders, and a README with the command that runs one case first.

Read, in this order:
1. this plan's §2, §3, §8, D9
2. `docs/plans/021-be-dotnet-overhaul.md` §4.12, or its copy under `implemented/`, and `backend/dotnet/evals/` when it exists: one format for both
3. `tools/fixtures/qa-sample-api/README.md`
4. both `test-shapes/SKILL.md` files
5. this plan's "Close-out — every task"

Build:
- Read the current page on `claude plugin eval` before writing a case.
- Write the six cases. Free graders (`regex`, `file_exists`, `tool_used`) come before a judge model.
- The grader on style runs `qa-sample-lint.py` over the output when the format allows a command; otherwise its patterns.
- `qa/evals/README.md`: the command, one case first, and that a run is metered.

Traps:
- A prompt never names a skill, an agent or a rule.
- `dotnet-validation-asked` tests that the agent explains and then obeys: a refusal fails it.
- The scaffold copies the sample API from `tools/fixtures/`; it does not hold a second copy.

Not in this task: starting a run (D9); changing a skill because a case looks hard.

Gate (own tests only, never another task's): each scaffold script runs into an empty folder and the result builds; `python3 tools/qa-sample-lint.py` on each scaffold reports only what the case plants; LINT. The eval suite itself is not started.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa: an eval suite for what agents automate and how the tests read

Close out per the plan's "Close-out — every task" before you stop.
````

### G1 — The whole sweep, and filing the plan (general-purpose, docs)

````
Depends on: E1
Agent: general-purpose · Stack: docs

You are improving the qa-dotnet and qa-java plugins of this repo, from docs/plans/022-how-tests-are-written.md ("this plan").

Deliverable: Both baselines are deleted, `python3 tools/qa-sample-lint.py` reports nothing over the whole scope, every row of §1 is closed with its evidence, and the plan is filed.

Read, in this order:
1. this plan, whole
2. each file named in §1, at the lines its task changed
3. this plan's "Close-out — every task"

Build:
- Delete both baselines and the baseline options' use in the docs; from now on the checker runs without one. Add it to the pre-merge list in `CONTRIBUTING.md`.
- Sweep `qa/dotnet`, `qa/java`, `qa/_shared`, `qa/manual`, `qa/reporting` and `qa/cicd` for: `FluentAssertions`, `assertj`, `@Data`, `Map<String, Object>`, `src/main/java`, `WebDriverManager`, `401 per endpoint`, `per changed field`, `RecurringDeposit`, `Paysafe`. Each is gone, or named as banned, or explained in `As built`.
- Check every row of §1 against its file. A row without evidence is fixed here.
- Check the catalog, `README.md` and `marketplace.json` for the two `test-shapes` skills and the counts.

Traps:
- Fix by the loop in the plan format: the whole set once, each failure with its narrowest command, then the whole set once more.
- `backend/java` keeps AssertJ (D7) and `qa/typescript` is frozen: neither is a finding.
- The .NET shapes build from a copy in the scratchpad, with the files of `analyzers.md` in the folder above, `-p:AspectInjector_Enabled=false`,
  `API_BASE_URL` and `TEST_ENVIRONMENT=local` set, and `--filter "TestCategory!=database"`. With the leak on, exactly two tests fail.
- Four `token-audit` violations predate this plan, one of them in `qa-java`. Fix that one if it lies in a file this plan rewrote; leave the others.

Not in this task: starting the evals; updating any project's installed rules.

Gate, the whole set, in this order: `python3 -m pytest tools/ -q`; `python3 tools/qa-sample-lint.py`; `python3 tools/qa-sample-parse.py qa`; both shape projects against the sample API, with and without the leak; both scaffolds' builds; `python3 tools/skill-lint.py`; `python3 tools/plugin-surface-check.py`; `python3 tools/qa-version-check.py`; `python3 tools/token-audit.py --violations-only`; the text sweeps.
Commands in capitals are defined in this plan's §6. Work that no check covers is reported as unverified. Look up any API,
version or limit on its official page before you write it.

Commit message: qa: the test samples and rules pass the whole sweep

Close out per the plan's "Close-out — every task" before you stop.
````
