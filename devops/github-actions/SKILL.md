---
name: github-actions
description: Use when writing or modifying GitHub Actions workflows for build, test and deploy. Triggers "write a GitHub Actions workflow", "add a deploy job". Not for test-suite CI lanes (ci-pipelines).
disable-model-invocation: true
---

# DevOps — GitHub Actions

Authors GitHub Actions workflows for build, test, and deploy across the project's stacks (Java 21 / .NET 10 primary with 8/9 supported / Go 1.27 primary with 1.26 supported / Node 24 LTS) and target clouds (AWS, Azure). Standardizes on reusable workflows, OIDC-based cloud auth, matrix builds, and per-environment gates.

**Version policy:** detect the project's versions (TFM / `engines` / toolchain) and match — never assume. .NET 10 is primary, 8/9 supported (8 LTS ends Nov 2026). Node 20 is EOL (Apr 2026) — 24 is active LTS, 22 maintenance. Go 1.27 is primary, 1.26 supported — the Go version is the project's `go.mod`, read by `setup-go`, never a newer one.

## Inputs needed

1. **Stack(s)**: .NET 8/9/10 / Go (the `go` line) / Java 21+Gradle / Node 22/24 + which package manager (pnpm/npm/yarn)
2. **Target cloud** for deploy: AWS (which service: ECS, Lambda, S3+CloudFront, EKS) or Azure (App Service, Container Apps, AKS, Static Web Apps)
3. **Trigger model**: push to `main` only, PR + push, manual `workflow_dispatch`, scheduled
4. **Environments**: dev / staging / prod, and which require approval
5. **Test reporting**: Allure, JUnit XML, plain text
6. **Secret store**: GitHub Environment secrets, OIDC + cloud role assumption (preferred), or Key Vault / AWS Secrets Manager pulled at deploy time

## Standard workflow shape

Every workflow follows this skeleton: triggers → concurrency → jobs (build → test → deploy with environment gate).

```yaml
name: ci
on:
  push:
    branches: [main]
  pull_request:
    branches: [main]
  workflow_dispatch:

concurrency:
  group: ${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: ${{ github.event_name == 'pull_request' }}

permissions:
  contents: read
  id-token: write    # required for OIDC cloud auth
  checks: write      # required for test reporters

jobs:
  build-test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v6
      # ... stack-specific steps below

  deploy-staging:
    needs: build-test
    if: github.ref == 'refs/heads/main'
    environment: staging        # gated via GitHub Environments
    runs-on: ubuntu-latest
    steps:
      # ... cloud-specific deploy below
```

`concurrency` cancels in-flight PR runs but never cancels `main`. `id-token: write` is required for OIDC; never use static cloud credentials as repo secrets.

## Per-stack build/test jobs

### .NET (8/9/10 — match the project's TFM)

```yaml
- uses: actions/setup-dotnet@v5
  with: { dotnet-version: '10.0.x' }   # or 8.0.x / 9.0.x — match the TFM

- name: Restore
  run: dotnet restore

- name: Build
  run: dotnet build --configuration Release --no-restore

- name: Test
  run: dotnet test --configuration Release --no-build --logger "trx;LogFileName=test-results.trx" --collect:"XPlat Code Coverage"

- name: Upload test results
  if: always()
  uses: actions/upload-artifact@v4
  with:
    name: dotnet-test-results
    path: '**/test-results.trx'
```

NuGet caching is automatic via `setup-dotnet` when a `global.json` or `*.sln` is present. For larger solutions add `actions/cache@v4` on `~/.nuget/packages` keyed by `Directory.Packages.props` / `packages.lock.json`.

### Go (1.27 primary, 1.26 supported — the version is `go.mod`'s)

Four jobs that run in parallel; each is its own check on the PR.

```yaml
go-test:
  runs-on: ubuntu-latest
  steps:
    - uses: actions/checkout@v6
    - uses: actions/setup-go@v7
      with:
        go-version-file: go.mod          # the go line (or toolchain line) — never a newer Go
        cache-dependency-path: go.sum

    - name: Module files are tidy
      run: go mod tidy -diff

    - name: Generated code is current
      run: |
        go generate ./...
        git diff --exit-code

    - name: sqlc output is current       # only where sqlc.yaml exists; sqlc is a `tool` in go.mod
      run: go tool sqlc diff

    - run: go vet ./...

    - name: Test
      run: go test -race -shuffle=on ./...

go-lint:
  runs-on: ubuntu-latest
  steps:
    - uses: actions/checkout@v6
    - uses: actions/setup-go@v7
      with: { go-version-file: go.mod, cache-dependency-path: go.sum }
    - uses: golangci/golangci-lint-action@v9
      with:
        version: v2.16.0                 # pinned: a linter release is a change to review, not a surprise

go-integration:
  runs-on: ubuntu-latest                 # Docker is on the runner; testcontainers-go starts postgres:18 itself
  steps:
    - uses: actions/checkout@v6
    - uses: actions/setup-go@v7
      with: { go-version-file: go.mod, cache-dependency-path: go.sum }
    - run: go test -race -tags integration -count=1 ./...

go-vulncheck:
  runs-on: ubuntu-latest
  steps:
    - uses: actions/checkout@v6
    - uses: actions/setup-go@v7
      with: { go-version-file: go.mod, cache-dependency-path: go.sum }
    - run: go run golang.org/x/vuln/cmd/govulncheck@v1.11.0 ./...
```

