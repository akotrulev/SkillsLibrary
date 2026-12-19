# The inner loop, per toolchain

The commands behind `quality-constraints` → "The inner loop". Read the section for the toolchain the task builds with. Each section lists the scoped command used while iterating; the close-out runs the whole set once, as the task's `Gate:` line or the stack's rule files name it.

## .NET (`dotnet`, `msbuild`)

- **Output goes to a log file, never into a pipe:** `dotnet build <proj> > /tmp/build.log 2>&1; tail -40 /tmp/build.log`. MSBuild leaves its worker nodes running for reuse, they inherit the pipe, and `dotnet build … | tail` then never returns. Keep node reuse on: it is what makes the next build fast. Where a pipe cannot be avoided, pass `-nodeReuse:false` on that one command. `dotnet build-server shutdown` stops nodes left over from earlier builds. `--disable-build-servers` also drops build caching, so keep it for caches you suspect are stale.
- **Build once, then test without building:** `dotnet test <proj> --no-build`. A `dotnet test` without `--no-build` builds again.
- **Unit tests first, scoped to the class:** `dotnet test <UnitTests.csproj> --no-build --filter "FullyQualifiedName~<Class>"`. Under Microsoft.Testing.Platform (`global.json` `test.runner`), the filter option comes from the test framework: `dotnet test --help` lists it.
- **Integration tests (Testcontainers, migrations) scoped to the area being changed:** tag each fixture `[Category("<area>")]` and run `--filter "Category=<area>"`. The whole integration project runs once, at close.
- **The acceptance, API or UI suite is filtered by class while iterating** (`--filter "FullyQualifiedName~<Class>"`), and runs whole once, at close.
- **Format once, at close, on the changed files:** `dotnet format <sln> --include <path> <path>`, then `dotnet format <sln> --verify-no-changes` once. `--include` takes paths relative to the working directory, so an absolute path matches nothing. A whole-solution `--verify-no-changes` took 19 s per run (99 s under load), so it never runs after each edit.
- **Coverage once, at close** (`--collect:"XPlat Code Coverage"`, or `--coverage` under Microsoft.Testing.Platform).

## Go

- Test the package being changed: `go test -race ./internal/<pkg>/...`, with `-run <TestName>` for one test. Successful results are cached per package, so unchanged packages cost nothing. `-count=1` (and `-shuffle=on`) bypasses the cache, so it belongs to the close-out gate or a suspected stale result.
- The integration lane runs scoped to the store being changed: `go test -race -tags integration ./internal/<store>/...`. The whole lane runs once, at close.
- Lint the package being changed: `golangci-lint run ./internal/<pkg>/...`. The whole module, `golangci-lint fmt --diff` and the coverage measure run once, at close.

## Vitest and Jest

- Vitest: `vitest related --run <changed source files>` runs the tests that cover those files; `vitest run <name filter>` runs the files whose path contains the filter.
- Jest: `jest --findRelatedTests <changed source files>`.
- The whole suite, the production build and coverage run once, at close.

## pytest

- Run the module or test being changed: `uv run pytest <path>::<test>`, and `uv run pytest --lf` to rerun only the last failures.
- The whole suite and coverage run once, at close.

## Xcode and Swift Package Manager

- Build the test bundle once with `xcodebuild build-for-testing …`, then run the class being changed with `xcodebuild test-without-building … -only-testing:<Target>/<Class>`. In a Swift package: `swift test --filter <Class>`.
- The whole scheme's tests and coverage run once, at close.

## Gradle (Android, Kotlin)

- Run the module and class being changed: `./gradlew :<module>:testDebugUnitTest --tests '<package>.<Class>'`.
- Every module's tests, lint and the coverage report run once, at close.
