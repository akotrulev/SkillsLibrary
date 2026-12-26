---
name: test-reports
description: Use when setting up Allure reporting for a .NET test suite (NUnit, xUnit, Playwright .NET, Appium). Triggers "set up Allure for our NUnit project". Not for flaky tests (flaky-test-quarantine).
disable-model-invocation: true
---

# QA — Allure Reporting (.NET / NUnit & xUnit)

Wires Allure into a .NET test project (NUnit primary, xUnit secondary) — the `Allure.NUnit` adapter,
`allureConfig.json`, failure-path attachments, the labels (`AllureFeature` on the class, tier and id on the test), history, triage categories and the report CLI.

## Versions

| Artifact | Version |
|---|---|
| `Allure.NUnit` | `2.15.0` (central package management — the `PackageVersion` lives in `Directory.Packages.props`) |
| NUnit | `4.x` (`4.6.1`) — not NUnit 5 |
| Allure report CLI | `allure-commandline@2.46.1` (npm; needs a Java runtime) — the one pin in `qa/cicd/ci-conventions` |

## Stack adapters

| Runner | Allure dependency |
|---|---|
| NUnit | `Allure.NUnit` |
| xUnit | `Allure.XUnit` (community) |

Both write `allure-results/` into the test host's working directory, which `dotnet test` sets to the test
assembly's folder: `<Project>/bin/<cfg>/net10.0/allure-results/`. That is the path CI uploads.

## Install (NUnit)

```xml
<PackageVersion Include="Allure.NUnit" Version="2.15.0" />
```

```xml
<PackageReference Include="Allure.NUnit" />
```

The first line goes in `Directory.Packages.props`, the second in the test project, with no `Version=`. For a
UI project, `qa/dotnet/skills/ui-test-author/playwright/assets/` already carries both.

`allureConfig.json` in the test project root, copied to the output folder:

```json
{
  "allure": {
    "directory": "allure-results",
    "links": [
      "https://yourco.atlassian.net/browse/{issue}",
      "https://yourco.atlassian.net/browse/{tms}"
    ]
  }
}
```

```xml
<ItemGroup>
  <Content Include="allureConfig.json">
    <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  </Content>
</ItemGroup>
```

**`[AllureNUnit]` is required** on every fixture, or on the base class they share — without it NUnit runs
the tests and Allure writes nothing for them. The UI lane's `BaseTest` carries it.

## Labels: on the class, and on the test

Behavior view (stakeholders): **Epic → Feature → Story**. Suite view (engineers): **Suite → Class → Method**.

| Attribute | Where | Use |
|---|---|---|
| `[AllureFeature("Refunds")]` | the class, always | The user-facing feature under test |
| `[AllureEpic("Orders")]`, `[AllureStory("Partial refunds")]`, `[AllureOwner("payments")]` | the class, when the team reads the report by them | A wider theme; one story per class; who answers for it |
| `[Category("critical")]` | the test | The one tier (`qa/manual/suite-tiers`). `Allure.NUnit` writes each NUnit category as a tag, so the report filters by it: no `[AllureTag]` beside it |
| `[AllureTms("TC-456")]` | the test | The one id; the link comes from `allureConfig.json` |
| `[AllureIssue("ORDERS-512")]` | a quarantined test | The ticket behind `[Category("Flaky")]` |

A test carries at most three attributes beside its data rows: `[Test]`, the tier and the id (`automation.md`).

```csharp
[AllureFeature("Refunds")]
public sealed class RefundTests : BaseApiTest
{
    [Test]
    [Category("critical")]
    [AllureTms("TC-REF-001")]
    public async Task Should_ReturnTheShippingFee_When_TheWholeOrderIsRefunded()
    {
        RefundDto refund = await _refundClient.RefundAsync(_paidOrder.Id, HttpStatusCode.Created);

        Assert.That(refund.ShippingFee, Is.EqualTo(4.90m), $"shipping fee of refund {refund.Id}");
    }
}
```

**Severity is not written.** The tier already says how much a failure matters. Allure files a result without a severity as
`normal`, so its severity chart says nothing: read the tier tags. A project that reports by story or severity per test says so in its
own rule file, and that file wins.

## Attachments (the failure path is non-negotiable)

| Attachment | When | Owner |
|---|---|---|
| Request + response body | Every API test, before its assertions | the API base class below |
| Playwright trace, full-page screenshot, video | UI tests, on failure | `BaseTest` — nothing to add here |
| Selenium screenshot | UI tests on Selenium, on failure | the `[TearDown]` below |
| Server logs around the test window | Optional | a link to Loki, not a file |

`AllureApi.AddAttachment` has three overloads, and the plain-string one is the trap:

