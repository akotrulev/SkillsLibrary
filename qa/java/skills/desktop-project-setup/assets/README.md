# Desktop tests

Appium 3 and TestNG on Java 21. The Gradle wrapper brings the build tool. A JDK, a running Appium server and the installed app are needed, in a session with a visible desktop.

## Run

```bash
appium
```

In a second terminal:

```bash
cp .env.example .env
set -a; source .env; set +a
./gradlew test
```

| Want | Command |
|---|---|
| One class | `./gradlew test --tests '*SmokeTest'` |
| One tier | `./gradlew test -Ptier=smoke`; `critical` adds to `smoke`, `regression` (the default) runs everything |
| Style check | `./gradlew checkstyleTest` |

A test in the `flaky` group is left out of `./gradlew test`. Tests run one at a time: the desktop has one focus.

## Settings

Every value comes from an environment variable. `.env` is a local copy and is never committed.

| Variable | Holds |
|---|---|
| `PLATFORM` | `macos` or `windows` |
| `APP_ID` | macOS: the bundle id. Windows: the path of the exe, or the app's AUMID |
| `APP_ARGUMENTS` | Launch arguments, when a test needs them |
| `APPIUM_URL` | The Appium server; `http://127.0.0.1:4723` when it is not set |
| `E2E_USER`, `E2E_PASSWORD` | A disposable test account |

## Report and failures

```bash
./gradlew clean test
./gradlew allureServe
```

- `./gradlew allureReport --single-file=true` writes one HTML file to share.
- A failed test leaves a screenshot and the page source in `build/appium-artifacts/`, named after the class and the method.
