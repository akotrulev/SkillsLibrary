---
name: ci-pipelines
description: Use when wiring a test suite into CI on GitHub Actions, Azure Pipelines or GitLab; shards, Allure publishing, OIDC. Triggers "add a CI pipeline for the tests". Not for cross-CI rules (ci-conventions).
disable-model-invocation: true
---

# QA — CI Pipelines (.NET 10 / C#)

One registered skill, 3 tools — a project uses exactly one. Identify the project's tool
(dependencies, docker-compose, infra config; ask one question if ambiguous), then **read the matching
`references/<tool>.md` end-to-end before writing any code** — it carries the full model, patterns,
templates, anti-patterns, and hard rules for that tool. This file only routes and holds the rules
shared by every tool in the family.

## Tools in this family

| Read | Use when |
|------|----------|
| `references/github-actions.md` | Repo lives on GitHub — workflows, `strategy.matrix` sharding, OIDC to cloud |
| `references/azure-pipelines.md` | Azure DevOps (house default per global rules) — YAML pipelines, environments, service connections |
| `references/gitlab-ci.md` | Repo lives on GitLab — `.gitlab-ci.yml`, parallel matrix, GitLab Pages for reports |

## Shared rules (every tool in this family)

- The pipeline runs the same commands developers run locally — no CI-only magic.
- Shard with fail-fast off; always publish JUnit XML + Allure results, including on failure.
- Secrets via OIDC / the platform's secret store — never in YAML.
- A manual run offers two lists, the environment and the tier (each host's reference, "The manual run"). Production is never on the list: these
  tests create data, and production is checked by `qa/dotnet/skills/production-uptime-checks`. The chosen name reaches every job as
  `TEST_ENVIRONMENT`, which the route walk (`qa/dotnet/skills/test-shapes`) will not run without.
- Cross-stack conventions live in `qa/cicd/ci-conventions` — load it alongside the tool reference.

## Sharding NUnit suites: class filters computed once

**Neither `Microsoft.Playwright.NUnit` nor NUnit shards a run.** `-- Playwright.Shard=i/N` is ignored (the
adapter prints "Playwright>Shard is not implemented") and every shard would run the whole suite. So every
reference shards the same way, per `qa/cicd/ci-conventions` ("membership is computed once, upstream"):

1. A **plan job** builds the test project, lists its tests once, splits the **test classes** into N groups
   and publishes one filter file per shard as an artifact (`<dir>/<i>.filter`, 1-based).
2. Each **shard job** reads `<dir>/<index>.filter` and runs `dotnet test --filter "(<filter>)"` — for UI,
   `--filter "(<filter>)$TIER_CLAUSE&TestCategory!=Flaky&TestCategory!=visual&TestCategory!=lighthouse&TestCategory!=grid"` — the nightly-only visual and Lighthouse categories and the cloud-grid fixtures stay out of the PR gate (`qa/reporting/dotnet/skills/flaky-test-quarantine` for `Flaky`).
   `$TIER_CLAUSE` is computed once per run from the trigger: `&TestCategory=smoke` on a pull request, `&(TestCategory=smoke|TestCategory=critical)` on a push to the default branch, empty on the schedule and a manual run (`qa/manual/suite-tiers`, `qa/cicd/ci-conventions`). It is expanded only inside the double-quoted `--filter` argument. A shard with no test of the lane's tier runs zero tests and passes: `dotnet test` prints "No test matches the given testcase filter" and exits 0 (run on SDK 10.0.301, 2026-12-22). An API suite that runs whole in under 5 minutes takes no tier clause.

`ci/nunit-shards.sh <project> <shards> <dir>`, committed in the repo and run with `bash`:

```bash
#!/usr/bin/env bash
set -euo pipefail

project="$1"
shards="$2"
dir="$3"

mkdir -p "$dir"
dotnet test "$project" --list-tests -- NUnit.DisplayName=FullName \
  | sed -n '/The following Tests are available:/,$p' | sed '1d' \
  | awk '/^[ \t]+[^ \t]/ { sub(/^[ \t]+/, ""); sub(/\([^()]*\)$/, ""); sub(/\.[^.(]+$/, ""); print (sub(/\(.*$/, "") ? $0 "\\(" : $0 ".") }' \
  | LC_ALL=C sort -u \
  | awk -v n="$shards" -v dir="$dir" '
      { i = (NR - 1) % n + 1; filter[i] = filter[i] (filter[i] == "" ? "" : "|") "FullyQualifiedName~" $0 }
      END {
        if (NR < n) { printf "%d test classes for %d shards: lower the shard count\n", NR, n > "/dev/stderr"; exit 1 }
        for (i = 1; i <= n; i++) print filter[i] > (dir "/" i ".filter")
      }'
```

- **`NUnit.DisplayName=FullName`** makes `--list-tests` print `Namespace.Class.Method(args)` instead of the
  bare method name. The first `awk` drops the method and its arguments and keeps the class.
- **One term per class, never per test.** A filter of every test name breaks the command-line length limit
  on some runners (8,191 characters through `cmd.exe`) and needs escaping for every argument list. A class
  term is `FullyQualifiedName~Namespace.Class.` — the trailing `.` keeps `LoginTests` from also matching
  `LoginTestsMobile`. A parameterized fixture (`[TestFixture("de-DE", …)]`) puts its arguments in the full
  name, so its term is `FullyQualifiedName~Namespace.Class\(` (an escaped `(`). If one shard's file still
  grows past a few thousand characters, shard by namespace instead.
- **Classes are dealt round-robin in name order** (`LC_ALL=C`), so the same classes always give the same
  shards. Balance is by class count, not duration. Only lines indented under the "available" header are read.
- **Fewer classes than shards fails the plan job**, naming both numbers — lower the shard count rather than
  run an empty shard.
- `BaseTest` carries `[Parallelizable(ParallelScope.Self)]` and `AuthSetup` signs in once per run, so a
  class never splits across shards and each shard signs in once.
- This is the VSTest runner `UiTests.csproj` uses (`Microsoft.NET.Test.Sdk` + `NUnit3TestAdapter`). A project
  switched to Microsoft.Testing.Platform lists and filters tests differently.
- `BaseTest`'s failure evidence lands in `UiTests/bin/<cfg>/net10.0/playwright-artifacts/`; every UI shard
  uploads that folder on failure (14 days) and `UiTests/bin/<cfg>/net10.0/allure-results/` on every run. What
  the files are and how to read them is `qa/dotnet/skills/evidence-capture`.

## A private package feed

`nuget.config` at the solution root names both feeds and maps every package to one of them. It is committed and holds no credential:

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="company" value="https://nuget.example.test/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
    <packageSource key="company">
      <package pattern="Company.*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

- **The mapping is required, not tidy.** Two sources without one raise `NU1507` under Central Package Management, an error here because
  warnings are errors. It also keeps a package of the company's name from ever being taken from nuget.org: the longest pattern wins.
- **The credential is the environment variable `NuGetPackageSourceCredentials_company`**, its suffix the source's key, case included, and
  its value `Username=<user>;Password=<token>`. The pipeline fills it from its secret store on every step that restores: `dotnet restore`,
  `build`, `test`, and the shard script, which builds. The token can only read packages. NuGet ignores a malformed value without a word,
  and the restore then fails as if there were none.
- On a developer's machine the same variable or the user-level NuGet configuration holds it; never `packageSourceCredentials` in the committed file.
- In an image build it is a secret mount, never an `ARG`: `RUN --mount=type=secret,id=feed,env=NuGetPackageSourceCredentials_company dotnet build …`
  in the `Dockerfile` (syntax 1.10 or later), and `docker build --secret id=feed,env=NuGetPackageSourceCredentials_company …` on the host.

## Container lane

A suite that ships a `Dockerfile` (the *Container* section of `qa/dotnet/skills/ui-project-setup` or
`qa/dotnet/skills/api-project-setup`) runs on any of the three hosts as two steps on the checked-out commit:

```bash
docker build -f UiTests/Dockerfile -t ui-tests:"$COMMIT_SHA" .
docker run --rm --init --ipc=host -e BASE_URL -e E2E_USER -e E2E_PASSWORD \
  -v "$PWD/allure-results:/src/UiTests/bin/Release/net10.0/allure-results" \
  -v "$PWD/artifacts:/src/UiTests/bin/Release/net10.0/playwright-artifacts" ui-tests:"$COMMIT_SHA"
```

- The `docker run` step is the gating test step: it returns `dotnet test`'s exit code, so it carries no
  `continue-on-error` / `continueOnError` / `allow_failure` / `|| true`. The `allure-results/` and
  `artifacts/` uploads run anyway, as after any test step.
- Secrets map from the platform's secret store into the step's environment and pass as `-e NAME`, never
  `--build-arg`.
- `$COMMIT_SHA` is the host's commit variable (`${{ github.sha }}`, `$(Build.SourceVersion)`, `$CI_COMMIT_SHA`).
  GitHub-hosted and Microsoft-hosted Ubuntu runners have a Docker daemon. A GitLab Docker-executor job needs
  the `docker:dind` service of `references/gitlab-ci.md`, and a `-v` source must sit under `$CI_PROJECT_DIR`,
  the job directory dind shares; `$PWD/…` from the project root does.