Notes:
- `go mod tidy -diff` (1.23+) prints the change and exits non-zero without touching the files; `go generate` then `git diff --exit-code` fails when a generated file (`*.gen.go`, sqlc output) is stale — generated code is committed, so a stale one shows as a diff.
- **The integration lane is its own job**, behind the `integration` build tag, so the unit job stays free of Docker and fast. If the job must run inside a `golang` container, mount the host's socket (`options: -v /var/run/docker.sock:/var/run/docker.sock`): that is what ran locally, with `postgres:18` started from inside the container by testcontainers-go v0.45.0.
- **golangci-lint**: the action installs the pinned release; the config is the project's `.golangci.yml` (`be-go:rules`). `-race` needs cgo on the runner, which `ubuntu-latest` has; the image build is the only `CGO_ENABLED=0` step.
- **govulncheck** exits non-zero when it finds a vulnerability the code reaches. A standard-library finding is fixed by a newer patch of the same line (a `toolchain` directive, a newer image), never by raising the `go` line; run the job on a `schedule:` as well, since new advisories land without a code change. Add `-tags integration` to scan the integration code.
- `setup-go` caches the module and build caches by default; `cache-dependency-path: go.sum` keys the cache on the lockfile (the default key is `go.mod`).
- Sources read 2026-12-17: `actions/setup-go` v7.1.0 (`go-version-file` reads `go.mod`; the `toolchain` line wins over `go`), `golangci/golangci-lint-action` v9.3.0, golangci-lint v2.16.0, govulncheck v1.11.0 (`golang.org/x/vuln`). The commands ran in Docker over the Go service skeleton; the YAML itself did not run on a runner.

### Java 21 + Gradle

```yaml
- uses: actions/setup-java@v5
  with:
    distribution: temurin
    java-version: '21'
    cache: gradle

- name: Build & test
  run: ./gradlew build --no-daemon

- name: Upload test results
  if: always()
  uses: actions/upload-artifact@v4
  with:
    name: java-test-results
    path: '**/build/test-results/**/*.xml'
```

For Maven: `cache: maven` and `./mvnw verify`. The `--no-daemon` flag matters on ephemeral runners — daemons leak between cached state and slow cold starts.

### Node 24 + pnpm (TypeScript)

```yaml
- uses: pnpm/action-setup@v4     # reads the version from package.json "packageManager" — don't double-pin here
- uses: actions/setup-node@v6
  with:
    node-version: '24'           # active LTS; '22' for maintenance-LTS projects — never EOL 20
    cache: pnpm

- name: Install
  run: pnpm install --frozen-lockfile

- name: Type-check
  run: pnpm tsc --noEmit

- name: Lint
  run: pnpm lint

- name: Test
  run: pnpm test --reporter=junit --outputFile=reports/junit.xml
```

`--frozen-lockfile` is mandatory in CI — a CI run that mutates the lockfile is a footgun. For Vitest add `vitest run` (no watch) and configure `reporters: ['junit']` in `vitest.config.ts`.

## Matrix builds

When the same stack must build against multiple versions/OSes:

```yaml
strategy:
  fail-fast: false
  matrix:
    dotnet: ['8.0.x', '10.0.x']
    os: [ubuntu-latest, windows-latest]
runs-on: ${{ matrix.os }}
```

`fail-fast: false` so one failing combination doesn't kill the others — you want every diagnostic in one run.

## Cloud auth (OIDC, never static keys)

### AWS

Pre-create an IAM role with a trust policy for GitHub's OIDC provider, then:

```yaml
- uses: aws-actions/configure-aws-credentials@v4
  with:
    role-to-assume: arn:aws:iam::123456789012:role/github-actions-deploy
    aws-region: eu-west-1
```

The role's trust policy must restrict `sub` to a specific repo + branch / environment — never `repo:org/*`.

### Azure

