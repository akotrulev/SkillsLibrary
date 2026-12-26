---
name: api-tests
description: Use when writing Java REST API tests with RestAssured + TestNG. Triggers "write an API test for X", "automate these test cases". Not for Playwright-runner API tests (api-tests-playwright).
disable-model-invocation: true
---

# QA — API Test Writer (Java / RestAssured + TestNG)

Writes TestNG tests over typed RestAssured clients. Each test proves a business rule, or who may do what. What is
automated and how a test reads is `qa-java.md`; what a finished one looks like is
[`test-shapes`](../../test-shapes/SKILL.md). This skill goes from the source of truth to those shapes.

## Source of truth

| You are given | What it settles | What you do |
|---|---|---|
| **An OpenAPI document** | Paths, bodies, status codes, and which routes ask for a token. It states few rules | Every DTO (`api-models`), every client (`api-client-writer`) and the route walk; then the list below, and a test per rule on it |
| **Test cases with ids** (`qa/manual/test-case-writer`) | What to test: a person decided | One test per case, one to one, a case the list below would leave out included. Only a case marked ` · manual` in its `Type` is not automated. DTOs and clients for these cases only |
| **Acceptance criteria, a story, a spoken list** | The rules, usually with their figures | The list below, from those words |

Never ask for what the source already states.

## First step: list the rules and the access decisions

Before any test code, write this list into the response (in a plan task, into its `As built` note):

| # | Rule or access decision | Stated in | Rows | Shape |
|---|---|---|---|---|
| 1 | An order holds at most 20 units | story ORD-12 | 21 is refused, the order keeps its 5 | a refusal |
| 2 | 5 units get 5% off, 10 get 10% | `GET /orders/{id}`, description of `total` | 4, 5, 9, 10 | tiers |
| 3 | A customer sees only their own orders | user, asked | one | whose data |
| 4 | Customers never reach `/admin` | `security` of the document | none, the walk covers it | route walk |

Left out: a table of what was not taken, why, and where it is proven. *"`quantity` is required: a field's own rule,
the service's unit tests." "`404` for an unknown order: the same." "Sort by date: a manual case."* A person can
then object to a gap before the code exists.

**Leads in an OpenAPI document.** Each is a question to ask, not yet a rule:

- a `409`, `422` or `429` and the reason it documents;
- a `status` enum beside routes that change it (`/ship`, `/cancel`): what each state allows next;
- a figure in a `description`, or a `maximum` that reads as a limit of the business and not of the field;
- a computed field in a response (`total`, `fee`, `dueDate`);
- an owner in the path or body (`customerId`, `/me`): whose data;
- a scope or role in `security` beyond "signed in": a named permission.

The outcome and its figures come from the source or the user, never from the code or from what the service answers.

**No rule in the document?** Say so. Deliver the DTOs, the clients and the route walk, list the leads, and ask which rules they
carry. With nobody to ask, the leads go in the report as open questions. Never fill the gap with a list of cases per endpoint.

**A suite that already tests every field or every `401`** does not make you add more. Name those tests in the report as
"candidate to delete" (`qa/_shared/test-audit`), and leave them.

## Which shape

| The rule is | Copy |
|---|---|
| A limit, fee or tier | `OrderRuleTest`, the `@DataProvider` rows: one literal per tier and per edge of a tier |
| A refusal that changes nothing | `OrderRuleTest`, the cap: the raw overload, the reason, the state read back |
| Whose data | `OrderOwnershipTest`: two customers, two clients |
| Who may call a route | `RouteAccessTest`, its probe and `route-access.json`, once per API, in the `critical` group |
| A state change and what it allows next; a delete; the filter a person finds a record with; a named permission; a body refused as sent | [`references/templates.md`](references/templates.md) |
| A fact no API shows | `OrderRetentionTest`, only when the project's rule file names the case |

Every class named here is in [`test-shapes/assets/`](../../test-shapes/assets/).

## Generation checks

Two checks bracket the code, both in [`references/generation-checks.md`](references/generation-checks.md):
**oracles first**, the scenario × oracle table with one row per rule of the list; and a **hallucination gate** after, which
looks up every endpoint the new tests use in the stored OpenAPI spec and reports it `MISSING` instead of guessing.

## Rules

The standards this skill's output must meet are the qa-java rule files, not a list here: `qa-java.md` (core), `qa-java-api.md` and `qa-java-data.md` (reference data, pre-clean, keep on failure). Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- **A new suite** takes `BaseApiTest`, `TeardownRegistry` and `BaseApiClient` in the form the shapes have; a scaffolded project keeps
  its own `Env`, trace filter and telemetry hook in them. **An existing one** keeps its base class, naming and layout; only what the
  rule files call a finding changes.
- **Class:** `src/test/java/{package}/tests/{Resource}{Rule}Test.java`, one class per area of rules, `@Feature` on the class, extending the
  suite's base test. The clients are fields opened in `@BeforeClass(alwaysRun = true)` from the token provider, one per identity,
  named for who calls (`ownerOrderClient`).
- **Annotations:** `@Test` with the area and the tier (`qa/manual/suite-tiers`) in `groups`, and one id, `@TmsLink("TC-ORD-001")`. In a
  plan's `Q` task the id is the criterion's group (`qa/_shared/test-first`). Every case id ends in a test or in a named deferral.
- **Hooks:** every configuration method is `alwaysRun = true`. Without it a run filtered by group skips the hook, and the clients are null.
- **A refusal** asserts the reason the API documents, by its machine-readable field: the error's `type`, or the extension
  the API uses (`errorCode`). Never the title or message. A bare status assertion carries the body in its message.
- **Data:** what a test creates is registered with `cleanup.register(record, deletion)` on the line after the create; the base test
  deletes it after a pass and logs it after a failure. A test class has no `@AfterMethod` of its own for this. A fetched shared
  record (a reference account, a curated row) is named by a constant, never changed. A sequence several tests need to reach a state is
  a flow (`ShippingFlow`).
- **Bodies:** the typed overload returns the DTO; an envelope (`{ "data": [...] }`) gets its own `{Resource}ListDto`. A body of
  four or more fields comes from a builder (`test-data-builder`).

## Generation steps

1. Settle the source of truth. Ask at most what it leaves open: which rules, and which figures.
2. Write the list of rules and access decisions, with what was left out. For supplied cases, the list is the cases.
3. Write the scenario × oracle table, one row per rule. No test code before both exist.
4. Generate the missing DTOs and clients (`api-models`, `api-client-writer`). A reason or extension field `ErrorDto`
   lacks is added to that DTO.
5. Write or extend the route walk: one test per kind of caller, a line in `route-access.json` for every new route. A route whose
   roles the source does not say is asked about, not guessed.
6. Write the tests from the shapes, one test per rule, its variants as rows.
7. Run the hallucination gate; report every `MISSING` endpoint and write no test against it.
8. `./gradlew compileTestJava`, then run the new classes with `--tests`. In a `Q` task, build and list only.
9. Report the list, what was left out, and the candidates to delete.
