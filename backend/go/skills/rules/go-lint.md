---
paths:
  - "**/.golangci.yml"
  - "**/.golangci.yaml"
  - "**/go.mod"
---

<!-- be-go rules v1 (2026-12-17): lint and module hygiene. Linters and settings checked against golangci-lint v2.16.0 (2026-12-09), govulncheck v1.11.0, Go 1.27.5. Installed by /be-go:rules; edit the paths above to where this project keeps its lint config and modules, re-run to compare with the plugin's copy. -->

# Go lint and module standards

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise.

Each row below is a rule of another Go rule file that a tool detects, so the build catches it before a review does. A rule no stock linter detects stays in its file and gets no row: constructor wiring, a goroutine's owner, an idempotency key, row ownership in a query.

## Enforced by the build

| House rule | Linter or setting |
|---|---|
| An error is never ignored; wrapped errors are compared with `errors.Is` or `errors.As` (`go.md`, Errors) | `errcheck`, `errorlint`, `nilerr`, `nilnil` |
| `context` is passed on, never stored, never dropped (`go.md`, `context`) | `contextcheck`, `containedctx`, `noctx`, `fatcontext`; `go vet`'s `lostcancel` |
| No package-level mutable state, no `init`, no assignment to a dependency's variable (`go.md`, State, types and values) | `gochecknoglobals`, `gochecknoinits`, `reassign` with the patterns below (it catches `decimal.DivisionPrecision`) |
| A lock is never copied; `WaitGroup.Add` is never called inside the goroutine (`go.md`, Goroutines) | `go vet`'s `copylocks` and `waitgroup` analyzers, named under `govet.enable` |
| Structured logging: constant message, attributes, `*Context` methods (`go.md`, Logs) | `sloglint` |
| A span is ended, and an error span records the error and sets the status | `spancheck` |
| Functions return concrete types (`go.md`, Simplicity) | `ireturn`, with the generated `…ResponseObject` returns excluded |
| An enum switch covers every member | `exhaustive` |
| An outbound response body is closed | `bodyclose` |
| A marshalled struct names its fields | `musttag` |
| A suppression names its linter and carries its reason | `nolintlint` with `require-explanation` and `require-specific` |
| Rows from a pgx v5 query have `Err` checked (`go-persistence.md`) | `rowserrcheck` with `packages: [github.com/jackc/pgx/v5]` |
| Bans: `fmt.Print*` outside `cmd/`, `os.Getenv` and `os.LookupEnv` outside `cmd/` and the config package, `log.Fatal*` and `os.Exit` outside `main`, `http.DefaultClient`, `http.Get`, `Head`, `Post` and `PostForm`, `decimal.NewFromFloat*`, `Decimal.InexactFloat64`, `Float64`, `IntPart` and `Div` outside tests, `time.Sleep` in tests | `forbidigo` with `analyze-types: true` |
| Module boundaries the compiler cannot state; one decimal library; no `log` outside `main`, no `io/ioutil`, `math/rand` v1 or `github.com/pkg/errors` | `depguard` |
| Tests: testify used correctly, `t.Parallel` and `t.Helper` correct, `t.Context` and `t.TempDir` over hand-rolled ones, the external test package with no `export_test.go` | `testifylint`, `tparallel`, `thelper`, `usetesting`, `testpackage` with `skip-regexp: ^$` |
| Correctness and security baseline | `govet`, `staticcheck`, `ineffassign`, `unused` (the `standard` set), `gosec`, `gocritic`, `unparam`, `recvcheck`, `durationcheck`, `copyloopvar` |
| Formatting | `formatters.enable: [gofumpt, goimports]`, run by `golangci-lint fmt`. In v2 a formatter is not a linter |
| The integration lane is linted too | `run.build-tags: [integration]` (and gopls `buildFlags`) |
| Known vulnerabilities; a tidy module; generated code current | `govulncheck ./...`; `go mod tidy -diff`; `go generate ./...` then `git diff --exit-code`, and `sqlc diff` |

A row the project's config does not enforce is *minor*.

