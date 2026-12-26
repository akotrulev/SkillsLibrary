# Mobile tests

Appium 3 and TestNG on Java 21. The Gradle wrapper brings the build tool. A JDK, a running Appium server and a booted device are needed.

## Run

```bash
appium
```

In a second terminal, with the emulator or simulator booted:

```bash
cp .env.example .env
set -a; source .env; set +a
./gradlew test
```

| Want | Command |
|---|---|
| One class | `./gradlew test --tests '*OrdersTest'` |
| One tier | `./gradlew test -Ptier=smoke`; `critical` adds to `smoke`, `regression` (the default) runs everything |
| Style check | `./gradlew checkstyleTest` |

A test in the `flaky` group is left out of `./gradlew test`.

## Settings

Every value comes from an environment variable. `.env` is a local copy and is never committed.

| Variable | Holds |
|---|---|
| `PLATFORM` | `android` or `ios` |
| `DEVICE_NAME` | The emulator, simulator or device |
| `PLATFORM_VERSION` | iOS only: the OS version |
| `APP_PATH` | The absolute path of the `.apk`, `.app` or `.ipa` |
| `APPIUM_URL` | The Appium server; `http://127.0.0.1:4723` when it is not set |
| `API_URL`, `E2E_API_TOKEN` | The API the tests create their data through, and its token |
| `E2E_USER`, `E2E_PASSWORD` | A disposable test account |
| `DEVICE_FARM` | Set on a device cloud: no local screen recording |

## Report and failures

```bash
./gradlew clean test
./gradlew allureServe
```

- `./gradlew allureReport --single-file=true` writes one HTML file to share.
- A failed test leaves a screenshot, the page source, the device log and a recording in `build/appium-artifacts/`, named after the class and the method.