```yaml
- uses: azure/login@v2
  with:
    client-id: ${{ vars.AZURE_CLIENT_ID }}
    tenant-id: ${{ vars.AZURE_TENANT_ID }}
    subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID }}
```

The federated credential on the Azure AD app registration must scope to `repo:<org>/<repo>:environment:<env>`. Never use `azure/login` with a client secret stored in `secrets.*`.

## Deploy job patterns

### AWS — container to ECS / Lambda

```yaml
deploy-aws:
  needs: build-test
  environment: prod
  runs-on: ubuntu-latest
  env:
    IMAGE_REPO: orders-api                  # ECR repository name
  steps:
    - uses: actions/checkout@v6
    - uses: aws-actions/configure-aws-credentials@v4
      with:
        role-to-assume: ${{ vars.AWS_ROLE }}
        aws-region: ${{ vars.AWS_REGION }}
    - uses: aws-actions/amazon-ecr-login@v2
      id: ecr
    - uses: docker/setup-buildx-action@v3
    - name: Build & push image
      uses: docker/build-push-action@v6
      with:
        context: .
        push: true
        tags: ${{ steps.ecr.outputs.registry }}/${{ env.IMAGE_REPO }}:${{ github.sha }}
        cache-from: type=gha
        cache-to: type=gha,mode=max
        provenance: true
        sbom: true
    - name: Deploy to ECS
      run: aws ecs update-service --cluster ${{ vars.ECS_CLUSTER }} --service ${{ vars.ECS_SERVICE }} --force-new-deployment
```

`docker/build-push-action` + `type=gha` cache reuses BuildKit layers across runs — raw `docker build`/`tag`/`push` rebuilds cold every time and skips provenance/SBOM (see `devops/docker` for the image-side rules).

### Azure — App Service / Container Apps

```yaml
deploy-azure:
  needs: build-test
  environment: prod
  runs-on: ubuntu-latest
  steps:
    - uses: azure/login@v2
      with: { client-id: ${{ vars.AZURE_CLIENT_ID }}, tenant-id: ${{ vars.AZURE_TENANT_ID }}, subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID }} }
    - uses: azure/webapps-deploy@v3
      with:
        app-name: ${{ vars.APP_NAME }}
        package: ./publish
```

For Container Apps, push to ACR (`docker/login-action` + ACR) then `az containerapp update --image ...`.

## Reusable workflows and composite actions

Once you have the same build/test for 3+ repos, extract:

```yaml
# .github/workflows/reusable-dotnet-build.yml
on:
  workflow_call:
    inputs:
      dotnet-version: { type: string, default: '8.0.x' }
    secrets:
      NUGET_API_KEY: { required: false }
```

Caller:

```yaml
jobs:
  build:
    uses: org/.github/.github/workflows/reusable-dotnet-build.yml@v1
    with: { dotnet-version: '8.0.x' }
    secrets: inherit
```

Pin reusable workflows by tag (`@v1`) or SHA, never `@main` — a change in a shared workflow should be a deliberate consumer update.

## Allure reporting

Upload the raw results as an artifact here; the **report generation/publishing pipeline belongs to the QA domain** — `qa/cicd/<stack>/skills/ci-pipelines` (Allure-publish step) and `qa/reporting/<stack>` own it. Don't wire a third-party gh-pages Allure action into an app-deploy workflow.

```yaml
- name: Upload Allure results
  if: always()
  uses: actions/upload-artifact@v4
  with:
    name: allure-results
    path: allure-results
    retention-days: 14
```

## Rules

The standards this skill's output must meet are the devops rule files, not a list here: `pipelines.md` (permissions, action pinning, deploy gating, secrets scope, step names) and `devops.md` (OIDC only, runtime and lockfile pinning). Read the project's copy in `.claude/rules/devops/`, or the plugin's in `devops/rules/` when the project has not installed them (`/devops:rules` does). Where they and this skill's recipes disagree, the rule files win.

## GitHub-specific pitfalls

- `secrets.*` for true secrets, `vars.*` for non-secret config (region, app name, role ARN).
- Set `working-directory` once at the job level, not on every step.
- No `cron:` at minute 0: every popular scheduler fires there, so offset by a few minutes.
- No bare `runs-on: self-hosted`: name a labelled runner group.

## Generation steps

1. Confirm stack(s), trigger model, target cloud, and environments with the user.
2. Generate `.github/workflows/ci.yml` with the standard skeleton (triggers + concurrency + permissions + jobs).
3. Insert the per-stack build/test job from the templates above.
4. Insert the cloud deploy job for the target. Gate via `environment:`. Use OIDC.
5. If multiple repos need the same pipeline, extract a reusable workflow and call it from `ci.yml`.
6. Validate locally with `actionlint` (`brew install actionlint`) before committing.
