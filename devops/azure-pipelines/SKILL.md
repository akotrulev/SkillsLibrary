---
name: azure-pipelines
description: Use when writing or modifying Azure DevOps YAML pipelines for build, test and deploy. Triggers "write an Azure Pipelines YAML", "add a stage". Not for test-suite CI lanes (ci-pipelines).
disable-model-invocation: true
---

# DevOps — Azure Pipelines

Authors Azure DevOps YAML pipelines for build, test, and deploy across the project's stacks (Java 21 / .NET 10 primary with 8/9 supported / Go 1.27 primary with 1.26 supported / Node 24 LTS) and target clouds (AWS, Azure). Standardizes on multi-stage pipelines, template reuse, environment approvals, and Azure Service Connections (Workload Identity Federation — OIDC, not service principal secrets).

**Version policy:** detect the project's versions (TFM / `engines` / toolchain) and match — never assume. .NET 10 is primary, 8/9 supported (8 LTS ends Nov 2026). Node 20 is EOL (Apr 2026) — 24 is active LTS, 22 maintenance. Java 21 LTS is the default. Go 1.27 is primary, 1.26 supported: the Go version is the `go` line of `go.mod`. Never put a job on a newer SDK/runtime than the project targets.

## Inputs needed

1. **Stack(s)**: .NET 10 (8/9 supported) / Go (the `go` line) / Java 21 + Gradle / Node 24 (22 maintenance) + which package manager
2. **Target cloud**: Azure (App Service, Container Apps, AKS, Static Web Apps, Functions) or AWS (ECS, Lambda, S3+CloudFront, EKS)
3. **Agent pool**: Microsoft-hosted (`ubuntu-latest`, `windows-latest`) or self-hosted (which pool/demands?)
4. **Trigger model**: branch CI (`main`, `release/*`), PR validation, tag, scheduled, manual
5. **Environments**: dev / test / prod and which need approvals or branch-control checks
6. **Service connections** available: Azure RM (Workload Identity / WIF preferred), AWS, Docker registry
7. **Variable groups / Key Vault**: where secrets live

## Standard pipeline shape

Multi-stage pipeline: `Build` → `Test` → `Deploy_Dev` → `Deploy_Prod`. Each stage runs only when its predecessors succeed; deploys target an Environment that owns the approval.

```yaml
trigger:
  branches: { include: [main, 'release/*'] }
pr:
  branches: { include: [main] }

# Avoid redundant runs from a PR + the push that opens it
pool:
  vmImage: ubuntu-latest

variables:
  - group: shared-config           # non-secret group
  - group: shared-secrets-kv       # variable group linked to Key Vault
  - name: buildConfiguration
    value: Release

stages:
- stage: Build
  jobs: [...]

- stage: Test
  dependsOn: Build
  jobs: [...]

- stage: Deploy_Dev
  dependsOn: Test
  condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/main'))
  jobs:
  - deployment: deploy
    environment: dev
    strategy:
      runOnce:
        deploy:
          steps: [...]

- stage: Deploy_Prod
  dependsOn: Deploy_Dev
  condition: and(succeeded(), startsWith(variables['Build.SourceBranch'], 'refs/heads/release/'))
  jobs:
  - deployment: deploy
    environment: prod   # approval lives on this Environment
    strategy:
      runOnce:
        deploy:
          steps: [...]
```

Approval gates live on the **Environment** (Pipelines → Environments → Approvals & checks). The YAML stays clean; the approval policy stays auditable in one place.

## Per-stack build/test jobs

### .NET (10 primary; match the project's TFM)

```yaml
- stage: Build
  jobs:
  - job: build
    steps:
    - task: UseDotNet@2
      inputs: { packageType: sdk, version: '10.0.x' }   # match the TFM: '8.0.x' / '9.0.x' down-level

    - task: Cache@2
      inputs:
        key: 'nuget | "$(Agent.OS)" | **/packages.lock.json,**/*.csproj'
        path: $(NUGET_PACKAGES)
      displayName: Cache NuGet

    - script: dotnet restore --locked-mode
      displayName: Restore

    - script: dotnet build --configuration $(buildConfiguration) --no-restore
      displayName: Build

    - script: dotnet test --configuration $(buildConfiguration) --no-build --logger "trx" --collect:"XPlat Code Coverage" --results-directory $(Agent.TempDirectory)/TestResults
      displayName: Test

    - task: PublishTestResults@2
      condition: succeededOrFailed()
      inputs:
        testResultsFormat: VSTest
        testResultsFiles: '**/*.trx'
        searchFolder: $(Agent.TempDirectory)/TestResults
        mergeTestResults: true

    - task: PublishCodeCoverageResults@2
      condition: succeededOrFailed()
      inputs:
        summaryFileLocation: $(Agent.TempDirectory)/TestResults/**/coverage.cobertura.xml
```