| Call | Third argument is |
|---|---|
| `AddAttachment(name, type, string path)` | **a file path** — the file is copied into the results |
| `AddAttachment(name, type, byte[] content, string fileExtension)` | the content; the extension (`".json"`, `".png"`) names the downloaded file |
| `AddAttachment(string path, string? name)` | — the type is inferred from the extension |

Passing a response body as the third string attaches nothing: Allure looks for a file with that name.

### API tests — the base test's attachment

```csharp
public abstract class BaseApiTest
{
    protected static void AttachBody(RestResponse response) =>
        AllureApi.AddAttachment(
            "response.json",
            "application/json",
            Encoding.UTF8.GetBytes(response.Content ?? string.Empty),
            ".json");
}
```

Call `AttachBody(response)` **before** assertions on 4xx/5xx responses so the body is visible in the failure
attachment.

### Playwright .NET — `BaseTest` owns it

A UI fixture derives from `qa/dotnet/skills/ui-test-author/playwright/assets/BaseTest.cs`. On a failed test
its `[TearDown]` keeps three files in `<WorkDirectory>/playwright-artifacts/<Class>.<Test>.{zip,png,webm}`
and attaches each with `TestContext.AddTestAttachment` and `AllureApi.AddAttachment(name, type, path)`:

| Name | Type |
|---|---|
| `trace` | `application/vnd.allure.playwright-trace` — Allure opens it in the trace viewer |
| `screenshot` | `image/png` |
| `video` | `video/webm` |

There is no second attacher: no `[TearDown]` that screenshots again, no trace written to `Path.GetTempPath()`
(CI never uploads it), no `trace.zip` typed `application/zip`. A recording made on purpose (screencast,
HAR, a screenshot at a point) uses `BaseTest`'s `Attach` method — `qa/dotnet/skills/evidence-capture`.

### Selenium .NET — screenshot on failure

```csharp
[TearDown]
public void AttachScreenshotOnFailure()
{
    if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed) return;
    byte[] png = ((ITakesScreenshot)Driver).GetScreenshot().AsByteArray;
    AllureApi.AddAttachment("screenshot", "image/png", png, ".png");
}
```

## From a failed test to the backend trace

Every test sends one W3C `traceparent` trace id on all its requests (`api-client-writer`'s
`references/trace-context.md`; UI: `qa/<stack>/skills/ui-test-author/playwright/references/trace-correlation.md`). On
failure the result gets a `telemetry` attachment (`text/uri-list`): the trace id, a Grafana Explore link to
the trace in Tempo and one to its log lines in Loki. Grafana's base URL comes from `GRAFANA_URL`; unset, no
link is written and the test is unaffected. The `TelemetryLinks` class, the failure hook, the Explore URL format and the
procedure for triaging a failed run: [`references/trace-links.md`](references/trace-links.md).

## Steps — `AllureApi.Step(...)`

Wrap non-trivial workflows so the report shows a step tree, not a wall of actions:

```csharp
await AllureApi.Step("Sign in", async () =>
{
    await _loginPage.SignInAsync(user);
});
```

For attribute-style step decoration on page methods, use `[AllureStep("Sign in")]`.

## The report

1. Run tests → `bin/<cfg>/net10.0/allure-results/` written.
2. Upload `allure-results/` as a CI artifact on **every** run, even on failure; each shard uploads its own.
3. The publish job merges every shard's results into one `allure-results/`, copies `categories.json` into
   it, and copies the previous report's `history/` into `allure-results/history/`.
4. `allure generate allure-results -o allure-report --clean` with the pinned CLI.
5. Publish to GitHub Pages / GitLab Pages / an Azure artifact, and keep `allure-report/history/` for the next
   run.

Locally:

```bash
npm i -g allure-commandline@2.46.1
allure generate UiTests/bin/Debug/net10.0/allure-results -o allure-report --clean
allure open allure-report
```

The CLI needs a Java runtime. The publish job for each CI — artifact names, the history home, the Pages
step — is in `qa/cicd/dotnet/skills/ci-pipelines` (`references/<ci>.md`).

### One self-contained HTML file

For a build artifact, an e-mail or a ticket attachment, generate the report as one file that opens from
disk without `allure open` or a web server:

```bash
allure generate allure-results --single-file --clean -o allure-report-single
```

The output is `allure-report-single/index.html` with results and attachments embedded (CLI 2.42.0 made
plugin assets inline too; the pin is `2.46.1`). Generate it beside the directory report, into its own folder:
the directory report stays the published one and the home of `history/`. Every trace and video is embedded,
so the file grows with the failures: attach it from a run, never from a suite that records video on every test.

