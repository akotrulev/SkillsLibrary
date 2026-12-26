---
name: ci-pipelines
description: Use when wiring a test suite into CI on GitHub Actions, Azure Pipelines or GitLab; shards, Allure publishing, OIDC. Triggers "add a CI pipeline for the tests". Not for cross-CI rules (ci-conventions).
disable-model-invocation: true
---

# QA — CI Pipelines (Java 21)

One registered skill, 3 tools — a project uses exactly one. Identify the project's tool
(dependencies, docker-compose, infra config; ask one question if ambiguous), then **read the matching
`references/<tool>.md` end-to-end before writing any code** — it carries the full model, patterns,
templates, anti-patterns, and hard rules for that tool. This file only routes and points to the rule
file shared by every tool in the family.

## Tools in this family

| Read | Use when |
|------|----------|
| `references/github-actions.md` | Repo lives on GitHub — workflows, `strategy.matrix` sharding, OIDC to cloud |
| `references/azure-pipelines.md` | Azure DevOps (house default per global rules) — YAML pipelines, environments, service connections |
| `references/gitlab-ci.md` | Repo lives on GitLab — `.gitlab-ci.yml`, parallel matrix, GitLab Pages for reports |

Any host: [`references/fat-jar-and-container.md`](references/fat-jar-and-container.md) — the suite as one runnable test jar, and a containerized run that writes a single-file Allure report to a mounted volume. Each host reference's container lane points there.

## Rules

The standards every tool shares are the qa-java rule file `qa-java-ci.md`, not a list here. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where it and a tool reference disagree, the rule file wins for anything both cover; each reference adds the rules specific to its tool. Cross-stack conventions live in `qa/cicd/ci-conventions`: load it alongside the tool reference.

**A manual run offers two lists**, the environment and the tier (the GitHub Actions and Azure references, "The manual run"). Production is never on the list, because these tests create data. The chosen name reaches every job as `TEST_ENVIRONMENT`, which the route walk (`qa/java/skills/test-shapes`) will not run without; the tier reaches Gradle as `-Ptier`.

## A private package feed

The `repositories` block of `build.gradle.kts` names both repositories and ties the company's packages to its own. It is committed and holds no credential:

```kotlin
repositories {
    mavenCentral()
    exclusiveContent {
        forRepository {
            maven {
                name = "company"
                url = uri("https://maven.example.test/releases")
                credentials(PasswordCredentials::class)
            }
        }
        filter { includeGroupAndSubgroups("com.company") }
    }
}
```

- **`exclusiveContent` is required, not tidy.** `com.company` and the groups under it come from the company's repository only, so a package of that name on Maven Central is never taken; every other package skips the private one.
- **The credential is two Gradle properties named after the repository**, `companyUsername` and `companyPassword`. The pipeline fills them as the environment variables `ORG_GRADLE_PROJECT_companyUsername` and `ORG_GRADLE_PROJECT_companyPassword`, letter case included, from its secret store, on **every step that runs Gradle**: `compileTestJava`, `test`, `installPlaywrightBrowsers`. The token can only read packages.
- Without them the build stops before it compiles, with "The following Gradle properties are missing for 'company' credentials", even in a module that uses no company package.
- On a developer's machine the two properties go into `~/.gradle/gradle.properties`, never into the project's `gradle.properties`.
- In an image build they are secret mounts, never an `ARG`: `RUN --mount=type=secret,id=feed-user,env=ORG_GRADLE_PROJECT_companyUsername --mount=type=secret,id=feed-token,env=ORG_GRADLE_PROJECT_companyPassword ./gradlew --no-daemon fatJar` in the `Dockerfile`, whose first line then names syntax 1.10 or later, and `docker build --secret id=feed-user,env=ORG_GRADLE_PROJECT_companyUsername --secret id=feed-token,env=ORG_GRADLE_PROJECT_companyPassword .` on the host.
