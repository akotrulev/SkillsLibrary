# API tests

RestAssured and TestNG on Java 21. The Gradle wrapper brings the build tool; only a JDK is needed.

## Run

```bash
API_URL=https://api.staging.example.test TEST_ENVIRONMENT=staging ./gradlew test
```

| Want | Command |
|---|---|
| One class | `./gradlew test --tests '*HealthTest'` |
| One tier | `./gradlew test -Ptier=smoke`; `critical` adds to `smoke`, `regression` (the default) runs everything |
| One area | `./gradlew fatJar`, then `java -jar build/libs/api-tests.jar -testjar build/libs/api-tests.jar -xmlpathinjar testng.xml -groups orders` |
| Style check | `./gradlew checkstyleTest` |

A test in the `flaky` group is left out of `./gradlew test`.

## Environments

A value comes from the environment variable, then `-DNAME=value`, then `src/test/resources/env.properties`. A secret comes from the
environment only and has no line in the file.

| Variable | Holds |
|---|---|
| `API_URL` | The address of the service; the file has the local one |
| `TEST_ENVIRONMENT` | The environment's name: `local`, `dev`, `staging`. It has no default. The route walk needs it and refuses a name that starts with `prod` |
| `ACCEPT_UNTRUSTED_CERTIFICATES` | `true` accepts a self-signed or otherwise untrusted certificate. Off by default, an environment variable only, and refused when `TEST_ENVIRONMENT` starts with `prod` |

## Report

```bash
./gradlew clean test
./gradlew allureServe
```

`./gradlew allureReport --single-file=true` writes one HTML file to share. Each request and response is in the report; the header that signs a
client in is hidden. The records of a failed test are kept in the environment, and their ids are in the log.
