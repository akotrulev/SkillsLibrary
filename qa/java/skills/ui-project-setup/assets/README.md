# UI tests

Playwright and TestNG on Java 21. The Gradle wrapper brings the build tool; only a JDK is needed.

## Run

```bash
./gradlew installPlaywrightBrowsers
export BASE_URL=https://staging.example.test E2E_USER=qa@example.test E2E_PASSWORD=…
./gradlew test
```

The browser is installed once, and again after Playwright's version changes.

| Want | Command |
|---|---|
| One class | `./gradlew test --tests '*LoginTest'` |
| One tier | `./gradlew test -Ptier=smoke`; `critical` adds to `smoke`, `regression` (the default) runs everything |
| One area | `./gradlew fatJar`, then `java -jar build/libs/ui-tests.jar -testjar build/libs/ui-tests.jar -xmlpathinjar testng.xml -groups login` |
| See the browser | `HEADED=1 ./gradlew test --tests '*LoginTest'` |
| Step through a test | `PWDEBUG=1 ./gradlew test --tests '*LoginTest'` |
| Style check | `./gradlew checkstyleTest` |

A test in the `flaky` group is left out of `./gradlew test`.

## Environments

A value comes from the environment variable, then `-DNAME=value`, then `src/test/resources/env.properties`. A secret comes from the
environment only and has no line in the file.

| Variable | Holds |
|---|---|
| `BASE_URL` | The address of the app; the file has the local one |
| `E2E_USER`, `E2E_PASSWORD` | A disposable test account |
| `TEST_ENVIRONMENT` | The environment's name: `local`, `dev`, `staging`. Needed when untrusted certificates are accepted |
| `ACCEPT_UNTRUSTED_CERTIFICATES` | `true` accepts a self-signed or otherwise untrusted certificate. Off by default, an environment variable only, and refused when `TEST_ENVIRONMENT` starts with `prod` |

## Report and failures

```bash
./gradlew clean test
./gradlew allureServe
```

- `./gradlew allureReport --single-file=true` writes one HTML file to share.
- A failed test leaves a screenshot, a trace and a video in `build/playwright-artifacts/`, named after the class and the method.
- Open a trace: `./gradlew playwright --args="show-trace build/playwright-artifacts/LoginTest.Should_GreetUser_When_CredentialsAreValid.zip"`.