`--locked-mode` requires `packages.lock.json` to be committed — that's a feature, not friction. `condition: succeededOrFailed()` so test results publish even on a build failure.

### Go (1.27 primary, 1.26 supported — the version is `go.mod`'s)

The four jobs share one step template, which reads the `go` line, installs that Go and restores the module cache:

```yaml
# templates/go-setup.yml
steps:
- script: |
    echo "##vso[task.setvariable variable=goVersion]$(awk '/^go /{split($2,v,"."); print v[1]"."v[2]}' go.mod)"
  displayName: Read the go line from go.mod

- task: GoTool@0
  inputs: { version: '$(goVersion)' }        # major.minor resolves to the newest patch of that line

- task: Cache@2
  inputs:
    key: 'go | "$(Agent.OS)" | go.sum'
    path: $(GOMODCACHE)
  displayName: Cache Go modules
```

```yaml
variables:
  GOMODCACHE: $(Pipeline.Workspace)/.gomod

stages:
- stage: Build
  jobs:
  - job: go_test
    steps:
    - template: templates/go-setup.yml

    - script: go mod tidy -diff
      displayName: Module files are tidy

    - script: |
        go generate ./...
        git diff --exit-code
      displayName: Generated code is current

    - script: go tool sqlc diff               # only where sqlc.yaml exists; sqlc is a `tool` in go.mod
      displayName: sqlc output is current

    - script: go vet ./...
      displayName: Vet

    - script: go run gotest.tools/gotestsum@v1.13.0 --junitfile $(Agent.TempDirectory)/junit.xml -- -race -shuffle=on ./...
      displayName: Test

    - task: PublishTestResults@2
      condition: succeededOrFailed()
      inputs:
        testResultsFormat: JUnit
        testResultsFiles: $(Agent.TempDirectory)/junit.xml

  - job: go_lint
    steps:
    - script: docker run --rm -v "$PWD":/src -w /src golangci/golangci-lint:v2.16.0 golangci-lint run
      displayName: golangci-lint v2.16.0      # pinned: a linter release is a change to review

  - job: go_integration
    steps:
    - template: templates/go-setup.yml
    - script: go test -race -tags integration -count=1 ./...
      displayName: Integration tests (testcontainers-go, Docker on the agent)

  - job: go_vulncheck
    steps:
    - template: templates/go-setup.yml
    - script: go run golang.org/x/vuln/cmd/govulncheck@v1.11.0 ./...
      displayName: govulncheck
```

Notes:
- `GoTool@0` accepts `1.27` and installs the newest 1.27 patch; the version comes from `go.mod` through the `##vso[task.setvariable]` line, so a `go 1.26` project gets Go 1.26 with no edit here. `GOMODCACHE` is a pipeline variable and so an environment variable of every step: `go` reads it, and the `Cache@2` task keys on it.
- `go mod tidy -diff` prints the change and exits non-zero without touching the files; `go generate` then `git diff --exit-code` fails on a stale generated file (generated code is committed). `gotestsum` wraps `go test -race -shuffle=on ./...` only to write the JUnit file `PublishTestResults@2` reads.
- **golangci-lint runs from its pinned image**, not a `curl | sh` installer or `go install` (its docs: `go install` is not guaranteed to work); the config is the project's `.golangci.yml` (`be-go:rules`).
- **The integration lane is its own job** behind the `integration` build tag; Microsoft-hosted `ubuntu-latest` agents have Docker, so testcontainers-go starts `postgres:18` itself. In a `container:` job, mount the socket (`options: -v /var/run/docker.sock:/var/run/docker.sock`): that form ran locally, from inside a `golang` container.
- `govulncheck` fails the job on a vulnerability the code reaches; a standard-library finding is fixed by a newer patch of the same line, never by raising the `go` line. Add a `schedules:` trigger as well: new advisories land without a code change.
- Sources read 2026-12-17: the `GoTool@0` task source (v0.283: `major.minor` and `major.minor.patch`), the golangci-lint v2.16.0 image, govulncheck v1.11.0, gotestsum v1.13.0. The commands ran in Docker over the Go service skeleton; the YAML did not run on an Azure agent.