Turning a row off to pass a gate is *major* (`engineering:quality-constraints`).

How the rows are wired:

- The config is version 2. A v1 file does not run on golangci-lint v2: `golangci-lint migrate` converts it, and `golangci-lint config verify` checks a config against the schema, so CI runs it.
- `gofumpt` and `goimports` are **formatters**, listed under `formatters:` and run by `golangci-lint fmt` (`fmt --diff` prints what would change); a project adds `goimports.local-prefixes` with its module path. They are not rows of `linters.enable`.
- `forbidigo` with `analyze-types: true` sees through an import alias and matches a method by its type (`decimal.Decimal.Div`), so `pkg` pins the package. Every ban carries a `msg`, and a path-scoped exclusion names the message it lifts, so lifting one ban never lifts another. The `os.Getenv` ban is lifted in `cmd/` and in any `config` folder, `os.Exit` and `log.Fatal` in `cmd/<app>/main.go` and `os.Exit` in a test's `TestMain`, `fmt.Print*` in `cmd/`, the decimal bans in tests, and `time.Sleep` is banned only in tests. A `time.Sleep` that stays inside a `synctest` bubble (a slow fake, or the test body on a `go 1.26` line) carries `//nolint:forbidigo` with its reason (`go-tests.md`).
- `reassign` defaults to `EOF` and `Err.*`; the patterns add the package variables of `shopspring/decimal` that change every caller in the process.
- `ireturn` flags the generated strict server's methods (`CheckAvailability` returns `api.CheckAvailabilityResponseObject`): the contract demands the interface, so the exclusion matches `ResponseObject)`.
- `gochecknoglobals`, `gosec` and `unparam` are off in `_test.go` files: the `-update` flag and the `TestMain` fixture are the sanctioned package variables of a test binary.
- `thelper` accepts `t testing.TB` as the name of a helper's parameter (`thelper.tb.name: false`); it still requires `t.Helper()` first.
- `gosec` reports `G404` on a jitter and `G115` on a range-checked integer conversion; each such line carries `//nolint:gosec // <reason>`, which `nolintlint` requires.
- golangci-lint reports one issue per line by default (`issues.uniq-by-line`), so a line with two violations shows one until it is fixed.
- `sqlclosecheck` is left out: v2.16.0 does not report an unclosed pgx v5 `Rows` (checked), though its description names pgx. `rowserrcheck` does, once it is told the package. `pgx.CollectRows` closes the rows and checks `rows.Err` itself.
- `go vet`'s `copylocks` and `lostcancel` are on by default in golangci-lint's `govet`; `waitgroup` (Go 1.25) is not, so the config enables all three by name.
- A linter is in this table only if the pinned version has it. A `.golangci.yml` that names one the version lacks fails `config verify`.

`.golangci.yml`:

```yaml
version: "2"

run:
  build-tags:
    - integration

linters:
  default: standard
  enable:
    - bodyclose
    - containedctx
    - contextcheck
    - copyloopvar
    - depguard
    - durationcheck
    - errorlint
    - exhaustive
    - fatcontext
    - forbidigo
    - gochecknoglobals
    - gochecknoinits
    - gocritic
    - gosec
    - ireturn
    - musttag
    - nilerr
    - nilnil
    - noctx
    - nolintlint
    - reassign
    - recvcheck
    - rowserrcheck
    - sloglint
    - spancheck
    - testifylint
    - testpackage
    - thelper
    - tparallel
    - unparam
    - usetesting
  settings:
    depguard:
      rules:
        house:
          list-mode: lax
          files:
            - $all
          deny:
            - pkg: io/ioutil
              desc: use io and os
            - pkg: math/rand$
              desc: use math/rand/v2
            - pkg: github.com/pkg/errors
              desc: use the standard errors package
            - pkg: github.com/govalues/decimal
              desc: one decimal library per module
        no-log:
          list-mode: lax
          files:
            - "!**/cmd/**/main.go"
          deny:
            - pkg: log$
              desc: use log/slog
    forbidigo:
      analyze-types: true
      forbid:
        - pattern: ^fmt\.Print(f|ln)?$
          msg: print only in cmd/; use log/slog
        - pattern: ^os\.(Getenv|LookupEnv)$
          msg: read the environment in the config package or in cmd/ only
        - pattern: ^os\.Exit$
          msg: exit only from main
        - pattern: ^log\.Fatal(f|ln)?$
          msg: fatal only from main
        - pattern: ^http\.(DefaultClient|Get|Head|Post|PostForm)$
          msg: build a client with a Timeout
        - pattern: ^decimal\.(NewFromFloat|NewFromFloat32|NewFromFloatWithExponent)$
          pkg: ^github.com/shopspring/decimal$
          msg: build a decimal from a string or an integer
        - pattern: ^decimal\.Decimal\.(InexactFloat64|Float64)$
          pkg: ^github.com/shopspring/decimal$
          msg: a decimal never becomes a float
        - pattern: ^decimal\.Decimal\.IntPart$
          pkg: ^github.com/shopspring/decimal$
          msg: IntPart wraps silently; use money.FromDecimal
        - pattern: ^decimal\.Decimal\.Div$
          pkg: ^github.com/shopspring/decimal$
          msg: Div reads DivisionPrecision; use DivRound or QuoRem
        - pattern: ^time\.Sleep$
          msg: wait on a condition; in a synctest bubble use synctest.Sleep
    govet:
      enable:
        - copylocks
        - lostcancel
        - waitgroup
    nolintlint:
      require-explanation: true
      require-specific: true
    reassign:
      patterns:
        - ^EOF$
        - ^Err.*
        - ^DivisionPrecision$
        - ^ExpMaxIterations$
        - ^MarshalJSONWithoutQuotes$
        - ^MaxDecodeExponent$
        - ^PowPrecisionNegativeExponent$
    rowserrcheck:
      packages:
        - github.com/jackc/pgx/v5
    sloglint:
      no-global: all
      context: all
      static-msg: true
      key-naming-case: snake
      forbidden-keys:
        - time
        - level
        - msg
        - source
    spancheck:
      checks:
        - end
        - record-error
        - set-status
    testpackage:
      skip-regexp: ^$
    thelper:
      tb:
        name: false
    usetesting:
      context-background: true
      context-todo: true
  exclusions:
    rules:
      - path: (^|/)cmd/
        linters:
          - forbidigo
        text: print only in cmd/
      - path: (^|/)(cmd|config)/
        linters:
          - forbidigo
        text: read the environment
      - path: (^|/)cmd/[^/]+/main\.go$
        linters:
          - forbidigo
        text: (exit only|fatal only)
      - path: _test\.go$
        linters:
          - forbidigo
        text: (build a decimal|never becomes a float|IntPart wraps|Div reads|exit only)
      - path-except: _test\.go$
        linters:
          - forbidigo
        text: wait on a condition
      - path: _test\.go$
        linters:
          - gochecknoglobals
          - gosec
          - unparam
      - linters:
          - ireturn
        text: ResponseObject\)

formatters:
  enable:
    - gofumpt
    - goimports
```

## Module hygiene

- The `go` line and the `toolchain` line are never raised as a side effect. `go get` of a dependency that needs a newer Go rewrites the `go` line: diff `go.mod` after every `go get`. A `go` line below 1.26 is flagged, never targeted. *major*
- `go mod tidy -diff` prints nothing (Go 1.23); CI fails on a diff. *major*
- Dev tools are `tool` directives in `go.mod` (`go get -tool …`, run as `go tool <name>`): `oapi-codegen`, `sqlc` and the like. No `tools.go` file and no global install the pipeline assumes. *minor*
- No `replace` directive is committed: a local `replace` hides the version CI resolves. *major*
- `govulncheck ./...` runs in CI and fails the build on a vulnerability the code reaches. *major*
- `go vet ./...` and `go vet -tags integration ./...` are clean, and `golangci-lint fmt --diff` prints nothing. *major*
- A module that publishes nothing keeps `go.sum` committed; a vendored tree, where the project uses one, is regenerated and never edited. *minor*
