---
paths:
  - "**/config/checkstyle/*.xml"
  - "**/{apitests,api-tests,uitests,ui-tests,mobiletests,mobile-tests,e2e,e2e-tests,acceptance-tests,test-automation,perf-tests}/{build.gradle.kts,build.gradle,pom.xml}"
---

<!-- qa-java rules v1 (2026-12-26): lint. Installed by /qa-java:rules; add this project's Checkstyle config and test-module build files to the paths above. -->

# Test suite lint standards

Severity tags as in `qa-java.md`. Each row is a rule of `qa-java.md` that Checkstyle detects at `severity` `error`, run by `checkstyleTest`.

## Enforced by the build

| House rule (section of `qa-java.md`) | Checkstyle module, id |
|---|---|
| No AssertJ (How a test reads) | `IllegalImport`, `NoAssertJ`, on `org.assertj` |
| A test body has no `if`, `else`, `switch`, ternary or loop (How a test reads) | `IllegalToken`, `TestBodyLinear`, limited to `@Test` methods |
| No `try` in a test or configuration method (How a test reads) | `IllegalToken`, `TestHasNoTry`, limited likewise |
| No empty `catch`; one holding only a comment is empty (How a test reads) | `EmptyCatchBlock`, `commentFormat` `^$` |
| A `catch` names one exception (How a test reads) | `IllegalCatch` |
| No `dependsOnMethods` (Structure) | `RegexpSinglelineJava`, `NoDependsOnMethods` |
| `alwaysRun = true` on configuration methods (Structure) | `RegexpSinglelineJava`, `ConfigAlwaysRun` |
| No `Thread.sleep`, `TimeUnit.<unit>.sleep`, `waitForTimeout` (Waiting, secrets, flakes) | `RegexpSinglelineJava`, `NoSleep` |

- A row the project's config does not enforce is reported. *minor*
- No row is turned off to pass a gate (`engineering:quality-constraints`). *major*
- The config is the test-automation module's own: be-java's unit tests keep their assertion library. *major*
- A base class, driver factory or teardown registry that must catch broadly carries `@SuppressWarnings("checkstyle:IllegalCatch")`. *minor*
- Generated sources are excluded by path in the Gradle task, never by a weaker row. *minor*

The config file, the Gradle task and what each row misses are in `references/lint.md` of the `api-project-setup` skill: delegate to the `qa-api-java` agent, or type `/qa-java:api-project-setup`.