### Java 21 + Gradle

```yaml
- stage: Build
  jobs:
  - job: build
    steps:
    - task: JavaToolInstaller@0
      inputs: { versionSpec: '21', jdkArchitectureOption: x64, jdkSourceOption: PreInstalled }

    - task: Cache@2
      inputs:
        key: 'gradle | "$(Agent.OS)" | **/build.gradle*,**/gradle-wrapper.properties'
        path: $(HOME)/.gradle/caches
      displayName: Cache Gradle

    - task: Gradle@3
      inputs:
        gradleWrapperFile: gradlew
        tasks: 'build --no-daemon'
        publishJUnitResults: true
        testResultsFiles: '**/build/test-results/test/TEST-*.xml'
        codeCoverageToolOption: JaCoCo
        codeCoverageClassFilesDirectories: 'build/classes/java/main'
```

The `Gradle@3` task auto-publishes JUnit + JaCoCo — don't reinvent that with manual `PublishTestResults@2` unless you need it.

### Node 24 + pnpm (TypeScript)

```yaml
- stage: Build
  jobs:
  - job: build
    steps:
    - task: NodeTool@0
      inputs: { versionSpec: '24.x' }   # 22.x for maintenance LTS; 20 is EOL

    - script: |
        corepack enable
        corepack prepare --activate   # version from package.json `packageManager` — don't double-pin
      displayName: Enable pnpm

    - task: Cache@2
      inputs:
        key: 'pnpm | "$(Agent.OS)" | pnpm-lock.yaml'
        path: $(Pipeline.Workspace)/.pnpm-store
      displayName: Cache pnpm store

    - script: |
        pnpm config set store-dir $(Pipeline.Workspace)/.pnpm-store
        pnpm install --frozen-lockfile
      displayName: Install

    - script: pnpm tsc --noEmit
      displayName: Type-check

    - script: pnpm test --reporter=junit --outputFile=$(Agent.TempDirectory)/junit.xml
      displayName: Test

    - task: PublishTestResults@2
      condition: succeededOrFailed()
      inputs:
        testResultsFormat: JUnit
        testResultsFiles: $(Agent.TempDirectory)/junit.xml
```

## Matrix builds

```yaml
- job: test
  strategy:
    matrix:
      linux:
        imageName: ubuntu-latest
      windows:
        imageName: windows-latest
    maxParallel: 2
  pool:
    vmImage: $(imageName)
  steps: [...]
```

`maxParallel` keeps the concurrent agent count under what the org licenses.

## Cloud auth — Workload Identity (OIDC), not secrets

### Azure (Workload Identity Federation)

Create the Service Connection as **Azure Resource Manager → Workload Identity federation (automatic)** in Project Settings → Service connections. The connection issues short-lived tokens via OIDC.

```yaml
- task: AzureCLI@2
  inputs:
    azureSubscription: 'azure-sc-prod'   # WIF service connection name
    scriptType: bash
    scriptLocation: inlineScript
    inlineScript: |
      az webapp deploy --resource-group $(RG) --name $(APP) --src-path ./publish.zip --type zip
```

Never create a service principal + secret manually and stash it in a variable group. WIF removes the secret entirely.

### AWS (OIDC via AssumeRoleWithWebIdentity)

Use the **AWS Toolkit for Azure DevOps** extension; configure the AWS service connection as OIDC.

```yaml
- task: AWSShellScript@1
  inputs:
    awsCredentials: 'aws-sc-prod'      # OIDC service connection name
    regionName: eu-west-1
    scriptType: inline
    inlineScript: |
      aws ecs update-service --cluster $(CLUSTER) --service $(SERVICE) --force-new-deployment
```

The IAM role's trust policy scopes `sub` to `<org>/<project>:environment:<env>` — never `*`.