## History & trends

Trend graphs require a `history/` folder inside `allure-results/` populated from the previous report. The
smoke test is "does the trend chart show > 1 bar in the published report". Keep the last 20–30 runs.

## Categories for triage — `categories.json`

The report generator reads `categories.json` from the results folder, so the publish job copies it from the
test project into the merged `allure-results/` before `allure generate`. A result takes the **first**
category that matches, so the quarantine bucket comes first:

```json
[
  { "name": "Known flaky (quarantined)", "matchedStatuses": ["failed", "broken"], "flaky": true },
  { "name": "Backend 5xx",       "matchedStatuses": ["broken", "failed"], "messageRegex": ".*Status.*5\\d\\d.*" },
  { "name": "Auth issues",       "matchedStatuses": ["broken", "failed"], "traceRegex":   ".*Unauthorized.*|.*Forbidden.*" },
  { "name": "Timeouts",          "matchedStatuses": ["broken", "failed"], "traceRegex":   ".*TimeoutException.*|.*TaskCanceledException.*" },
  { "name": "Element not found", "matchedStatuses": ["broken", "failed"], "traceRegex":   ".*NoSuchElement.*|.*Timeout.*locator.*" }
]
```

A timeout is a failure class, not a flakiness verdict: "Timeouts" is a triage bucket, and what counts as
known-flaky is `qa/reporting/dotnet/skills/flaky-test-quarantine`'s.

## Rules

- `Allure.NUnit` (or `Allure.XUnit`) installed per test project; `allureConfig.json` copied to output;
  `[AllureNUnit]` on every fixture or its base class.
- `[AllureFeature]` on every test class; on a test, its tier and one id. No severity, and no story on a method.
- API tests call `AttachBody(response)` **before** assertions on the failure path, with bytes and `".json"`.
- UI tests on Playwright get their trace, screenshot and video from `BaseTest` — no second attacher.
- A byte-array attachment always passes its file extension.
- `allure-results/` uploaded as a CI artifact on **every** run, even on test failure.
- History preserved across runs (last 20–30 retained).
- The report is generated with `allure-commandline@2.46.1`; no second Allure CLI, no action that bundles its
  own.
- Report published from `main` to a stable URL; PR builds publish to a PR-scoped URL or skip publish.
- `categories.json` tuned to the project's failure modes, with the quarantine bucket first.
- A failed test carries the `telemetry` link attachment when `GRAFANA_URL` is set (`references/trace-links.md`); its absence never fails a test.
- One reporter convention across the entire .NET test project — never mix `Allure.NUnit` and `Allure.XUnit`
  writing into the same `allure-results/`.
- No `Thread.Sleep` in `[TearDown]` waiting for attachments to flush — adapter is sync.

## What NOT to do

- No "always pass the build" wrappers around `dotnet test` — no `continue-on-error` / `continueOnError` / `|| true` on the test step. The test step fails the build; the upload and publish steps run anyway (`if: ${{ !cancelled() }}` / `condition: succeededOrFailed()` / `when: always`).
- No committing `allure-results/` to Git — it's an artifact.
- No `[AllureFeature("misc")]` catch-all bucket.
- No `[AllureDescription]` that paraphrases the test name — describe behavior or link the spec.
- No attaching secrets / PII / auth tokens — sanitize before `AddAttachment`.
- No mixed reporters writing to the same `allure-results/` from parallel test projects without separate output dirs.
- No 5-MB-per-test logs attached — link to Loki / Azure Log Analytics instead.
- No `.Wait()` / `.Result` in `[TearDown]` attachment methods — make tear-down async (`[TearDown] public async Task ...`).

## Generation steps

1. Confirm runner (NUnit vs xUnit), CI (GitHub / Azure / GitLab), publishing target, feature names.
2. Add `Allure.NUnit` `2.15.0` to `Directory.Packages.props` and a versionless reference to the test project
   (or `Allure.XUnit`).
3. Create `allureConfig.json` and `categories.json` in the test project; mark `allureConfig.json`
   `CopyToOutputDirectory=PreserveNewest`.
4. Put `[AllureNUnit]` on each fixture or its base class; add `[AllureFeature]` to each test class and the tier to
   each test that lacks one. Severity and story attributes an existing suite already has are left, and named in the report.
5. Implement `AttachBody(...)` on `BaseApiTest` (API). UI on Playwright: derive from `BaseTest`; UI on
   Selenium: the `[TearDown]` above.
6. Wire CI per `qa/cicd/dotnet/skills/ci-pipelines` for the team's CI platform; configure history retention.
7. Smoke a green build + a deliberate failing test; confirm trend, categories, attachments populate.