## Deployment jobs vs regular jobs

For anything that touches an Environment, use a **`deployment:` job**, not `job:`. Only `deployment:` jobs trigger Environment approvals, deployment history, and per-environment checks.

```yaml
- stage: Deploy_Prod
  jobs:
  - deployment: deploy
    environment: prod        # this is what the approval is attached to
    strategy:
      runOnce:
        deploy:
          steps: [...]
```

Strategies:
- `runOnce` — simplest, what most stages need
- `rolling` — for VM scale sets / multi-instance rollouts
- `canary` — for percentage-based releases (rare unless infra supports it)

## Templates (reuse)

### Local template

```yaml
# templates/dotnet-build.yml
parameters:
- name: configuration
  type: string
  default: Release
steps:
- task: UseDotNet@2
  inputs: { packageType: sdk, version: '10.0.x' }   # match the project's TFM
- script: dotnet build --configuration ${{ parameters.configuration }}
```

Caller:

```yaml
steps:
- template: templates/dotnet-build.yml
  parameters:
    configuration: Release
```

### Cross-repo template (recommended for 3+ pipelines)

```yaml
resources:
  repositories:
  - repository: templates
    type: git
    name: platform/ci-templates
    ref: refs/tags/v1.4.0

stages:
- template: dotnet-ci.yml@templates
```

Pin the `ref:` to a tag. A change in the templates repo should be a deliberate consumer update.

## Variables, variable groups, and Key Vault

- **Inline `variables:`** — non-secret, per-pipeline values (e.g., `buildConfiguration`)
- **Variable groups** (Library → Variable groups) — shared, non-secret config; mark sensitive values as secret
- **Key Vault-backed variable groups** — preferred for secrets; values are pulled at runtime, masked in logs, and rotated in one place
- **Pipeline secrets** — only when a value is truly per-pipeline and not appropriate for KV

Never define a secret in `variables:` at the top of the YAML (it leaks into every step's env).

## Allure reporting

Publish the raw results as a pipeline artifact here; the **report generation/publishing pipeline belongs to the QA domain** — `qa/cicd/<stack>/skills/ci-pipelines` (Allure-publish step) and `qa/reporting/<stack>` own it. Don't wire a third-party Allure publishing task into an app-deploy pipeline.

```yaml
- task: PublishPipelineArtifact@1
  condition: always()
  inputs:
    targetPath: allure-results
    artifact: allure-results

- task: PublishTestResults@2      # native Azure DevOps test tab
  condition: always()
  inputs: { testResultsFormat: JUnit, testResultsFiles: '**/test-results.xml' }
```

## Rules

The standards this skill's output must meet are the devops rule files, not a list here: `pipelines.md` (deploy gating, Key Vault-linked secrets, `demands:` and pools for prod, `continueOnError`, caches, `displayName:`) and `devops.md` (Workload Identity Federation, task and version pinning, `--locked-mode`). Read the project's copy in `.claude/rules/devops/`, or the plugin's in `devops/rules/` when the project has not installed them (`/devops:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Azure Pipelines-specific pitfalls

- One `deployment:` job per target environment; approvals live on the Environment, not in YAML.
- No `vmImage: ubuntu-latest` for a prod deploy that needs to reach a private VNet: use a self-hosted agent.
- `${{ }}` is compile-time and `$( )` is runtime; never a template expression where a runtime value is needed.
- No `dependsOn:` chains that flatten parallelism (`C` depends on `B` when it only needs `A`).
- No `displayName:` left as the default task title.
- No classic build definitions beside YAML in one project: migrate fully.

## Generation steps

1. Confirm stacks, target cloud, environments, approval model, and agent pool with the user.
2. Generate `azure-pipelines.yml` with `trigger:` / `pr:` / `pool:` / `variables:` / `stages:`.
3. Add the per-stack `Build` job from the templates above.
4. Add a `Test` stage (often folded into `Build` for small projects; separate stage when matrix or long).
5. Add `Deploy_<Env>` stages using `deployment:` jobs and Environments. Wire WIF service connections.
6. If multiple pipelines share logic, extract templates and `resources: repositories:` them in.
7. Validate with `az pipelines validate` or the **Validate** button in the YAML editor before merging.
