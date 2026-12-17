# 020 — Go joins .NET as a backend stack, and `be-python` is frozen — plan (2026-12-17)

**Goal:** Make Go the library's second current backend stack, beside .NET, with a `be-go` plugin written for
Go. Its skills are the ones Go work needs (design, service scaffolding, persistence, unit tests, concurrency,
performance, money, rules, a self-audit, telemetry), not `be-dotnet`'s list translated. After this plan:
- **The current backend stacks are `be-dotnet` and `be-go`.** `be-python` is frozen, on the same terms as
  plan 019's six frozen plugins.
- **Front ends stay `fe-react` only.** `fe-blazor` is already frozen. The three mobile stacks, the desktop
  plugins and the `ai-*` lanes are unchanged.
- **There is no `qa-go`.** Tests that cross a Go service's process boundary (API, end-to-end, contract) are
  written in C#, by the `qa-*-dotnet` agents, against the running Go service. Go unit tests, Go-internal
  tests against a real database, Go benchmarks and Go fuzz tests are `be-go`'s (D3, D11).
- **The kept plugins work with a Go service**: `qa-dotnet` starts and drives one, `devops` builds, images
  and pipes one.

**Status:** Written 2026-12-17 and revised the same day after review (D3–D7 rewritten, D8–D17 added, tasks
renumbered from 7 to 14, D17). B1 has landed: `be-go` is registered (agent, command, `patterns`), `be-python`
is marked frozen, the name check bans `-go`, and the manifest has 27 plugins. B2 has landed: `patterns-apply`
holds the contract-first skeleton (strict server, one error mapper, auth, outbound client, `## Module
boundaries`), compiled and tested in Docker, with its files in a reference (D19). B3 has landed: `persistence`
holds the pgx pool, sqlc, goose, `InTx`, the transaction-local tenant setting, error mapping, bulk and keyset
reads, the outbox and the integration lane; its module (31 integration tests on `postgres:18` through
testcontainers-go) passed, alone and merged into B2's skeleton (D20). B4 has landed: `unit-testing` holds the
house test rules in Go's form (the fence, table tests as the only loop, the seams with `synctest`, the statement
floor and its three commands, CRAP) and its module passed under `-race -shuffle=on` on Go 1.27 and, in part, 1.26
(D21); a maintained Go mutation tool exists (Gremlins). B5 has landed: `concurrency` holds ownership,
`context`, channels, shared state, the clamped and jittered job loop with a lock, and the ordered shutdown;
`performance` holds the benchmark loop, pprof on an internal listener, the flight recorder, the container runtime
and the build; both modules passed under `-race -shuffle=on` on Go 1.27 and, in part, 1.26, the three Postgres
tests passed on `postgres:18`, and the benchmark went from 802 to 1 allocation (D22). B6 has landed: `money` holds
§5's table and thirteen rules, with the `Money` type and its tests (`internal/money`: 100.0% of statements, 26
hand-made mutants each killed, a fuzz target, `-race -shuffle=on`) and the `NUMERIC`/`BIGINT` round trip through
pgx and sqlc on `postgres:18`; three points of §5 differ from what ran (D23). B7 has landed: `rules` and its nine rule files (`go.md` to
`go-tests.md`, each with `paths:`) and the reviewer `conventions-review` are registered; the `.golangci.yml` in
`go-lint.md` passes `golangci-lint config verify` on v2.16.0 and reports 19 `forbidigo` bans in a scratch
module (all but `http.PostForm`, which shares `Post`'s pattern), `rowserrcheck` is in and `sqlclosecheck` out (D24). Run over B2–B6's code it reports 37 findings, which G1
fixes or marks with a reasoned `//nolint`. B8 has landed: `standards-audit` holds a 268-row checklist in fifteen
sections (A–O), one row per rule of the nine rule files, each with a `git grep`, tool or file-to-read lead (all 341 `git`
leads ran without error; D25), and `/be-go:audit` is registered. O1 has landed: `observability-engineer-go`, `opentelemetry`, `structured-logging` and
`/be-go:observability` are registered in `be-go` with the four shared observability skills (27 plugins); the SDK setup,
the slog handler with `trace_id`, the chi route bridge (chi v5.5.0 sets no `Request.Pattern`, so bare `otelhttp` names every
span `GET`, D26) and 24 tests passed in Docker on go1.27.5 under `-race -shuffle=on`; the checklist's N8, N9 and N11 are
corrected. R1 has landed: routing in kept files outside `qa/` names `be-dotnet` and `be-go`, `be-python` only as frozen,
and `plan-format.md` has the Go gate example and the statement-coverage row. R2 has landed: `qa-dotnet` has
`non-dotnet-service.md` (a Testcontainers fixture that starts a service image with its Postgres, migrates by exit code, waits on
readiness and exports `API_BASE_URL`; a `Process.Start` variant; what a black-box suite cannot do and who does it, D27), and the
other R2 rows route the backend agent as `be-dotnet` or `be-go`. R3 has landed: `devops/docker` has a Go template (`golang:1.27-trixie` build, distroless static `:nonroot` runtime, `GOMEMLIMIT`, no `GOMAXPROCS`, the goose one-shot) that built a 9 MB image over the skeleton, ran as uid 65532 and answered `/health/live`, and the three CI skills have a Go job set beside .NET (D28); `aws-deployment` names Go. M1 has landed: `be-go`'s manifest description, `README.md`, `docs/skills-catalog.md` and `CLAUDE.md` describe Go as the second current backend stack (27 plugins, seven frozen, `be-python` among them, 82 command files), and `CONTRIBUTING.md` needed no change (D29). Next: G1. Built but
unverified: no real Go image has been started by the R2 fixture (a fake image stood in), no pipeline block has run on a GitHub, GitLab or Azure runner, no audit has been run on a Go project, the checklist's tool-run leads were not executed, `numeric[]`, `CopyFrom` and `pgx.Batch` with a decimal, the lease-row SQL, the Green Tea and PGO gains, no session has loaded `be-go` or `observability-engineer-go`, `Setup` with export on has reached no real Collector, no project has run `/be-go:rules`, no Auth0 tenant has issued a token to the skeleton, the lint config has run on no real project, `tparallel`, `copyloopvar` and `gocritic` were not provoked,
`PrepareConn`'s rejecting branch and the `40P01` retry have not run, and Gremlins' command is from its
documentation, not run. The Go code the skills show is compiled
and tested in Docker by the task that writes it (§7), but no service has been built from the skills. The first
user of the lane is the agentic-shop .NET-vs-Go rewrite race. Its plans name the agents `be-go` and
`observability-engineer-go`, and they run only after this plan is filed and the user restarts.

**Test design:** none. The plan serves no stories. It adds skill text and manifest entries, and changes one
check script. The checks are the scripts that already exist (`tools/plugin-surface-check.py`,
`tools/skill-lint.py`, `tools/token-audit.py`, `tools/test_skill_lint.py`, `tools/qa-version-check.py`), the
Docker compile of each skill's Go code (§7), and the sweep in §8.

**Documentation task:** none. This is the skills library, and the skill text is the documentation. M1 updates
the catalog, `README.md`, `CONTRIBUTING.md` and `CLAUDE.md` from the changed tree.

**Telemetry smoke:** none. No service is built.

---

## 1. What already exists, and what is missing

| Need | Today | Gap |
|---|---|---|
| A Go backend plugin with an orchestrator agent and Go design guidance | No Go anywhere. `backend/` holds `dotnet`, `java`, `node`, `python`, `rust` and `_shared` | B1 (agent, command, `patterns`, manifest entry) |
| A Go service skeleton: composition root, contract-first handlers, the `501` stubs `qa/_shared/test-first` asserts on, one error mapper, auth, outbound calls, module boundaries | `backend/dotnet/skills/pattern-writer` for .NET; `product/skills/solution-blueprint/references/architecture-style.md:20` cites `be-<stack>:patterns-apply`, "Module boundaries" | B2 |
| Go persistence on Postgres, and the Go-internal real-database tests no C# suite can write | `backend/dotnet/skills/database-code` (EF Core) | B3 |
| Go unit tests that follow the house test rules in Go's own form | `backend/dotnet/skills/unit-testing` (NUnit, NSubstitute, `FakeTimeProvider`) | B4 |
| Goroutine, channel, context and shutdown guidance | Nothing for Go. `backend/rust/skills/async-concurrency` is the precedent of a lane carrying its own concurrency skill | B5 |
| Go benchmarks and profiling. `qa/dotnet/skills/benchmarks` is BenchmarkDotNet and cannot reach Go code | `backend/rust/skills/performance` is the precedent | B5 |
| Money handling in Go, which has no decimal type and whose integers overflow silently | One rule line in `backend/dotnet/skills/rules/dotnet.md:44` (C# has `decimal`) | B6 (the `money` skill), B7 (`go-money.md`) |
| Path-scoped Go rule files a project installs with `/be-go:rules`, a reviewer that reads them, and a self-audit | `backend/dotnet/skills/rules/` (8 rule files + `SKILL.md`), `backend/dotnet/skills/code-review`, `backend/dotnet/skills/standards-audit/`, `backend/dotnet/commands/audit.md` | B7 (rules, reviewer), B8 (audit) |
| Go telemetry: an observability agent, OTel and structured-logging skills | `observability/agents/observability-engineer-dotnet.md`, `observability/opentelemetry-dotnet/`, `observability/structured-logging-dotnet/`, `observability/commands/dotnet/observability.md`; shared `dashboards`, `logs-traces-setup`, `metrics-setup`, `queries` | O1 |
| The name check knows the Go suffix | `tools/plugin-surface-check.py:41` `BANNED_SUFFIXES = ("-java", "-dotnet", "-typescript", "-node", "-python", "-shared")` | B1 adds `"-go"` |
| `be-python` frozen | `.claude-plugin/marketplace.json` `be-python` is current. `CLAUDE.md:16` lists "Python worker" as a stack default. `product/skills/solution-blueprint/SKILL.md:112` offers `be-python` | B1 (manifest marker), R1 (routing), M1 (docs) |
| Kept plugins offer Go for new backend work and name its agents | §6's table: `product`, `data`, `devops`, `desktop` and `ai-development` files that name `be-dotnet`, `be-python` or `observability-engineer-{dotnet,java,node}` | R1 |
| A plan for a Go project can gate on coverage | `product/skills/writing-plans/references/plan-format.md:340-349` has a coverage row per stack and none for Go; `CLAUDE.md:113` names Swift and Rust as the line-floor cases | R1 (plan-format row), M1 (`CLAUDE.md` clause) |
| QA can drive a Go service | `qa/dotnet/skills/api-project-setup/SKILL.md:165-169` already targets `API_BASE_URL`. `qa/dotnet/skills/db-testing/testcontainers/SKILL.md` and `time-and-concurrency-testing/SKILL.md:22-24` reach the service through `WebApplicationFactory`; `qa/dotnet/agents/qa-api-dotnet.md:37,45` name `be-dotnet` as the product-code peer | R2 |
| DevOps can build, image and pipe a Go service | `devops/docker/SKILL.md:21` "Stack templates" and "Per-stack build/test jobs" in `devops/github-actions/SKILL.md:62`, `devops/gitlab-ci/SKILL.md:45`, `devops/azure-pipelines/SKILL.md:76` hold .NET, Java and Node only | R3 |
| The library's docs describe Go and the new frozen plugin | `CLAUDE.md` "Stack defaults", "Version policy", "Test code rules", "Backend code rules", "Repository map"; `README.md` "Frozen lanes"; `docs/skills-catalog.md` | M1 |

## 2. The target lineup

| Plugin | State after 020 | Folder |
|---|---|---|
| `be-dotnet` | current | `backend/dotnet/` |
| **`be-go`** | **new, current** | `backend/go/` + `observability/{opentelemetry,structured-logging}-go/` + `observability/agents/observability-engineer-go.md` |
| `be-python` | **frozen** (2026-12-17) | unchanged |
| `qa-dotnet` | current, the QA stack for every backend, Go included (R2) | `qa/` |
| `fe-react` | current, the only front end | `frontend/react/` |
| `devops` | current, gains Go build and image content (R3) | `devops/` |
| `be-java`, `be-node`, `be-rust`, `qa-java`, `qa-typescript`, `fe-blazor` | frozen (019), unchanged | unchanged |
| Every other plugin | unchanged, except routing text (R1) | — |

The marketplace goes from 26 plugins to 27, seven of them frozen.

## 3. What `be-go` holds

The registration is `be-dotnet`'s (one manifest entry, the shared skills registered again, three commands,
two agents). The skill set is Go's (D8).

| Kind | Path | `name:` | Holds | Task |
|---|---|---|---|---|
| Agent | `backend/go/agents/be-go.md` | `be-go` | order of work and boundaries | B1 |
| Agent | `observability/agents/observability-engineer-go.md` | `observability-engineer-go` | the telemetry base | O1 |
| Command | `backend/go/commands/be-go.md` | `/be-go` | — | B1 |
| Command | `backend/go/commands/audit.md` | `/be-go:audit` | — | B8 |
| Command | `observability/commands/go/observability.md` | `/be-go:observability` | — | O1 |
| Skill | `backend/go/skills/pattern-guide` | `patterns` | §4.1 | B1 |
| Skill | `backend/go/skills/pattern-writer` | `patterns-apply` | §4.2 | B2 |
| Skill | `backend/go/skills/database-code` | `persistence` | §4.3 | B3 |
| Skill | `backend/go/skills/unit-testing` + `references/{coverage-measure,seam-examples,risk-hotspots}.md` | `unit-testing` | §4.4 | B4 |
| Skill | `backend/go/skills/concurrency` | `concurrency` | §4.5 | B5 |
| Skill | `backend/go/skills/performance` | `performance` | §4.6 | B5 |
| Skill | `backend/go/skills/money` + `references/{money-type,decimal-postgres}.md` | `money` | §5 | B6 |
| Skill | `backend/go/skills/rules` + 9 rule files | `rules` | below | B7 |
| Skill | `backend/go/skills/code-review` | `conventions-review` | reads the rule files, as `be-dotnet`'s does | B7 |
| Skill | `backend/go/skills/standards-audit` + `references/conformance-checklist.md` | `standards-audit` | one row per rule | B8 |
| Skill | `observability/opentelemetry-go`, `observability/structured-logging-go` | `opentelemetry`, `structured-logging` | §4.7 | O1 |
| Skill (shared, registered again as `be-dotnet` does) | `backend/_shared/pattern-guide`, `backend/_shared/code-review`, `observability/{logs-traces-setup,metrics-setup,queries,dashboards}` | unchanged | — | B1 (backend), O1 (observability) |

- **The `name:` values are `be-dotnet`'s and `be-rust`'s**, because kept files cite them across stacks
  (`be-<stack>:patterns-apply`, `be-dotnet:standards-audit`) and check 4 of `tools/plugin-surface-check.py`
  bans a `-go` suffix the namespace already says.
- **Every skill except `rules` sets `disable-model-invocation: true`** (check 7: only a front door is listed
  to the model).

**The rule files** (`backend/go/skills/rules/`), each with `paths:` frontmatter:

| File | Default `paths:` | Holds |
|---|---|---|
| `go.md` | `"**/*.go"` (D12) | The core rules: errors, `context`, nil and zero values, interfaces, package-level state, goroutine ownership, the one money line, layering, comments |
| `go-lint.md` | `"**/.golangci.yml"`, `"**/.golangci.yaml"`, `"**/go.mod"` | The "Enforced by the build" table (§4.8) and the `.golangci.yml` a project copies; module hygiene (`go` line never raised, `go mod tidy -diff` clean, `tool` directives, no committed `replace`, `govulncheck`) |
| `go-api.md` | `"**/*handler*.go"`, `"**/httpapi/**/*.go"`, `"**/*middleware*.go"` | Handlers are transport only, input parsed at the boundary, RFC 9457 from one mapper, honest status codes, deny by default, row ownership in the query, paging limits, idempotent retried writes, `http.Server` timeouts, `http.MaxBytesReader`, health endpoints |
| `go-config.md` | `"**/config/**/*.go"`, `"**/*config*.go"`, `"**/.env.example"` | `caarlos0/env` v11: a required secret has `required,notEmpty` and no `envDefault` (a default masks both), read once in `main`, validated for shape at start, limits clamped |
| `go-contracts.md` | `"**/api/**/*.yaml"`, `"**/*.gen.go"`, `"**/oapi-codegen*.yaml"` | Contract evolution in three releases, generated files never hand-edited, a freshness check, enums as strings, a nil slice never serialised as `null` where the contract says array, money on the wire (§5) |
| `go-jobs.md` | `"**/*worker*.go"`, `"**/*job*.go"`, `"**/jobs/**/*.go"` | One owner per loop, the stopping context honoured, a failed run never stops the loop, once per cluster through a lease, idempotent items, bounded retries, clamped intervals |
| `go-persistence.md` | `"**/sqlc.yaml"`, `"**/queries/**/*.sql"`, `"**/migrations/**/*.sql"`, `"**/*store*.go"`, `"**/*.sql.go"` | pgx v5, sqlc, goose, transactions through one helper, transaction-local session settings, errors mapped at the store, no ORM |
| `go-money.md` | `"**/money/**/*.go"`, `"**/*money*.go"` (step 5 of the rules skill adds where this project computes amounts) | §5 as rules |
| `go-tests.md` | `"**/*_test.go"` | D9, D10, D3 and D5 as rules |

**The house stack (D4).** Versions were read on 2026-12-17 from `proxy.golang.org/<module>/@latest`,
`go.dev/doc/devel/release` and each project's releases page. Every task re-reads the ones it writes down
(`engineering/source-grounding`) and cites the page.

| Concern | Choice | Latest read | Needs Go |
|---|---|---|---|
| Language | Go 1.27 primary / 1.26 supported (D6) | 1.27.5, 1.26.12 (2026-12-08) | — |
| HTTP | `net/http` + `github.com/go-chi/chi/v5` | v5.5.0 (2026-10-14) | 1.24 |
| Contract | `github.com/oapi-codegen/oapi-codegen/v2`: `models` + `chi-server` + `strict-server` (D14), run as `go tool oapi-codegen` | v2.9.0 (2026-11-21), runtime ≥ v1.9.1 | 1.26 |
| Database | `github.com/jackc/pgx/v5` (`pgxpool`) + `sqlc` | pgx v5.13.0 (2026-11-11), sqlc v1.31.1 (2026-04-22) | 1.25 |
| Migrations | `github.com/pressly/goose/v3`, SQL files, run by an operator verb or a one-shot container, never at app start | v3.30.2 (2026-11-25) | 1.26 |
| Config | `github.com/caarlos0/env/v11` | v11.4.2 (2026-11-02) | two latest |
| Validation | Constructors of domain types that return an error, joined with `errors.Join`. No struct-tag validator | standard library | — |
| Dependency injection | None: plain constructors wired in `cmd/<app>/main.go`. No `wire`, `fx` or `dig` | — | — |
| Logging | `log/slog`, JSON to stdout, through one house handler that adds `trace_id` and `span_id` (D15) | standard library | 1.21 |
| Telemetry | `go.opentelemetry.io/otel` SDK and OTLP exporters, `otelhttp`, `github.com/exaring/otelpgx`, runtime metrics | otel v1.48.0 (2026-12-03), otelhttp v0.73.0, otelpgx v0.14.0 | 1.26 |
| Auth | `github.com/auth0/go-jwt-middleware/v3` for inbound tokens (what Auth0's Go quickstart uses), `golang.org/x/oauth2/clientcredentials` for service-to-service (D7) | v3.4.1 (2026-12-08) | — |
| Money | A `Money` type the project owns (`int64` minor units + currency) and `github.com/shopspring/decimal` for rates, prices and quantities (D13) | shopspring v1.6.0 (2026-10-18), `golang.org/x/text` v0.45.0 | — |
| Tests | `testing`, `github.com/stretchr/testify`, `testing/synctest`, `pgregory.net/rapid`, `go test -fuzz`, hand-written fakes, `github.com/testcontainers/testcontainers-go` (integration tag only, D3) | testify v1.12.1, rapid v1.3.0, testcontainers-go v0.45.0 | synctest 1.25 |
| Lint and format | `golangci-lint` v2 (linters and the separate `formatters:` section), `govulncheck`, `go mod tidy -diff` | v2.16.0 (2026-12-09) | — |
| Ids | The standard library's `uuid` package (`uuid.NewV7`) on a `go 1.27` line; `github.com/google/uuid` on a `go 1.26` line | `uuid` is new in 1.27 | 1.27 |
| Dev tools | The `tool` directive in `go.mod` (`go get -tool`, `go tool <name>`), not `tools.go` and not global installs | Go 1.24 | 1.24 |

Dropped from the first draft: `go.uber.org/mock` (no release since 2025-08; hand-written fakes over the
consumer's small interface are the Go default), the `otelslog` bridge as the log path (D15), `google/uuid`
for new work (the standard library has `uuid` now), sqlc's `emit_interface` (D16).

**The house layout (D12).** From `go.dev/doc/modules/layout`, which never mentions `pkg/`:

```
cmd/<app>/main.go              the composition root: the only file that reads the environment and wires constructors
internal/<module>/             one package per module: its types, service, handlers and store, flat until size earns a subpackage
internal/<module>/internal/…   what other modules may not import: the compiler refuses it
api/                           the OpenAPI document and the oapi-codegen config
migrations/                    goose SQL files, zero-padded so sqlc reads them in order
```

No `pkg/`, and no package named `http`, `util`, `common`, `helpers` or `models`.

**Not verified at plan time.** The named task settles each one from the primary page or by running it, and
records the answer in As built. None is written into a skill as fact before that:

| Claim | Settled by |
|---|---|
| How a strict-server handler's returned error reaches one mapper (`StrictHTTPServerOptions`), and the smallest stub that answers `501 application/problem+json` | B2 |
| Whether `encoding/json/v2` is importable without `GOEXPERIMENT` on Go 1.27 (v1's API already runs on the v2 engine there, and rejects duplicate names and invalid UTF-8) | B2 |
| The retry library for outbound calls (`cenkalti/backoff/v5` v5.0.3 or `failsafe-go` v0.9.8), or a hand-written bounded loop | B2 |
| How `statement_timeout` is set on a pgx pool (`RuntimeParams`, or `SET` in `AfterConnect`) | B3 |
| A maintained Go mutation-testing tool (D11) | B4 |
| That pgx v5 reads `NUMERIC` into `decimal.Decimal` through its `Scan` and `Value` methods, with no codec module, and the Go type sqlc generates for `SUM(bigint)` | B6, by running it against Postgres in Docker |
| `big.Int.Divide` and its rounding modes on Go 1.27 | B6 |
| Whether `sqlclosecheck` and `rowserrcheck` see pgx v5 rows (their docs name `database/sql` only) | B7; left out of the table unless confirmed |
| The `forbidigo` method pattern for `decimal.Decimal.InexactFloat64`, and `golangci-lint fmt --diff` | B7, by running the linter image |
| Whether chi v5.5 sets `Request.Pattern`, and so what `otelhttp` names a span | O1 |

## 4. What the Go skills teach

Each list is the content its skill must hold. Where a `.NET` skill has a section with no Go counterpart, it is
left out, not translated: no MediatR, no Specification, no DI lifetimes, no Repository over the data access,
no `Options<T>`, no architecture-test library.

### 4.1 `patterns` (B1): the design decisions

- **Interfaces.** Declared by the package that consumes them, one to three methods, and introduced for the
  second implementation or for a fake at a process boundary. Functions return concrete types. A `func` type
  replaces a single-method interface that carries no state.
- **The GoF names, in Go.** Strategy is a `func` value or a map keyed by the discriminator. Decorator is a
  `func(http.Handler) http.Handler` or a wrapper struct over the consumer's interface. Factory is a `New…`
  constructor returning `(T, error)`. Options is a config struct; functional options only for a constructor
  with three or more optional settings. Builder is for test data only. Each carries its earn-it criterion.
- **Not used:** a DI container, a mediator, a generic repository, a base struct for reuse. sqlc's `*Queries`
  is the data access; a store type wraps it only to map errors and own transactions.
- **Errors are values.** A sentinel (`var ErrNotFound = errors.New(…)`) for a condition callers branch on, a
  typed error where the caller needs fields. Wrap with `%w` and say what was being attempted. Test with
  `errors.Is` and `errors.As` (`errors.AsType` from 1.26), never `==` on a wrapped error and never the
  message. Handle an error or return it, never both: it is logged once, where it is handled. `panic` only for
  a programmer error at start-up; one `recover` at the HTTP edge and at the top of each goroutine the service
  owns.
- **Zero values, and "unknown is not zero".** A missing JSON field decodes to zero silently. So an optional
  value is a pointer (or `omitzero`, 1.24+), a required one is validated, and an enum's zero value is
  invalid (`iota + 1`) with `exhaustive` on every switch and an explicit error default.
- **Domain types.** Defined types for ids, money and quantities (`type OrderID string`), built through
  `New…` or `Parse…` that return an error. Parse at the edge; the domain takes valid values.
- **Embedding** only for a real is-a of behaviour. Never a mutex or a type whose methods must not become
  exported API.
- **Generics** when the same body is written for a second type. Generic methods exist from 1.27; interface
  methods can never be generic, so a generic repository interface does not carry over.
- **Receivers:** all pointer or all value per type; a type holding a mutex is never copied.
- **Packages:** short lower-case names, no stutter, dependencies point inwards, an import cycle is design
  feedback, `internal/` is the boundary (§3 layout).
- **Language pitfalls, as a table:** a write to a nil map; a typed nil in an interface is not `nil`; slice
  aliasing after `append` and returning an internal slice (`slices.Clone`); map iteration order; `:=`
  shadowing `err`; `defer` in a loop; `time.Time` compared with `==` (use `Equal`); integer overflow wraps
  silently and a conversion truncates; the loop variable before `go 1.22`; a nil slice marshals as `null`;
  `encoding/json` matches field names case-insensitively and ignores unknown fields.
- **Version table:** each feature the skills use, and the `go` line that has it (per-iteration loop variables
  and `ServeMux` patterns 1.22, range-over-func and `go mod tidy -diff` 1.23, `tool` directives, `t.Context`,
  `b.Loop`, `omitzero`, `os.Root` 1.24, `testing/synctest`, `sync.WaitGroup.Go`, `http.CrossOriginProtection`,
  cgroup-aware `GOMAXPROCS` 1.25, `errors.AsType`, `slog.NewMultiHandler` 1.26, `uuid`, generic methods,
  `httptest.NewTestServer`, `synctest.Sleep`, the `goroutineleak` profile 1.27).

### 4.2 `patterns-apply` (B2): the service skeleton

- **`cmd/<app>/main.go`** calls `run(ctx, getenv, stdout) error`, so start-up is testable. Order: config,
  logger, telemetry, pool, stores, services, router, server. `signal.NotifyContext` cancels; shutdown runs in
  reverse order on a fresh timeout context, never the cancelled one.
- **Contract first (D14).** oapi-codegen generates the types and the `StrictServerInterface` from
  `api/openapi.yaml`. Handlers implement it, so a handler that drifts from the contract does not compile. The
  stub every `Q` task tests against: each method returns `ErrNotImplemented`, and the error mapper answers
  `501 application/problem+json` with the `not-implemented` slug (`qa/_shared/test-first/SKILL.md:53`).
- **One error mapper.** Domain errors map to RFC 9457 problems with a stable code and the trace id, from a
  hand-written struct (Go has no de-facto library). An unmapped error is a `500` with no detail.
- **Input.** `http.MaxBytesReader` on every body. The request type converts to domain types through their
  constructors; the errors are joined into one problem. Whether unknown fields are refused is stated per
  contract.
- **`http.Server`** with `ReadHeaderTimeout`, `ReadTimeout`, `WriteTimeout` and `IdleTimeout` set. chi
  middleware order: recover, trace, log, auth, limits.
- **Auth (D7).** `go-jwt-middleware` v3's validator: issuer, audience, an RS256 allow-list, cached JWKS.
  Deny by default on the route group; permission names are constants. Outbound service-to-service tokens
  through `clientcredentials.Config`, whose client caches and refreshes.
- **Outbound HTTP.** One `*http.Client` per dependency, built in `main` with a `Timeout` and
  `otelhttp.NewTransport`. Never `http.DefaultClient` or `http.Get`: they have no timeout. A context on every
  request, the body always closed. Retries only on idempotent calls, bounded, with backoff and jitter.
- **Module boundaries** (the section name `architecture-style.md` cites). A module's public surface is what
  its package exports. Its internals sit under `internal/<module>/internal/`, which the compiler refuses to
  any other module. `depguard` states what the compiler cannot (the domain package imports no pgx, chi or
  OTel SDK). There is no architecture test to write.
- **Seams:** `now time.Time` and new ids are parameters of the logic that needs them.
- **Health:** liveness checks the process only; readiness checks the pool.

### 4.3 `persistence` (B3)

- **The pool.** One `pgxpool.Pool`, built in `main` from `pgxpool.ParseConfig`, closed on shutdown.
  `AfterConnect` registers types, `PrepareConn` checks a connection out (`BeforeAcquire` is deprecated), the
  `otelpgx` tracer goes on `ConnConfig.Tracer`. Every query takes the request's context.
- **sqlc.** `sqlc.yaml` version 2, `sql_package: pgx/v5`, the goose migrations directory as the schema (sqlc
  reads `-- +goose Up` and ignores `Down`), one output package per module,
  `emit_pointers_for_null_types: true` so `pgtype` stays out of the domain. No `emit_interface`: the consumer
  declares the two or three methods it calls (D16). `sqlc diff` proves the generated code is current, and it
  is never edited.
- **Errors are mapped at the store.** `pgx.ErrNoRows` becomes the module's `ErrNotFound`. A
  `*pgconn.PgError` is read with `errors.As` by `Code` and `ConstraintName` (`23505` on a named constraint is
  a conflict). Nothing above the store imports pgx.
- **Transactions.** `pgx.BeginTxFunc` already commits on nil and rolls back on an error; the module wraps it
  once as `InTx(ctx, func(q *Queries) error)`. Never around an outbound call. A cancelled context does not
  roll back by itself. A retry on `40001` or `40P01` only when the function has no effect outside the
  database.
- **Per-request session settings (D16).** A tenant or user id for row-level security is set inside the
  transaction with `select set_config('app.tenant_id', $1, true)`: transaction-local, and Postgres resets it
  at commit or rollback. Never a session-level `SET` on acquire with a reset on release: one missed reset
  hands a tenant's setting to the next request, and it breaks under transaction pooling.
- **Writes:** optimistic concurrency with a version column and `:execrows` (zero rows is a conflict error);
  `CopyFrom` and `UNNEST` for bulk; `pgx.Batch` against N+1. **Reads:** keyset pagination ending in a unique
  key; `pgx.CollectRows` and `pgx.RowToStructByName` for a hand-written query, so no `rows.Close` or
  `rows.Err` is forgotten.
- **Migrations.** goose SQL files, forward-only in production, expand then contract. `goose.NewProvider` over
  an `embed.FS`, run by an operator verb (`<app> migrate`) or the goose image as a one-shot container.
- **Money columns** are the `money` skill's (§5). **The outbox**: the event row is inserted in the same
  transaction; the relay is a job (`concurrency`).
- **The integration lane (D3).** `//go:build integration` in `*_integration_test.go`, on the
  testcontainers-go postgres module (`WithSQLDriver("pgx")`, a database that is not `postgres`, `Snapshot` and
  `Restore` between tests, `testcontainers.CleanupContainer`), one container per package in `TestMain`. What
  belongs there: the transaction helper, the session setting, each query with logic in it, the constraint
  mapping, the version conflict.

### 4.4 `unit-testing` (B4)

- **Stack and why.** `testing` and testify (`require` stops the test, `assert` continues). testify is the
  choice because the house rule "a test body is linear" rules out the standard library's
  `if got != want { t.Errorf(…) }` form.
- **The selection matrix:** what deserves a unit test, with a money row.
- **Layout and names.** `foo_test.go` beside the code, in `package foo_test`: the test goes through the
  exported API, which is Go's form of "no `InternalsVisibleTo`", and there is no `export_test.go`.
  `Test<Unit>_<Behaviour>`; a subtest's name is a sentence. Test support lives in a `<module>test` package
  named for its role (builders, fakes), never `testutil` or `helpers`.
- **Table tests (D10).** `for _, tc := range cases { t.Run(tc.name, func(t *testing.T) { … }) }` is Go's
  parameterized test, and the only loop in a test. The function inside is linear: no `if`, and no
  `wantErr bool` column that branches it. Success cases and failure cases are separate tests. An error is
  asserted with `require.ErrorIs` or `require.ErrorAs`, never by its message.
- **The fence (D9).**
- **The seams.** Time: logic that decides takes `now time.Time`; code that waits (a timer, a ticker, a
  timeout, a retry) is tested in a `synctest.Test` bubble, whose clock starts at 2000-01-01 UTC and moves only
  when every goroutine is durably blocked. A mutex, network I/O and a syscall do not count as blocked.
  `synctest` needs `go 1.25`; `synctest.Sleep` and `httptest.NewTestServer` need 1.27; an older `go` line
  injects a `func() time.Time`. Ids and randomness are parameters or a seeded source. Outbound HTTP is a
  `httptest` server or a `RoundTripper` func. The store is a hand-written fake of the consumer's interface.
- **Handlers:** `httptest.NewRecorder` through the real router with fake services; assert the status, the
  problem code and the fields the test is about.
- **Teardown** is `t.Cleanup`. `t.Context()`, `t.TempDir()`, `t.Setenv` (never with `t.Parallel`).
- **Independence, proved by the runner:** `go test -race -shuffle=on -count=1`. `goleak.VerifyTestMain` in a
  package that starts goroutines.
- **Beyond examples:** golden files in `testdata/` behind an `-update` flag; `rapid` for a property;
  `go test -fuzz` for a parser, with its corpus committed.
- **Equality traps:** `assert.Equal` compares representation, so `time.Time` and `decimal.Decimal` use their
  own `Equal`.
- **`## Coverage floor`** (D5), with `references/coverage-measure.md`.
- **Test quality:** the mutation tool, or the statement that Go has none maintained (D11).

### 4.5 `concurrency` (B5)

- **Every goroutine has an owner** that waits for it and can stop it: `errgroup.WithContext` with `SetLimit`,
  or `sync.WaitGroup.Go` (1.25). Never a bare `go f()` in a handler. A `recover` at the top of each one.
- **`context`.** The first parameter, never stored in a struct. `context.WithTimeout` around each outbound
  call, its `cancel` always called. `context.WithoutCancel` for work that must outlive the request and has
  another owner. Values carry request-scoped ids only.
- **Channels.** The sender closes. Unbuffered by default; a buffer size is a stated capacity decision. Every
  send and receive that can block sits in a `select` with `ctx.Done()`. A worker pool is an `errgroup` with a
  limit, not a hand-rolled one.
- **Shared state.** A `sync.Mutex` beside the fields it guards, held briefly and never across I/O; typed
  `sync/atomic` values; `sync.OnceValue`. A data race is a blocker, and `go test -race` is the gate.
- **Timers:** a `Ticker` is stopped; a polling loop has jitter and a clamped interval.
- **Graceful shutdown, in order:** stop accepting, `server.Shutdown` on a fresh timeout context, stop the
  workers, flush telemetry, close the pool.
- **Background jobs:** one loop owner, the failure of one run never ends the loop, once per cluster through a
  Postgres advisory lock or a lease row, items idempotent, the outbox relay as the worked example.
- **Finding the defect:** the race detector, a goroutine dump, the `goroutineleak` profile (1.27), `go vet`'s
  `copylocks` and `waitgroup` analyzers.
- **Testing it:** `synctest` (§4.4).

### 4.6 `performance` (B5)

- **The loop:** measure, profile, change one thing, measure again. The exit is a before and after number.
- **Benchmarks:** `testing.B` with `b.Loop()` (1.24+), `-benchmem`, `-count`, compared with `benchstat`.
- **Profiles:** CPU, heap, allocations, mutex, block and goroutine through `pprof`; `net/http/pprof` only on
  an internal listener, never the public one; `go tool trace` and the flight recorder for latency.
- **Fixes, in the order they usually matter:** the query and the N+1 first, then allocations (preallocate,
  `strings.Builder`, no reflection on a hot path), then pool and limit sizes.
- **The runtime in a container:** `GOMAXPROCS` follows the cgroup CPU limit from 1.25; `GOMEMLIMIT` is set
  from the memory limit; the Green Tea collector is the default from 1.26.
- **The build:** `-trimpath`, version through `-ldflags`, profile-guided optimisation from `default.pgo`.

### 4.7 Telemetry (O1)

- **The SDK** is set up once in `main` from the OTLP environment variables, exports only when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, and is shut down on a fresh timeout context. Traces, metrics and logs
  are all stable in Go (v1.47+). The contrib modules are `v0.x` and each has its own version number, so they
  are pinned from one contrib release, not by one number.
- **`otelhttp`** around the router and as the `Transport` of every outbound client. A span name and
  `http.route` are the route pattern, never the raw path.
- **`otelpgx`** as the pool's tracer, with `RecordStats` for the pool metrics. Runtime metrics on.
- **One tracer and one meter per module**, named `<app>.<module>`. Attribute values are bounded; a per-record
  id is a span attribute and never a metric attribute; an error span records the error and sets the status.
- **Money in telemetry (§5):** `int64` minor units plus the currency on a span; an `Int64Counter` of minor
  units per currency for a total; never a float, never a metric attribute.
- **Logging (D15).** `slog.NewJSONHandler(os.Stdout)` wrapped by one small handler that adds `trace_id` and
  `span_id` from `trace.SpanContextFromContext(ctx)`. So every call is a `*Context` method (`InfoContext`),
  with a constant message and typed attributes. `slog.LogValuer` redacts a type once. Never a secret or a
  request body.
- **Unit tests** read spans from `tracetest.NewSpanRecorder` and metrics from `sdkmetric.NewManualReader`
  with `metricdatatest`.

### 4.8 The lint table (B7)

Each row is a house rule and the tool that catches it, so the table is derived from the rule files and never
from a list of popular linters. All of these exist in golangci-lint v2.16.0:

| House rule | Linter or setting |
|---|---|
| An error is never ignored; wrapped errors are compared with `errors.Is` / `errors.As` | `errcheck`, `errorlint`, `nilerr`, `nilnil` |
| `context` is passed on, never stored, never dropped | `contextcheck`, `containedctx`, `noctx`, `fatcontext` |
| No package-level mutable state, no `init` | `gochecknoglobals`, `gochecknoinits`, `reassign` (also catches an assignment to `decimal.DivisionPrecision`) |
| Structured logging: constant message, attributes, `*Context` methods | `sloglint` |
| A span is ended, and an error span records the error | `spancheck` |
| Functions return concrete types | `ireturn` |
| An enum switch covers every member | `exhaustive` |
| An outbound response body is closed | `bodyclose` |
| A marshalled struct names its fields | `musttag` |
| A suppression carries its reason | `nolintlint` with `require-explanation` and `require-specific` |
| Bans: `fmt.Print*` outside `cmd/`, `os.Getenv` and `os.LookupEnv` outside the config package, `log.Fatal*` and `os.Exit` outside `main`, `http.DefaultClient`, `http.Get`, `decimal.NewFromFloat*`, `Decimal.InexactFloat64`, `Decimal.Div`, `time.Sleep` in tests | `forbidigo` with `analyze-types: true` |
| Module boundaries the compiler cannot state; one decimal library; no `log`, `io/ioutil`, `math/rand` v1 or `github.com/pkg/errors` | `depguard` |
| Tests: testify used correctly, `t.Parallel` and `t.Helper` correct, `t.Context` and `t.TempDir` over hand-rolled ones, the external test package | `testifylint`, `tparallel`, `thelper`, `usetesting`, `testpackage` |
| Correctness and security baseline | `govet`, `staticcheck`, `gosec`, `gocritic`, `unparam`, `recvcheck`, `durationcheck`, `copyloopvar` |
| Formatting | `formatters.enable: [gofumpt, goimports]`, run by `golangci-lint fmt`. In v2 a formatter is not a linter |
| The integration lane is linted too | `run.build-tags: [integration]` (and gopls `buildFlags`) |
| Known vulnerabilities; a tidy module | `govulncheck ./...`; `go mod tidy -diff` |

## 5. Money in Go

Go has no decimal type and no accepted proposal for one (golang/go#19787 is open). Its signed integers wrap
on overflow without a panic, integer division truncates toward zero, and `encoding/json` turns a number into
`float64` wherever the target is `any`. C# hides all three behind `decimal`. So the plugin carries a `money`
skill, a `go-money.md` rule file, and rows in `go.md`, `go-persistence.md`, `go-contracts.md`, `go-tests.md`,
the lint table and the audit checklist.

**The representation (D13):**

| What | Go | Postgres | JSON |
|---|---|---|---|
| An amount of money | `Money`: `int64` minor units plus a `Currency`, a small type the project owns in `internal/money`, fields unexported, built by `money.New(minor, cur)` or `money.Parse("19.99", cur)` | `BIGINT` minor units beside a `CHAR(3)` currency column with a `CHECK` | `{"amountMinor": 1999, "currency": "EUR"}`, the shape `be-dotnet`'s `TotalMinor` already uses |
| A rate, a percentage, an FX rate, a unit price finer than a minor unit, a fractional quantity | `decimal.Decimal` (`shopspring/decimal`) | `NUMERIC(p,s)` with both numbers stated | a string (`"0.0125"`), never a JSON number |
| Never | `float32`, `float64`, `big.Float` | `money`, `real`, `double precision` | a number decoded into `any` |

Where a contract and a schema already exist, they decide; the skill covers both shapes.

**What the skill teaches, each rule with its trap:**

1. **No float touches money**, not as an intermediate and not in a test. `int64(19.99 * 100)` is `1998`.
2. **The currency carries the scale.** `currency.Standard.Rounding(unit)` from `golang.org/x/text/currency`
   returns the scale and the increment (JPY 0, EUR 2, KWD 3; `currency.Cash` for cash rounding). Never a
   hard-coded `100`. Arithmetic on two currencies returns an error.
3. **Arithmetic is checked.** `Add`, `Sub` and `MulInt` return `(Money, error)`, because Go wraps silently
   and the standard library has no checked operation. A wide intermediate goes through `math/bits.Mul64` or
   `math/big`.
4. **Every division names its rounding.** `-5 / 3` is `-1` and `-5 % 3` is `-2`, so a refund rounds
   differently from a charge unless the mode is explicit.
5. **Rounded once, in one named function per business rule**, with the mode in its signature. In
   `shopspring/decimal`, `Round` is half away from zero and `RoundBank` is half to even; `RoundHalfUp` does
   not exist. Never rounded again downstream, and never in SQL and in Go for the same figure (Postgres
   `round(numeric)` is half away from zero).
6. **A split sums to the whole.** `Allocate(ratios ...int)` and `Split(n)` hand the leftover minor units out
   one at a time.
7. **A rate is applied in decimal, then rounded once** to the currency's scale. `Money` to `Decimal` is
   exact; `Decimal` to `Money` always names a rounding mode.
8. **`shopspring/decimal`, used safely.** Built from a string or an integer (`NewFromString`, `NewFromInt`,
   `New`). `NewFromFloat*` and `InexactFloat64` are banned by lint. `Div` reads the mutable package global
   `DivisionPrecision` (16), so division is `DivRound(d, places)` or `QuoRem`, and a zero divisor is checked
   first because it panics. The package globals (`DivisionPrecision`, `MarshalJSONWithoutQuotes` and the
   rest) are never assigned. Compared with `Equal` or `Cmp`, never `==`, `reflect.DeepEqual` or
   `assert.Equal`: `1.0` and `1.00` are equal and not identical. `RequireFromString` panics, so it is for
   tests and package-level constants only.
9. **The zero value is invalid, and unknown is not zero.** `Money{}` has no currency. An optional amount is a
   `*Money`; a required one missing from the request fails the decode and never becomes `0`.
10. **JSON and the contract.** Typed fields only; `Money` and `Currency` implement their marshalling once. In
    OpenAPI an amount is `type: integer, format: int64`, and a decimal is `type: string` with a `pattern` and
    `x-go-type: decimal.Decimal`. oapi-codegen maps a bare `type: number` to `float32`: a `number` money
    field in a contract is a blocker, raised with the contract's owner.
11. **Postgres.** `SUM(bigint)` returns `numeric`, and `SUM` over no rows is `NULL`, so a total is
    `COALESCE(SUM(amount_minor), 0)::bigint`. sqlc generates `pgtype.Numeric` for every `numeric` column, so
    `sqlc.yaml` carries two overrides (nullable and not) to `decimal.NullDecimal` and `decimal.Decimal`. pgx
    will read `numeric` into a `float64` if the target asks, so no scan target is a float.
    `jackc/pgx-shopspring-decimal` has no release since 2022 and its codec accepts floats; it is not used.
12. **Tests.** Every calculation is table-tested against the literal figures of the test case's worked
    example: one row per tier, branch, boundary and sign, never a second copy of the formula. A `rapid`
    property for "any split sums to the whole" and for parse and format round-trips; a fuzz target on
    `Parse`. The floor is 90% of statements.
13. **Telemetry** as §4.7. **Idempotency:** a write that moves money carries an idempotency key
    (`go-api.md`, `go-jobs.md`).

## 6. Other plugins: routing, QA and DevOps

The rule is 019's: a kept file that hands work to a peer names the peer by its role, then the default. With
Go current, a backend list names both current stacks.

**R1: routing text.**

| File | Today | After R1 |
|---|---|---|
| `product/skills/solution-blueprint/SKILL.md:112` | Backend: `be-dotnet` · `be-python` (the isolated upload-processing worker only) | Backend: `be-dotnet` · `be-go` |
| `product/skills/solution-blueprint/SKILL.md:118` | Observability: `observability-engineer-dotnet` · `-java` · `-node` · `-rust` | adds `observability-engineer-go`; the frozen three move to the frozen-lane line |
| `product/skills/solution-blueprint/SKILL.md:125` | the frozen-lane line | adds `be-python` |
| `product/skills/writing-plans/SKILL.md:137`, `references/plan-format.md:138` | agent list `be-dotnet`, `be-python`, … | `be-dotnet`, `be-go`, … with `be-python` among the frozen lanes "on a project that still uses one" |
| `product/skills/writing-plans/references/plan-format.md:300-303` and `:340-349` | gate command examples and one coverage row per stack, none for Go | a Go example (`go build ./internal/orders/...`, `go test -race ./internal/orders/...`) and a Go coverage row: statements, from D5's commands |
| `data/redis/references/operations.md:97`, `data/mongodb/references/performance.md:94`, `devops/cloud-posture/SKILL.md:199`, `devops/container-runtime-security/references/falco.md:175`, `devops/infra-controls-validation/SKILL.md:34,149,209`, `devops/infra-controls-validation/references/monitoring-and-pipeline.md:140` | `observability-engineer-{dotnet,java,node}` | `observability-engineer-<stack>` (`dotnet` or `go`) |
| `desktop/_shared/observability/references/windows.md:91` | `observability-engineer-dotnet` (and the others) | names `go` beside `dotnet` |
| `devops/rules/docker.md:13`, `ai-development/python/agents/ai-python.md:44` | name `be-python`'s worker as a live peer | say "on a project that still uses the frozen `be-python`" |
| `backend/dotnet/agents/be-dotnet.md` | no peer backend | names `be-go` as the peer backend in its boundaries |
| `CLAUDE.md:304` (Backend code rules, the unit-test fence) | names `WebApplicationFactory` / `@SpringBootTest` / supertest | adds Go, as D9 states it, and D3's exception |

**R2: `qa-dotnet` drives a Go service.**

| File | Today | After R2 |
|---|---|---|
| `qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md` | — | new, below |
| `qa/dotnet/skills/api-project-setup/SKILL.md` | — | links the reference where it sets `API_BASE_URL` |
| `qa/dotnet/agents/qa-api-dotnet.md:37,45` | the hook request and the product code go to `be-dotnet` | "the backend agent (`be-dotnet` or `be-go`)", and one line: for a service that is not .NET, load `non-dotnet-service.md` |
| `qa/dotnet/skills/time-and-concurrency-testing/SKILL.md:22-24,50,53,165,169` | seam order starts at the in-process host; hooks go to `be-dotnet` | a service that is not .NET has no in-process host: the order starts at the deployed hook, and a case with no hook is deferred to `be-go`, whose `synctest` tests cover the timing |
| `qa/dotnet/skills/db-testing/testcontainers/SKILL.md` | the connection string reaches the service through `WebApplicationFactory.UseSetting` | one paragraph: for a service that is not .NET, per `non-dotnet-service.md` |
| `qa/dotnet/skills/standards-audit/SKILL.md:17,60`, `references/conformance-checklist.md:23`, `qa/dotnet/commands/audit.md:15` | the application is `be-dotnet`'s | `be-dotnet`'s or `be-go`'s, and `be-go:standards-audit` beside `be-dotnet:standards-audit` |

`non-dotnet-service.md` holds: the service image started with Testcontainers for .NET's `ContainerBuilder`
on one Docker network with its Postgres; configuration passed as environment variables (`WithEnvironment`);
migrations applied by the service's own one-shot verb or image before it starts; a wait strategy on the
readiness endpoint; the mapped port as `API_BASE_URL`; the database reached for verification queries through
the Postgres container's own mapped port; a downstream dependency stubbed out of process (a WireMock.Net
server whose URL is one of those environment variables); the service's logs attached to the report on a
failure; the stop in `[OneTimeTearDown]`. On a CI host without Docker, a prebuilt binary started with
`Process.Start` and polled for readiness. It says what a black-box suite cannot do and who does it: replace
the clock (a test-clock hook, or `be-go`'s own tests), reach a private function (`be-go`), measure Go code
(`be-go`'s `performance`). It says nothing Go-specific beyond the image or binary.

**R3: `devops` builds a Go service.** A Go block beside the .NET one in:

| File | The Go block |
|---|---|
| `devops/docker/SKILL.md:21` "Stack templates" | multi-stage: `golang:<go line>` build with `CGO_ENABLED=0`, `-trimpath`, the module and build caches mounted, `go mod download` as its own layer; a distroless static runtime image, non-root, no shell; `GOMEMLIMIT` from the memory limit; the goose one-shot for migrations |
| `devops/github-actions/SKILL.md:62`, `devops/gitlab-ci/SKILL.md:45`, `devops/azure-pipelines/SKILL.md:76` "Per-stack build/test jobs" | the Go version read from `go.mod`; `go mod tidy -diff`, `go vet`, `golangci-lint` pinned to its version, `go test -race -shuffle=on`, the integration tag as its own job with Docker, `govulncheck`, the generated-code checks (`sqlc diff`, `go generate` then `git diff --exit-code`) |
| `devops/aws-deployment/SKILL.md:16` "Stack", the Backends line | names Go beside .NET |

**The greps** in §8 find the hits; R1 fixes every one, not only these rows. **Never rewritten:** the frozen
plugins' own folders (019 §4's list plus `backend/python/`), `docs/plans/implemented/`, `docs/audits/`,
`tools/fixtures/`, `product/skills/business-documentation/evals/`, this plan. Worked examples that happen to
use `be-dotnet` (`product/skills/session-budget/references/prompts-section-template.md`,
`engineering/agent-orientation-cache/references/file-template.md`) stay as they are: an example is not a
route.

## 7. How the work is done

- **Go from Go's sources.** Each task reads the `.NET` (or Rust) counterpart of a file for its shape only:
  the sections a skill of that kind has, the done-when lines, the rule-file frontmatter. The content is §4 and
  §5, written from the Go project's own pages, never by search-and-replace on the `.NET` text.
- **Every library version and API a skill names is read in that session** from its pkg.go.dev page, its
  releases page or `go.dev`, and cited (`engineering/source-grounding`). §3's table is where to start, not a
  substitute.
- **Go code a skill shows is compiled and tested before it lands.** This Mac has Docker and no Go toolchain.
  The task writes the code into a module under its scratchpad and runs
  `docker run --rm -v "$S":/w -w /w golang:1.27 sh -c 'go vet ./... && go test -race -shuffle=on ./...'`.
  A test that needs Postgres starts `postgres:18` on a Docker network beside it. The lint config is checked
  with `docker run --rm -v "$S":/w -w /w golangci/golangci-lint:v2.16.0 golangci-lint run`. As built records
  the commands and their last lines. The scratch module never sits in the repo.
- **`.claude-plugin/marketplace.json`** is edited with a scratchpad Python script that loads and dumps the
  JSON (019 §7), and the script never sits in the repo.
- **Searches use `git grep`.** This Mac's `grep` is ugrep and silently misses lines in this repo. The shell
  is zsh, which does not split an unquoted variable: pathspec lists are arrays.

## 8. What G1 sweeps

Saved to a scratchpad file and run with `bash`:

```bash
python3 tools/plugin-surface-check.py                     # OK
python3 tools/skill-lint.py | tail -1                     # findings ≤ B1's baseline
python3 tools/token-audit.py --violations-only | tail -2  # equal to B1's baseline
python3 -m pytest tools/test_skill_lint.py -q             # green
python3 tools/qa-version-check.py                         # OK
X=( ':!backend/java' ':!backend/node' ':!backend/rust' ':!backend/python' ':!qa/java' ':!qa/typescript'
    ':!qa/cicd/java' ':!qa/cicd/typescript' ':!qa/reporting/java' ':!qa/reporting/typescript'
    ':!frontend/blazor' ':!auth'
    ':!observability/'{opentelemetry,structured-logging}-{java,node,rust}
    ':!observability/agents/observability-engineer-'{java,node,rust}.md
    ':!observability/commands/'{java,node,rust}
    ':!.claude-plugin' ':!docs/plans' ':!docs/research' ':!docs/audits' ':!tools/fixtures'
    ':!product/skills/business-documentation/evals' )
git grep -nE '`be-python`' -- . "${X[@]}" | grep -vE 'frozen|Frozen|still uses'            # every line is in R1's As built list of non-routing mentions
git grep -nE 'be-dotnet` · `be-python|be-dotnet`, `be-python' -- . "${X[@]}"               # prints nothing
git grep -nE 'observability-engineer-\{dotnet,java,node\}' -- . "${X[@]}"                  # prints nothing
git grep -nwE 'MediatR|DbContext|IOptions|WebApplicationFactory|FakeTimeProvider|NSubstitute|NUnit' -- \
  backend/go observability/opentelemetry-go observability/structured-logging-go \
  observability/agents/observability-engineer-go.md observability/commands/go                 # prints nothing: no translated .NET
git grep -nE 'emit_interface: true|BeforeAcquire|RoundHalfUp|pgx-shopspring-decimal' -- backend/go \
  | grep -vE 'deprecated|not used|never|does not exist|No `emit_interface`'                    # prints nothing
for f in backend/go/skills/rules/go*.md; do head -12 "$f"; done | grep -c '^paths:'            # 9
python3 - <<'PY'
import json, re
d = json.load(open('.claude-plugin/marketplace.json'))
p = {x['name']: x for x in d['plugins']}
frozen = ['be-java', 'qa-java', 'be-node', 'qa-typescript', 'be-rust', 'fe-blazor', 'be-python']
assert all(p[n]['description'].startswith('Frozen (') for n in frozen)
assert p['be-python']['description'].startswith('Frozen (2026-12-17)')
assert all(not x['description'].startswith('Frozen') for n, x in p.items() if n not in frozen)
g = p['be-go']
assert g['dependencies'] == ['engineering']
assert './backend/go/agents/be-go.md' in g['agents'] and './observability/agents/observability-engineer-go.md' in g['agents']
names = {'pattern-guide': 'patterns', 'pattern-writer': 'patterns-apply', 'database-code': 'persistence',
         'unit-testing': 'unit-testing', 'concurrency': 'concurrency', 'performance': 'performance',
         'money': 'money', 'rules': 'rules', 'code-review': 'conventions-review',
         'standards-audit': 'standards-audit'}
for folder, name in names.items():
    assert f'./backend/go/skills/{folder}' in g['skills'], folder
    head = open(f'backend/go/skills/{folder}/SKILL.md').read().split('---')[1]
    assert re.search(rf'^name:\s*{name}\s*$', head, re.M), (folder, name)
for s in ('opentelemetry-go', 'structured-logging-go', 'logs-traces-setup', 'metrics-setup', 'queries', 'dashboards'):
    assert f'./observability/{s}' in g['skills'], s
for c in ('./backend/go/commands/be-go.md', './backend/go/commands/audit.md', './observability/commands/go/observability.md'):
    assert c in g['commands'], c
assert len(p) == 27
print('OK')
PY
```

What none of these can show is whether Claude Code loads `be-go`, or whether a service built from the skills
is a good one. The user checks the first after a restart; the agentic-shop race is the second (Status).

**What a halfway stop leaves:**
- After B1: `be-go` loads with its agent, command and `patterns`. The agent names skills that later tasks
  write, and `be-python` is marked frozen while kept text still offers it.
- After B2–B6: each landed skill is usable on its own; there are no rule files, so the agent reads none.
- After B7 or B8: `be-go` is usable for code, tests and review, with no telemetry.
- After O1: `be-go` is complete. Routing still names `be-python` and not `be-go`.
- After R1–R3: routing, QA and DevOps are current, but README, catalog and `CLAUDE.md` describe the old lineup.

## 9. Decisions

**D1 — Go and .NET are the only current backend stacks; `be-python` is frozen (user, 2026-12-17).** Frozen
means 019 §3: still installable, marked, not maintained, not offered, removed when no project enables it. Cost:
agentic-shop's `workers/asset-py` keeps a frozen plugin until its owner moves it, and its marker date is
2026-12-17, not 019's. `ai-python` is not a backend lane and is unchanged.

**D2 — There is no `qa-go` (user, 2026-12-17).** API, contract and end-to-end tests of a Go service are written
in C# by `qa-api-dotnet` (and its peers) against the running service. Cost: a Go service's suite needs the .NET
SDK on the machine and in CI. A C# test cannot reach Go internals; D3 and D11 say who does.

**D3 — `be-go` owns Go-internal tests against a real database.** Some tests need both a real Postgres and the
service's internals: the transaction helper, the transaction-local session setting, a query's row-level
security, the constraint mapping. C# cannot call those, and D2 leaves no Go QA lane to own them. So
`persistence` teaches them as Go tests behind `//go:build integration`, on `testcontainers-go`, run by
`go test -tags integration`. The unit-test fence gains this one exception; HTTP and end-to-end tests stay with
`qa-api-dotnet`. Cost: a tagged file is invisible to `go vet`, gopls and the linter until the tag is set in
each (`run.build-tags`, gopls `buildFlags`, `go vet -tags integration`), so the rule file and the lint config
set it; and the lane needs Docker in CI.

| Option | Verdict | Why |
|---|---|---|
| No Go-internal DB tests | rejected | The isolation and transaction code would only be proven through HTTP, after the fact |
| A `qa-go` plugin for them | rejected (user, D2) | — |
| `testing.Short()` instead of a tag | rejected | The default `go test ./...` would start containers unless every caller remembers `-short` |
| `be-go`, behind a build tag | **chosen** | The default `go test ./...` stays in-process and fast, and the tag makes the lane explicit |

**D4 — The house stack is §3's table.**
- chi over the standard-library mux: `http.ServeMux` (Go 1.22+) panics at registration on two patterns where
  neither is more specific, and a large contract (the tcms one has 226 paths) hits that. A project already on
  `ServeMux` keeps it.
- sqlc over an ORM: it keeps hand-written SQL, which ports from Java, TypeScript and .NET without translation,
  and it checks queries against the schema the migrations build.
- goose over golang-migrate: plain SQL files with an embedded runner, and no down-file pairing required.
- testify over the standard library alone: the house rule that a test body holds no `if` (§4.4).
- No DI container, no mock generator, no struct-tag validator: constructors, hand fakes and domain
  constructors do the same work with nothing to learn or generate.
- Cost: sqlc's last release is 2026-04-22; it is pinned, and a project regenerates on every upgrade.

**D5 — Go's coverage floor is ≥ 80% of statements (user, 2026-12-17), 90% for money, authorization and
deletion.** `go test -cover` measures statements, not branches, and Go 1.27 has no branch option, so the bar is
slightly looser than the branch floor in `CLAUDE.md` Test code rules. That file gains a Go clause naming the
difference (M1), and `plan-format.md` gains the Go row (R1). Measured over the change, not the module:

```bash
go test -race -covermode=atomic -coverprofile=cover.out ./...
{ head -1 cover.out; grep -E '<changed-file>.go:|<changed-file>.go:' cover.out; } > changed.out
go tool cover -func=changed.out | tail -1          # total: (statements) NN.N%
```

No `-coverpkg=./...`: a package's tests then count toward another package's statements, and a handler test
would cover the domain. No `-tags integration`: the integration lane never counts toward the unit floor.
Generated files (`*.gen.go`, sqlc output), `cmd/<app>/main.go` and the config struct are left out by name.

**D6 — Version policy: Go 1.27 primary / 1.26 supported.** Go supports each major release until two newer ones
exist (`go.dev/doc/devel/release`, read 2026-12-17: 1.27 released 2026-08-19, 1.26 released 2026-02-10, 1.25
out of support since 2026-08-19). A `go` line below 1.26 is flagged, never targeted. `go.mod`'s `go` line and
`toolchain` directive are read, and never raised as a side effect. Go-specific trap: `go get` of a dependency
that needs a newer Go raises the `go` line by itself, so `go.mod` is diffed after every `go get`. The library
minimums in §3 mean a project on `go 1.26` pins older releases of nothing; a project below it does.

**D7 — No Auth0 or Cognito skill in `be-go` in this plan.** `be-dotnet`'s `auth0` and `cognito` skills follow
`auth/_shared/` concept files. Service-side token validation in Go is taught inside `patterns-apply` with
`auth0/go-jwt-middleware` v3 (Auth0's own quickstart; v2 is the stale one), and service-to-service tokens with
`golang.org/x/oauth2/clientcredentials`. The per-vendor skills are a follow-up plan when a Go project needs
one. Cost: against the goal "written for Go", auth is the one area thinner than `be-dotnet`'s.

**D8 — The skill set is Go's (review, 2026-12-17).** The first draft gave `be-go` `be-dotnet`'s seven skills
with each rule file "taking its `.NET` counterpart as its shape". Three things Go work turns on had no skill:
concurrency, money, and measuring Go code. `be-go` adds `concurrency`, `performance` and `money`, as
`be-rust` added `async-concurrency` and `performance`. §4 and §5 state each skill's content, so no session
derives it from the `.NET` text. Cost: three more skills and the sessions that write them.

**D9 — The unit-test fence is drawn by what is under test, not by which API is called (review).** The first
draft said "no listener in a unit test", which is `WebApplicationFactory`'s fence. In Go:

| Test | Lane |
|---|---|
| A handler through the real router with `httptest.NewRecorder` and fake services | unit (`be-go`) |
| An outbound client against `httptest.NewServer` or `NewTestServer` standing in for the dependency (the documented idiom), or a `RoundTripper` func | unit (`be-go`) |
| Anything on a real Postgres | integration tag (`be-go`, D3) |
| The service itself started and driven over HTTP | `qa-api-dotnet` |

**D10 — House test rules, in Go's form (review).** `CLAUDE.md` says a test body has no loop and no `if`. In Go
the `for … t.Run` loop over a case table is the runner's parameterized test, and is the only loop allowed; the
function inside is linear, which is why the stack has testify. "Cleanup in the teardown hook" is `t.Cleanup`.
"Through the public entry point" is the external `_test` package. "Any order" is proved with `-shuffle=on`.
Time: a decision takes `now time.Time` as a parameter, and waiting code runs in a `synctest` bubble; a clock
interface is not injected by default. `CLAUDE.md` Test code rules gains one Go sentence saying so (M1).

**D11 — What D2 leaves without an owner, and who takes it (review).**

| Need | `qa-dotnet` skill that cannot do it for Go | Owner |
|---|---|---|
| Real-database tests of Go internals | `db-testing/*` (black-box only) | `be-go` `persistence` (D3) |
| Micro-benchmarks and profiles | `benchmarks` (BenchmarkDotNet) | `be-go` `performance` |
| Fuzzing a parser | — | `be-go` `unit-testing` |
| Clock, scheduler and race control | `time-and-concurrency-testing` (in-process host) | a test hook the service exposes, else `be-go`'s `synctest` tests (R2) |
| Mutation score, which `CLAUDE.md` names as what catches a test written to move the coverage number | `test-quality-check` (Stryker.NET) | `be-go` `unit-testing`, if B4 finds a maintained Go tool; otherwise the skill says none exists and G1's Status carries it |

**D12 — `go.md` applies to every `.go` file, and the layout is `cmd/` plus `internal/` (review).** `be-dotnet`
scopes its rules to project folders because `*.cs` is also written by `fe-blazor` and `qa-dotnet`. No other
plugin writes Go, so `go.md`'s default is `"**/*.go"`. A generated file is matched too, and the rule it meets
is "never edited by hand". `pkg/` is not in the official layout and is not offered.

**D13 — Money is `int64` minor units in a project-owned type, and `shopspring/decimal` for what is not a whole
number of minor units (review; user asked for money handling, 2026-12-17).** §5.

| Option | Verdict | Why |
|---|---|---|
| `float64` | rejected | Binary fractions; a blocker in every lane |
| `int64` minor units in a small owned type, for amounts | **chosen** | Exact, comparable with `==`, one column, the same wire shape as `be-dotnet`. Cost: checked arithmetic and allocation are ~120 lines the project owns, which the skill ships with their tests |
| `Rhymond/go-money` v1.0.15 for that type | rejected | Overflow behaviour is undocumented, its last release is 2025-04, and the type is small enough to own |
| `shopspring/decimal` v1.6.0, for rates, prices and quantities | **chosen** | Maintained (2026-10), immutable values, the Go default. Cost: operations return no error, `Div` reads a mutable global, division by zero panics; §5 rule 8 and the lint table fence each one |
| `cockroachdb/apd` v3.2.3 | rejected as the default | Explicit precision and rounding per context and trapped conditions, which is the stricter design, but results are written through pointers and the API is far from what Go code usually reads. Named in the skill as the choice where a project already uses it |
| `bojanz/currency` v1.5.1 | rejected | A complete decimal money type on `apd`; the house keeps amounts as integers for one representation across .NET and Go |
| `govalues/decimal`, `ericlagergren/decimal` | rejected | No release since 2025-01 and 2024-04 |

**D14 — Handlers are generated against the contract (review).** The first draft generated types only.
oapi-codegen's `strict-server` makes a handler that drifts from the contract a compile error, registers every
route from the document, and gives the test-first flow its `501` stubs as one small struct. Cost: handlers
take and return generated request and response types, and the generated file is large.

**D15 — Logs are JSON on stdout with the trace id added by a house handler (review).** The first draft used
the `otelslog` bridge "so every record carries the trace and span ids". The bridge is an `slog.Handler` that
exports records through the OTel Logs SDK; it writes nothing to stdout. The house log path is stdout to Alloy
to Loki (`observability/logs-traces-setup/SKILL.md:9`), so the handler is ~20 lines of the project's own, and
the trace-id field name gets a Go row in that skill's derived-field table (`:283-289`). A project that ships
logs by OTLP adds the bridge beside it with `slog.NewMultiHandler` (1.26).

**D16 — Three persistence corrections (review).** Session settings are transaction-local, not set on acquire
and reset on release (§4.3; the first draft's form can leak one tenant's setting to the next request).
`pgx.BeginTxFunc` is the transaction closure, not a hand-rolled one. sqlc's `emit_interface` is off: it
generates one provider-side interface with every query, against `go.md`'s "interfaces are declared by the
consumer".

**D17 — Tasks were renumbered, once, before anything ran (review).** The first draft had seven tasks (B1–B3,
O1, R1, M1, G1) with three skills in B1 and no compile check. This revision has fourteen. No task had landed,
no prompt had run and no other plan cites a task id of this one, so the ids were reassigned in document order.
They are fixed from here.

**D18 — `int64(19.99 * 100)` is `1999`, and the trap is the variable (2026-12-17, B1).** §5 rule 1 says
`int64(19.99 * 100)` is `1998`. Go evaluates a constant expression exactly, so the literal form is `1999`;
`price := 19.99; int64(price * 100)` is `1998` (compiled and run in Docker, `golang:1.27`). The skill and its
tests use the variable form. §5 rule 1 is left as written and B6 reads this decision (its prompt carries the
correction). Cost: none; the rule's point stands.

**D19 — The skeleton's files live in `references/service-skeleton.md`, not in `SKILL.md` (2026-12-17, B2).** The
plan has the skill hold §4.2 "with the code taken from the scratch module". The body budget is 16,000 chars
(`tools/token-audit.py`) and the whole skeleton is 34,605 chars with its tests, so `SKILL.md` holds every bullet of §4.2 with
the excerpts that carry a decision (the stub, the mapper, the hooks, the middleware order, deny-by-default,
`serviceClient`, shutdown), and the reference holds every file verbatim, as `backend/rust/skills/pattern-writer`
holds its crate-per-module reference. Cost: a reader who wants a whole file opens a second file, and the
reference is 1,167 lines, so it carries a contents list (R9). The reading that keeps all of it in `SKILL.md`
was rejected: it is more than twice the budget.

**D20 — `InTx` takes the tenant, and bulk inserts do not use `CopyFrom` on a row-secured table (2026-12-17, B3).**
§4.3 writes `InTx(ctx, func(q *Queries) error)` and "`CopyFrom` and `UNNEST` for bulk". Built:
`InTx(ctx, tenant, func(Tx) error)`, where `Tx` is the generated `*Queries` bound to the transaction plus the
`DBTX` for a hand-written query, and the first statement of every store transaction is the tenant's
`set_config(…, true)`. The tenant is an argument because a second helper that sets it would leave a store method
free to pick the wrong one. And Postgres refuses `COPY FROM` on a table with row-level security (`0A000`), so
`unnest` with `ON CONFLICT` is the bulk path for a tenant table and `CopyFrom` is shown on the `outbox`, which has
no policy. Cost: a store with no tenancy drops the argument and the `SetTenant` call, and the skill says so in
the transaction section; the reference's code is the multi-tenant form.

**D21 — On a `go 1.26` line the bubble runs over a fake `RoundTripper`, and D5's second command is corrected (2026-12-17, B4).**
§4.4 says "`synctest` needs `go 1.25`; `synctest.Sleep` and `httptest.NewTestServer` need 1.27; an older `go`
line injects a `func() time.Time`". Built: both lanes (1.26 and 1.27) have `synctest.Test` and `Wait`, so no
supported line injects a clock. A `go 1.26` line cannot call `NewTestServer` or `Sleep` (a build error, run), so
its retry and timeout tests run in the same bubble over a fake `RoundTripper`, which has no network to block
it; a loopback `httptest.NewServer` hangs a bubble until `-timeout` (run). The `func() time.Time` seam is for a
`go` line below 1.25, which D6 already flags and never targets. The second reading, "inject a clock on any older
line", was rejected: it adds a seam to code whose supported lines do not need one. Cost: a 1.26 project's
retry test exercises the client over a stub transport, and its server-side behaviour (a real handler) is only
tested in tests that do not sleep. Also: D5's printed second command repeats `<changed-file>.go:` twice (a
typo); the skill's form is `grep -E '/internal/orders/(quantity|order)\.go:'`, with a git-derived file list.

**D22 — Both skills carry their module in a reference, and two runtime facts differ from the plan (2026-12-17, B5).**
§4.5 and §4.6 say the skills hold their bullets "with code from the scratch module". Built: `SKILL.md` holds
every bullet with the excerpts that carry a decision (15,830 and 12,240 chars of the 16,000 budget), and
`references/concurrency-module.md` and `performance-module.md` hold every file verbatim with a contents list, as
D19 and D21 did for the skeleton and the unit tests. The reading that keeps all of it in `SKILL.md` was rejected:
the concurrency module alone is 46,000 chars. §4.6 says "`GOMEMLIMIT` is set from the memory limit" and
"`GOMAXPROCS` follows the cgroup CPU limit from 1.25". Run in Docker: the Go runtime does **not** read the memory
limit (`--memory=512m` left `GOMEMLIMIT` unlimited), so the project sets it, to about 90% of the limit (the gc
guide says to leave 5–10%); `GOMAXPROCS` follows the CPU limit and **rounds up** (`--cpus=1.5` gives `2`). The
skill says both, and R3's template sets `GOMEMLIMIT` explicitly. The second reading, "the runtime derives
`GOMEMLIMIT`", was rejected because it was run and is false. Cost: a reader opens a second file for a whole
module, and the Docker template carries one more environment variable.

**D23 — Three points of §5 differ from what ran, and `Money` refuses `MinInt64` (2026-12-17, B6).**
1. §5 rule 11: "`SUM(bigint)` returns `numeric` … a total is `COALESCE(SUM(amount_minor), 0)::bigint`" and "two
   overrides". Both stand; what the plan did not say is that sqlc v1.31.1 types **every** `SUM` as `int64` (of a
   `bigint`, of a `numeric`, and under a `::bigint` cast with no `COALESCE`), so an uncast or un-coalesced sum compiles
   and fails at run time, and that the override's `db_type` must be `pg_catalog.numeric` (bare `numeric` is not
   matched and `pgtype.Numeric` stays, no warning). The skill and the rule rows say it. The reading that the cast is
   only about `NULL` was rejected: `SUM(rate)` over a `numeric` column is `int64` and fails on any fraction.
2. §5 rule 10: a decimal is `type: string` with a `pattern` and `x-go-type: decimal.Decimal`. Built: a **required**
   decimal is `x-go-type: '*decimal.Decimal'`, because the plain form generates a non-pointer `Decimal` and a missing or
   `null` field decodes to `0` with no error (run), which turns an absent rate into a zero fee. `Money` needs nothing:
   its `UnmarshalJSON` requires both fields and a missing `Money` is the zero value, which every operation refuses.
   Cost: the handler and constructor take a pointer and report a `nil` as a field error. §5 is left as written; the
   skill, B7's `go-contracts.md` row and B8's checklist carry the pointer form.
3. §5 rule 3 is silent on `math.MinInt64`, the one `int64` whose negation and magnitude overflow. Built: `New` and
   every result refuse it (`ErrOverflow`), so `Neg` and the 128-bit helpers never need a special case. The reading that
   accepts the whole `int64` range and special-cases the minimum in each operation was rejected: more branches, each
   needing a test, to represent one amount no business holds. Cost: the amount `-92233720368547758.08` EUR cannot exist.
4. §4.8's `forbidigo` row bans `NewFromFloat*`, `InexactFloat64` and `Div`. `Decimal.IntPart()` wraps silently on a value
   past `int64` (run: `9223372036854775808` gives `-9223372036854775808`) and `Decimal.Float64()` is a float too, so B7's
   prompt adds both to the row. Cost: a conversion from a decimal goes through `money.FromDecimal`, which checks the range.

**D24 — Four lines of §4.8 differ from what ran, and one rule of B4 is decided (2026-12-17, B7).**
1. §4.8 says `reassign` "also catches an assignment to `decimal.DivisionPrecision`". Its default patterns are `EOF` and
   `Err.*` (the v2.16.0 reference), which match neither that name nor the other package variables of shopspring. Built:
   the config lists `DivisionPrecision`, `ExpMaxIterations`, `MarshalJSONWithoutQuotes`, `MaxDecodeExponent` and
   `PowPrecisionNegativeExponent` by name, and the run reported `reassigning variable DivisionPrecision in other
   package decimal`. The reading "the default catches it" was rejected on the reference; it was not run with the
   default patterns.
2. The "vet analyzers `copylocks`, `lostcancel` and `waitgroup` on" of B5's list: golangci-lint's `govet` default set
   holds the first two and not `waitgroup` (the reference's list), so the config names all three under `govet.enable`.
3. `sqlclosecheck` and `rowserrcheck` "only if their docs say they see pgx v5 rows". The docs say `database/sql`, with a
   `packages` list for others, and `sqlclosecheck`'s description names `pgx.Query`. Run: `rowserrcheck` with
   `packages: [github.com/jackc/pgx/v5]` reports a pgx v5 loop that skips `rows.Err()` and nothing on one that checks
   it; `sqlclosecheck` reports nothing on a pgx v5 `Rows` that is never closed. So `rowserrcheck` is in the table and
   `sqlclosecheck` is not.
4. §4.8 bans `log.Fatal*` outside `main` and `depguard` bans `log`, which would ban it inside `main` too. Built: the
   `depguard` rule that denies `log` skips `cmd/**/main.go`, so a `main` may `log.Fatal` before the logger exists, and
   `forbidigo` keeps `log.Fatal*` and `os.Exit` out of every other file, a test's `TestMain` excepted. Cost: one
   `log` import is allowed in each `main`.
5. B4 left open whether a test `harness` is a fixture or a banned helper. Decided: a type named for its role is a
   fixture, whose methods are infrastructure and may branch; a free function that drives the app or builds data is a
   *minor* finding. The reading that bans every private test function was rejected: it would move B2's `harness` into
   a support package for no gain.

**D25 — The checklist has fifteen sections, one more than the prompt listed, and `pprof` sits under the API (2026-12-17, B8).**
1. B8's list names thirteen sections and the observability pair. Built: A–O, where **O is comments**, because `go.md`
   holds four comment rules (no inline comments, a doc comment only where the name cannot carry it, no false claim,
   `//nolint` with its reason) that fit none of the thirteen; the plan's "concurrency, context and jobs" is C and I, and
   the observability pair is one section, N, whose rows N10 and N11 are the two invariants. The reading that folds the
   comments into "layering" was rejected: be-dotnet gives them their own rows (N9–N12) for the same reason. Cost: one
   more letter in the report's applicability matrix.
2. The prompt lists `net/http/pprof` among the concurrency, context and jobs finds. The rule is in `go-api.md` (a
   blocker for the public server), so the row is G24 with the `ListenAndServe(addr, nil)` and `DefaultServeMux` leads
   beside it; the reading that repeats it under C would give one rule two IDs.
3. Money on the wire is three bullets in `go-contracts.md` and four rows (J21–J24), and the money columns are
   `go-persistence.md` bullets and rows J2, J3, J18–J20: the money section holds every money row, as the prompt asked,
   and H and F do not repeat them. A rule that appears in two files (an enum's zero value in `go.md` and `exhaustive` in
   `go-lint.md`; a package global in `go.md` and in `go-money.md`) has a row in each section (D5 and M9, D3 and J14),
   because the two files are two rules.
4. The checklist is 86.7k against be-dotnet's 42.7k: 268 rows against its 171, because Go's nine rule files hold more
   rules than be-dotnet's eight. The audit reads it end to end once per round, so the cost is one read; the reading that
   merges rows to fit be-dotnet's size was rejected, because "one row per rule" is the deliverable.

**D26 — Under chi, `otelhttp` needs a route bridge, and `Setup` installs the SDK's error handler (2026-12-17, O1).**
1. §4.7 says a span name and `http.route` are the route pattern, and §3's "not verified" row left open whether chi v5.5
   sets `Request.Pattern`. It does not, so the bare reading gives every server span the name `GET` and no `http.route`
   (see O1's As built). Built: `telemetry.RouteMiddlewares()` returns `otelhttp.RouteMiddleware` and a 6-line
   `chiPattern` that copies chi's route pattern into `Request.Pattern` after the router returns, with
   `WithRouteTracking()` on the handler. Rejected: a hand-written chi middleware that calls `span.SetName` and adds the
   route to an `otelhttp.Labeler` (it duplicates otelhttp's method normalisation, `_OTHER` and `HTTP`, and its metric
   path), and a community `otelchi` module (a dependency the project does not otherwise need). Cost: the bridge rests on
   otelhttp reading `Request.Pattern` in `RouteMiddleware`'s `defer`, so the six router tests are the contract and run
   again on every contrib upgrade; the two middlewares must stay in that order.
2. §4.7 lists no error handler. Built: `telemetry.Setup(ctx, Config{Export, Logger})` calls `otel.SetErrorHandler` to log
   an SDK error as one JSON `ERROR` line. The default handler prints a text line through the `log` package, which breaks
   "JSON on stdout only" for the one line that says telemetry is failing. Cost: `Setup` takes the logger, so it is built
   before telemetry in `main`.

**D27 — The one-shot migration waits on its exit code, and the host is created before it is started (2026-12-17, R2).**
§6 says "migrations applied by the service's own one-shot verb or image before it starts" and names no wait. Two readings
were built. (a) `UntilMessageIsLogged` in the one-shot mode: a migration that exits non-zero before printing the message
hung for the whole three-minute budget and ended in a bare `TimeoutException` with no logs. (b) **Chosen:** a six-line
`IWaitUntil` (`ExitedSuccessfully`) that waits for the exit, reads `GetExitCodeAsync`, and throws with the exit code and
both log streams on a non-zero one; the same migration failed in ~4 s, and the service needs no completion message from
its author. Cost: one class in `TestCore/Hosting/`. Also: `ServiceHost` is `CreateAsync` then `StartAsync`, not one call,
so `[OneTimeTearDown]` can dispose a half-started host; and the reference tells the reader to pin `Microsoft.Bcl.Cryptography`
because NuGet audit flags the transitive 10.0.2 under `TreatWarningsAsErrors`.

**D28 — Four points of R3 differ from the plan's wording (2026-12-17, R3).**
1. §6 lists `go test -race -shuffle=on` for the three CI blocks. GitLab and Azure run it through `gotestsum` v1.13.0
   (`go run gotest.tools/gotestsum@v1.13.0 --junitfile … -- -race -shuffle=on ./...`), because their MR and test-results
   views read JUnit and the .NET blocks feed them; GitHub's block runs plain `go test`, as its .NET block uploads no
   report. The reading "plain `go test` everywhere" was rejected: those two views would be empty. Cost: one pinned tool
   downloaded per test job.
2. §6 says "the integration tag as its own job with Docker". GitHub and Azure start `postgres:18` from the agent's
   Docker; GitLab uses the `docker:29-dind` service (testcontainers-go's documented setup), not the socket mount B3
   ran, because GitLab's shared runners mount none; the socket form is written as the self-hosted alternative. The dind
   job did not run. Cost: one untested job shape, named as such in the skill.
3. Azure's `golangci-lint` runs from its pinned image (`docker run … golangci/golangci-lint:v2.16.0`), not an installer
   script or `go install`: its install page says `go install` is not guaranteed to work, and a `curl | sh` is an unpinned
   download. GitHub uses the vendor action, GitLab the image as the job's `image:`.
4. The prompt's gate `docker run --rm <image> id -u` cannot run: a distroless static image has no `id`. The non-root
   proof is `docker image inspect --format '{{.Config.User}}'` (`65532:65532`) and `docker top` (uid `65532`). The
   template also dropped a `-ldflags -X main.version` build arg (it is ignored without a `var version`, and the
   skeleton has none) and names `-trixie` on the build image so it matches the runtime's `-debian13`.

**D29 — Three points of M1 differ from the plan's wording (2026-12-17, M1).**
- The plan's deliverable list gives "Code quality rules" and "Test code rules" each a Go sentence; the prompt, and D10
  and D5, put both Go statements in Test code rules (D10's bullet, D5's floor in the coverage bullet), so "Code quality
  rules" is unchanged. Cost: none, no rule in it is Go-specific.
- "Frozen lanes" first row's move-to read `be-dotnet`; Go is now a current backend, so it reads `be-dotnet` or `be-go`,
  and `be-python` has the same move-to. The four switch steps are 019's, with `/be-go:rules` added to step 3's list.
- The command counts come from the manifest (82 files, 94 registrations), not from adding 3 to 79 and 91 by hand, and
  the Observability catalog's "6 skills" was stale before this plan; it now reads 14.

## Open questions

None.

## 10. Tasks

### B1 — `be-go` loads: agent, command, `patterns`; `be-python` frozen

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The manifest has 27 plugins. `be-go` is registered with `backend/go/agents/be-go.md`,
`backend/go/commands/be-go.md` and the skills `backend/go/skills/pattern-guide` (`name: patterns`) plus
`backend/_shared/{pattern-guide,code-review}`, and depends on `engineering`. `be-python`'s description starts
with `Frozen (2026-12-17): no new projects. Kept until no project enables it; see README "Frozen lanes". `.
`tools/plugin-surface-check.py` bans `-go` and prints `OK`.
**Depends on:** none.
**Budget:** ~135k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2, §3, §4.1, §7, D4, D6, D8, D12 12k.
- `backend/dotnet/agents/be-dotnet.md`, `backend/rust/agents/be-rust.md`, `commands/be-dotnet.md`,
  `.skill-template/agent.md` ~14k.
- `backend/rust/skills/pattern-guide/SKILL.md` as the shape of a language-native design skill ~9k.
- `engineering/writing-for-agents` 8k.
- go.dev pages (release history, layout, the 1.26 and 1.27 notes) ~12k.
- Three files written ~18k; the pitfalls compiled in Docker 5k.
- The manifest script and its diff 6k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py | tail -1`
- `python3 tools/token-audit.py --violations-only | tail -2`
- `python3 -m pytest tools/test_skill_lint.py -q`
- §7's Docker compile of the Go the skill shows.

- **Baseline first.** Record the outputs of `skill-lint | tail -1` and `token-audit --violations-only | tail -2`
  before any change, in As built. G1 compares against them.
- **The agent** keeps `be-dotnet.md`'s skeleton (every run, steps table, modes, boundaries, report) with Go
  content in every cell:
  - Rules: `.claude/rules/be-go/`, core file `go.md`.
  - Orientation cache `docs/agent-context/be-go.md`; a changed `go.mod`, `go.sum`, `.golangci.yml`,
    `sqlc.yaml` or oapi-codegen config invalidates the version lane. Seams to derive: the module path and
    `go` line, the composition root, the router, the error mapper, the store and `InTx`, the config struct,
    the money type, the fake packages.
  - Green on arrival: `go build ./...`, `go vet ./...`, `golangci-lint run`, `go test -race ./...`,
    `go mod tidy -diff`, generated code current (`sqlc diff`, `go generate ./...` then `git diff --exit-code`).
  - Steps: Decide (`patterns`), Build (`patterns-apply`; `persistence` when the store is in scope;
    `concurrency` for a goroutine, channel, lock, job or shutdown; `money` for an amount, price, rate, fee,
    balance or quantity), Unit test (`unit-testing`), Review (`conventions-review`; `performance` when a
    speed claim is made). Each "Done when" is a Go command and its result.
  - Fix mode's failure classes: data race, goroutine leak, ignored or shadowed error, typed-nil error, nil map
    or pointer, cancelled context reused, deadlock, lost update, N+1, overflow, float money.
  - Boundaries: `qa-api-dotnet` for API and end-to-end tests (D2), D3's integration lane as its own,
    `be-dotnet` as the peer backend, `data-architect` for schema design, `observability-engineer-go` for the
    telemetry base, `devops-engineer` for the image and pipeline.
  - Report line: `Go: <go line> / toolchain; chi, pgx, sqlc <versions>`.
  - Frontmatter: `model: inherit`, the same `tools:` as `be-dotnet`.
- **`patterns`** holds §4.1, every bullet.
- **Manifest** (scratchpad script): add `be-go` after `be-dotnet`, with keywords `go`, `golang`, `backend`,
  `chi`, `pgx`, `sqlc`, category `development`, `dependencies: ["engineering"]`, and a two-sentence
  description (M1 writes the full one from the finished tree); prepend D1's marker to `be-python`'s
  description; change nothing else. Diff the file to prove it.
- **Check script:** add `"-go"` to `BANNED_SUFFIXES` at `tools/plugin-surface-check.py:41`. Nothing else.
- **Not in B1:** every other skill (B2–B8), telemetry (O1), routing (R1), README and `CLAUDE.md` (M1).
- **As built (2026-12-17):**
  - Baseline before any change: `python3 tools/skill-lint.py | tail -1` → `0 findings`;
    `python3 tools/token-audit.py --violations-only | tail -2` → `== Violations by plugin (1 total) ==` /
    `1  be-java`; `python3 tools/plugin-surface-check.py` → `OK`. After B1 all three print the same.
  - Files: `backend/go/agents/be-go.md` (Steps table `:21`, Boundaries `:38`, Report `:49`; description 338
    of 360 chars), `backend/go/commands/be-go.md`, `backend/go/skills/pattern-guide/SKILL.md` (`name:
    patterns`, hidden, 14.6k chars, description 196 of 200). The manifest holds 27 plugins (`be-go` right
    after `be-dotnet`, skills `pattern-guide` + `_shared/{pattern-guide,code-review}`; `be-python`'s
    description starts with D1's marker); the diff is those two hunks only, and the script's dump of the
    unchanged file is byte-identical to it. `tools/plugin-surface-check.py:41` carries `"-go"`.
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit` as the baseline;
    `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`; the scratch module (Docker,
    `golang:1.27` = go1.27.5, `go vet ./... && go test -race -shuffle=on -count=1 ./...`) `ok`, with the
    skill's snippets (`OrderStore`, `Shipping`, `MaxBody`, `Option`, the error code, `Status`,
    `ParseOrderID`) and a test for each pitfall row that can be run: typed nil, nil map write, `append`
    aliasing and `slices.Clone`, `time.Time ==` against `Equal`, `int64` wrap and `int32` truncation, nil
    slice as `null`, case-insensitive field match and ignored unknown fields, `omitzero`, `:=` shadowing,
    `defer` in a loop, per-iteration loop variables, map order, `slices.Sorted(maps.Keys(m))`. The scratch
    module sits in `/tmp/b1scratch`, outside the repo.
  - Read and cited in the skill: go.dev/doc/devel/release (1.27.0 on 2026-08-19, 1.27.5 on 2026-12-08, 1.26.0
    on 2026-02-10; "supported until there are two newer major releases"), go.dev/doc/modules/layout,
    go.dev/doc/go1.22 to go1.27, Effective Go (interfaces, errors, embedding), pkg.go.dev/errors,
    encoding/json, slices, sync, time, and go.dev/blog/go1.13-errors.
  - Built beyond §4.1: Observer and Null Object rows in the GoF table, and the ban on a provider-side
    interface that lists every method. Effective Go's one exception to "return the concrete type" (an
    unexported type that exists only to satisfy an interface, `crc32.NewIEEE` returning `hash.Hash32`) is
    stated in the skill next to `ireturn`, which flags it.
  - Read for later tasks, not a change to any of them: Go 1.27's `uuid` import path is `uuid`
    (`uuid.New`, `NewV4`, `NewV7`, `Parse`, `Nil`, `Max`), and `Parse` accepts braced, `urn:uuid:` and
    unhyphenated forms (B2, B3). `encoding/json/v2` and `jsontext` are ordinary packages in the 1.27 notes,
    and `GOEXPERIMENT=nojsonv2` is the opt-out of the v2-backed `encoding/json`, so no experiment flag is
    needed to import v2 (B2 still settles it by compiling). The `goroutineleak` profile was experimental in
    1.26 (`GOEXPERIMENT=goroutineleakprofile`) and supported in 1.27, where that setting is deleted (B5).
    `golangci-lint fmt --diff` exists in v2.16.0 and prints nothing on a gofumpt- and goimports-clean file
    (B7). The agent's "Done when" for step 2 relies on it.
  - Built but unverified: no session has loaded `be-go`, the agent names skills B2–B8 and O1 write, and
    `/be-go:rules` does not exist yet (the agent's rule-reading step falls back to the empty folder
    message).

### B2 — `patterns-apply`: a Go service skeleton that compiles

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/pattern-writer/SKILL.md` (`name: patterns-apply`) holds §4.2, with a
`## Module boundaries` section, and is registered in `be-go`. The skeleton it shows (`main`, a generated strict
server with its `501` stub, the error mapper, one outbound client) compiles and its tests pass in Docker.
**Depends on:** B1 (same manifest; the agent's Build step names this skill).
**Budget:** ~140k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, §4.2, §7, D4, D7, D14 9k.
- `backend/dotnet/skills/pattern-writer/SKILL.md` and `backend/rust/skills/pattern-writer/SKILL.md` for the
  shape ~16k. `qa/_shared/test-first/SKILL.md` lines 45–70 2k.
- oapi-codegen README (strict server, config), chi, `go-jwt-middleware` v3, `x/oauth2/clientcredentials`,
  `net/http` server and client docs ~18k.
- One file written ~14k; the scratch module and its Docker output ~12k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §7's Docker compile and test of the skeleton.

- Settle from the oapi-codegen README, then by compiling: how a strict handler's error reaches one mapper,
  and the smallest stub that answers `501 application/problem+json` with the `not-implemented` slug.
- Settle the retry choice and the `encoding/json/v2` question (§3's unverified table); As built records both.
- `## Module boundaries` is the section `architecture-style.md:20` cites: keep that heading.
- **Not in B2:** queries and transactions (B3), tests of the skeleton beyond what proves it compiles (B4).
- **As built (2026-12-17):**
  - Files: `backend/go/skills/pattern-writer/SKILL.md` (`name: patterns-apply`, hidden; body 15,938 of 16,000
    chars; `## Module boundaries` at the heading the plan cites; description 178 of 200) and
    `backend/go/skills/pattern-writer/references/service-skeleton.md` (1,167 lines: every file of the scratch
    module, verbatim, plus the set-up commands). The manifest diff is one line: `./backend/go/skills/pattern-writer`
    after `pattern-guide` in `be-go`'s `skills` (`git diff .claude-plugin/marketplace.json`: 1 insertion).
  - The skeleton and its gate: scratch module `/tmp/b2scratch` (outside the repo; module `example.com/orders`,
    `go 1.27`, `tool` directive for `oapi-codegen` v2.9.0, never raised by any `go get`). Two operations
    (`checkAvailability` implemented, `getOrder` stubbed), `cmd/app` with `run(ctx, getenv, stdout)`,
    `internal/{orders,httpapi,auth,inventory}`. Gate, with the plan's exact command on a cold module cache:
    `docker run --rm -v "$S":/w -w /w golang:1.27 sh -c 'go vet ./... && go test -race -shuffle=on ./...'` →
    `ok` for `example.com/orders`, `cmd/app`, `internal/httpapi`, `internal/inventory`, `internal/orders`;
    `gofmt -l .` empty; `go mod tidy -diff` clean; `go generate ./...` leaves `api/api.gen.go` byte-identical.
    Statement coverage: httpapi 96.2%, orders 92.3%, inventory 90.0%, cmd/app 76.1%. Not a gate here; B4 owns it.
    B1's scripts: `plugin-surface-check` `OK`, `skill-lint | tail -1` `0 findings`, `token-audit
    --violations-only | tail -2` `1  be-java` (the baseline), `pytest tools/test_skill_lint.py -q` `95 passed`,
    `qa-version-check` `OK`.
  - **How a strict handler's error reaches the mapper (settled by the README and by tests).** The generated
    `strictHandler` calls `ResponseErrorHandlerFunc(w, r, err)` for an error returned by the handler or by a
    strict middleware, for a failed `Visit…Response`, and for an unexpected response type;
    `RequestErrorHandlerFunc(w, r, fmt.Errorf("can't decode JSON body: %w", err))` for a body that does not
    bind, so a tripped `http.MaxBytesReader` still matches `*http.MaxBytesError` (the `413` test passes); a
    path or query parameter that does not bind goes to `ChiServerOptions.ErrorHandlerFunc`. All three
    defaults write `text/plain` through `http.Error`, so the skeleton sets every hook to one `ErrorMapper`
    (`Write`, and `Request`, which wraps `ErrBadRequest`). The smallest stub is one method per operation,
    `return nil, fmt.Errorf("task B3: %w", ErrNotImplemented)`; the mapper answers it `501
    application/problem+json`, `type` `…/problems/not-implemented`, `detail` `task B3: not implemented`.
    An error nothing maps is a `500` with no `detail` and no cause in the body (tested with an error that
    carries a password string); a panic reaches the same case through `Recoverer`.
  - **Retry choice: `cenkalti/backoff/v5` v5.0.3.** Tested: a 503 is retried and the third answer returns, the
    fourth is never asked for (`WithMaxTries(3)`), a 404 wrapped in `backoff.Permanent` is called once, and a
    client `Timeout` surfaces as `ErrUnavailable` with `context.DeadlineExceeded` still in the chain (the
    `504` case). Why: it honours the context, jitters by default and the bound and the permanent exit are
    options; a hand-written loop re-implements the timer, the jitter and the cancellation; `failsafe-go`
    v0.9.8 is pre-1.0 and a policy engine, named in the skill as the choice where a breaker is needed.
  - **`encoding/json/v2` imports without `GOEXPERIMENT` on go1.27.5**: `go env GOEXPERIMENT` is empty and a test
    importing `encoding/json/v2` and calling `Marshal` passed. The skill says so and keeps the house on
    `encoding/json`. Whether v1's API runs on the v2 engine is B1's reading of the 1.27 notes; B2 did not
    re-test it.
  - Also settled by running or reading, and written into the skill: `go-jwt-middleware` v3.4.1's validator
    accepts a `*rsa.PublicKey` from the key function (the tests sign RS256 tokens with an in-memory key), its
    default error handler writes its own JSON (so `WithErrorHandler` routes to the mapper), `jwks`'s default
    client times out at 30 s (`main` passes one at 5 s); Auth0's Go quickstart (read 2026-12-17) uses
    go-jwt-middleware v3 and a custom `scope` string claim, which the skeleton reads (the plan's wording left
    the claim open); `oauth2.NewClient` copies `Timeout`, `Jar` and `CheckRedirect` from the context's
    `oauth2.HTTPClient`, so one client carries the timeout and the `otelhttp` transport for the token request
    and every call (tested: one token fetch for two calls, `Authorization: Bearer abc` on both);
    `caarlos0/env` v11.4.2's `GetFieldParams` plus `Options.Environment` lets `run` keep an injected `getenv`;
    the generated binder ignores unknown body fields; a package under `internal/orders/internal/` imported from
    `internal/other` fails with `use of internal package … not allowed`, while `internal/orders` builds (tried
    in a throwaway copy).
  - **Deny by default is two layers**: the router group runs the JWT middleware (`401`), and one strict
    middleware looks each `operationID` up in a table of permission constants, so an operation missing from
    it is a `403` (`GetOrder` and `CheckAvailability` both appear; a token without `read:stock` gets `403`).
  - Built beyond §4.2: `NotFound` and `MethodNotAllowed` answer problems, `/health/ready` answers `503
    not-ready` through the mapper, an `orders.NewHold(query, id, now)` seam example (compiled, tested, not
    wired to a handler: persistence adds the call site), a `serviceClient` that builds the outbound client
    from `clientcredentials.Config`.
  - **For later tasks:** `run` is the composition root B3's pool and stores plug into: the pool is built
    before `httpapi.NewHandler`, `Dependencies.Ready` becomes `pool.Ping`, and its `defer Close` sits after
    the server's shutdown. O1's telemetry slots in the same way (before the handler, a `defer` flush on the
    fresh shutdown context). The problem's `traceId` is the 32-hex trace id, the value `trace_id` carries in
    the logs. The skeleton's code lives in `references/service-skeleton.md`; R3's task block (§10, which
    names `SKILL.md`) is read as that file, and its prompt block says so.
  - Built but unverified: no run against a real Auth0 tenant or JWKS endpoint (the key function is an
    in-memory key); `golangci-lint` was not run over the skeleton (B7 writes the config); `run`'s
    `jwks.NewCachingProvider` is built but no test fetches a key set; no project has used the skill.

### B3 — `persistence`: pgx, sqlc, goose, and the integration lane

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/database-code/SKILL.md` (`name: persistence`) holds §4.3 and is registered
in `be-go`. Its `InTx` helper, its transaction-local setting, its error mapping and one integration test run
green against `postgres:18` in Docker.
**Depends on:** B2 (same manifest; the store plugs into B2's composition root).
**Budget:** ~140k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, §4.3, §7, D3, D4, D16 8k.
- `backend/dotnet/skills/database-code/SKILL.md` and `backend/rust/skills/database-code/SKILL.md` for the
  shape ~16k.
- pgx (pool hooks, `BeginTxFunc`, `Batch`, `CollectRows`), sqlc (config, overrides, goose schema),
  goose (`NewProvider`), testcontainers-go postgres module docs ~18k.
- One file written ~14k; the scratch module, sqlc generation and Docker output ~14k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §7's Docker run with Postgres:
`go test -race -tags integration ./...` green in the scratch module.

- Generate with the sqlc image (`sqlc/sqlc:1.31.1`) so the skill shows real output.
- Settle how `statement_timeout` is set; As built records it.
- **Not in B3:** money columns and decimal overrides (B6), unit-test doctrine (B4).
- **As built (2026-12-17):**
  - Files: `backend/go/skills/database-code/SKILL.md` (`name: persistence`, hidden; body 15,922 of 16,000 chars;
    description 192 of 200) and `backend/go/skills/database-code/references/persistence-module.md` (1,436 lines:
    every hand-written file of the scratch module verbatim, the diff to B2's `run`, the commands; generated
    sqlc output is not copied). The manifest diff is one line: `./backend/go/skills/database-code` after
    `pattern-writer` in `be-go`'s `skills` (`git diff .claude-plugin/marketplace.json`: 1 insertion). B1's
    scripts: `plugin-surface-check` `OK`, `skill-lint | tail -1` `0 findings`, `token-audit --violations-only |
    tail -2` `1  be-java` (the baseline), `pytest tools/test_skill_lint.py -q` `95 passed`, `qa-version-check` `OK`.
  - **The scratch module and its gate**: `/tmp/b3scratch` (outside the repo; `example.com/orders`, `go 1.27`,
    never raised by any `go get`): two zero-padded goose migrations (`orders` with a named unique constraint, an
    enum, a version column, row-level security with `FORCE`, and an `outbox` table), ten sqlc queries (`:one`,
    `:many`, `:execrows`, `:exec`, `:batchone`, `:copyfrom`), `internal/postgres` (`NewPool`, `Migrate`), the
    store, and `internal/postgres/postgrestest` (the fixture). `docker run … -v /var/run/docker.sock:/var/run/docker.sock
    golang:1.27 go test -race -tags integration -count=1 ./...` → `ok` for `internal/orders` and
    `internal/postgres`, 31 tests (25 and 6), `postgres:18` (18.7) started by `testcontainers-go` v0.45.0 from
    inside the Go container, which worked with only the socket mounted. Also `go vet ./... && go vet -tags
    integration ./...`, `gofmt -l` empty, `go mod tidy -diff` clean, `sqlc diff` clean, `golangci-lint run`
    (v2.16.0, default linters, with and without `--build-tags integration`) `0 issues`.
  - **How `statement_timeout` is set: `ConnConfig.RuntimeParams["statement_timeout"]`**, a startup parameter. Tested:
    `SHOW statement_timeout` on two connections reads `250ms`, and `SELECT pg_sleep(5)` fails with `57014`. `SET`
    in `AfterConnect` is named in the skill as the alternative (a statement per new connection) but was not run.
  - **Also run: the skeleton plus the store, together.** `/tmp/b3wiring` is a copy of `/tmp/b2scratch` with the
    persistence module merged into the same `internal/orders` package (B2's `ErrNotFound` is the store's, and the
    mapper's `404` case now covers it) and `run` wired as the reference's diff shows (`DATABASE_URL`, `NewPool`,
    `defer pool.Close()`, `Ready: pool.Ping`). `go vet ./... && go test -race -shuffle=on ./...` and the integration
    lane passed, with `postgres:18` on a Docker network, migrated by `ghcr.io/pressly/goose:v3.30.2 … up`, and
    `/health/ready` answering `204` through `pool.Ping`. B2's config tests needed `DATABASE_URL` added.
  - **Settled by running, now in the skill:** `COPY FROM` is refused on a table with row-level security
    (`0A000`, and the Postgres 18 `COPY` page says so), so tenant tables are bulk-filled with `unnest` and `ON
    CONFLICT`, and `CopyFrom` is shown on the `outbox`; `set_config(…, true)` leaves `''` on the connection after
    commit on 18.7, and `false` makes both leak tests fail (`acme`, `1` row); an array of a defined string type
    for an unregistered enum fails to encode, a `[]string` does not, so `AfterConnect` registers the type and its
    `_name` array; `pgx` returns `timestamptz` in the local zone, so the store calls `.UTC()`; sqlc v1.31.1
    matches `db_type: timestamptz` and not `pg_catalog.timestamptz`, cannot parse a multi-argument `FROM
    unnest(a, b) AS t(…)`, and a parameter named `references` is a keyword; `go get -tool
    github.com/sqlc-dev/sqlc/cmd/sqlc@v1.31.1` works and its output is byte-identical to the image's; the stdlib
    `uuid.Max` is a function; `Snapshot` fails with `55006` while any connection to the source database is open;
    `run: build-tags: [integration]` in a v2.16.0 config makes a tagged file lint, and without it the file is skipped.
  - Built beyond §4.3: the tenant is an argument of `InTx` (D20), `InTxRetrying`, `PlaceWithEvent` and the
    `outbox` rollback test, a `GetByReferences` batch, `CountByStatus` over `CollectRows`, `PrepareConn` reading
    `in_hot_standby`.
  - Built but unverified: `PrepareConn`'s rejecting branch (no standby was available); the `40P01` retry path
    (the `40001` path was provoked, the code is shared); the PgBouncer `ignore_startup_parameters` sentence is
    from its docs, not run; no Postgres below 18.7; nothing reads the `otelpgx` spans (O1 wires a provider);
    no service has used the skill. The `postgrestest` fixture lives in the scratch module and the reference, not
    in a plugin folder.

### B4 — `unit-testing`: the house test rules in Go's form

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/unit-testing/SKILL.md` with
`references/{coverage-measure,seam-examples,risk-hotspots}.md` holds §4.4, D5, D9 and D10 and is registered in
`be-go`. Every example test compiles and passes with `-race -shuffle=on` in Docker, and D5's three commands
print a `total:` line for a file subset.
**Depends on:** B3 (same manifest; the fence refers to B3's integration lane).
**Budget:** ~135k. Drivers:
- Floor and `CLAUDE.md` (Test code rules read closely) 25k.
- This plan §4.4, §7, D5, D9, D10, D11 8k.
- `backend/dotnet/skills/unit-testing/SKILL.md` with its three matching references, and
  `backend/rust/skills/unit-testing/SKILL.md` ~22k.
- `testing`, `testing/synctest`, `net/http/httptest`, testify, rapid, goleak and the coverage docs ~14k.
- Four files written ~18k; Docker output ~10k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §7's Docker run of the examples and of D5's commands.

- Search for a maintained Go mutation-testing tool (D11). If one is, the skill teaches it with its command; if
  none is, the skill says so in one sentence and As built names what was checked.
- **Not in B4:** money test examples beyond the matrix row (B6), rule files (B7).
- **As built (2026-12-17):**
  - Files: `backend/go/skills/unit-testing/SKILL.md` (`name: unit-testing`, hidden; body 15,969 of 16,000
    chars; description 194 of 200) with `references/coverage-measure.md` (57 lines), `references/seam-examples.md`
    (1,238 lines: the scratch module's files verbatim, with a contents list) and `references/risk-hotspots.md`
    (64 lines). The manifest diff is one line: `./backend/go/skills/unit-testing` after `database-code` in
    `be-go`'s `skills` (`git diff .claude-plugin/marketplace.json`: 1 insertion). B1's scripts:
    `plugin-surface-check` `OK`, `skill-lint | tail -1` `0 findings`, `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline), `pytest tools/test_skill_lint.py -q` `95 passed`, `qa-version-check` `OK`.
  - **The scratch module and its gate**: `/tmp/b4scratch` (outside the repo; `example.com/shop`, `go 1.27`,
    testify v1.12.1, rapid v1.3.0, goleak v1.3.0, chi v5.5.0, decimal v1.6.0), one example of each thing the skill
    teaches: separate success and failure table tests, a handler test through the chi router with a stub service,
    an outbound client against `httptest.NewTestServer`, a `synctest` bubble over a retry with doubling backoff
    (and the same over a fake `RoundTripper`), a hand fake of the consumer's `Store`, a builder, a golden file
    behind `-update`, a `rapid` property, a fuzz target with a committed corpus file, `t.Setenv`, `t.TempDir`,
    `goleak.VerifyTestMain`, and the equality traps. `docker run … golang:1.27` →
    `gofmt -l` empty, `go vet ./...`, `go mod tidy -diff` clean, `go test -race -shuffle=on -count=1 ./...` `ok`
    for `config`, `httpapi`, `inventory` and `orders`; `golangci-lint run` (v2.16.0, default linters) `0 issues`.
    The 1.26-compatible subset (the `NewTestServer` tests removed, `go 1.26`) passed on `golang:1.26` (go1.26.12,
    `GOTOOLCHAIN=local`).
  - **D5's three commands**: over `quantity.go` and `order.go`, `total: (statements) 100.0%`. The plan's printed
    second command repeats `<changed-file>.go:` twice (a typo); the skill's form is `grep -E
    '/internal/orders/(quantity|order)\.go:'`, plus a git-derived list (`git diff --relative --name-only
    --diff-filter=AM <base>...HEAD`, run in a repository: `internal/orders/quantity\.go|internal/orders/sku\.go`,
    `100.0%`). With the tests of `internal/orders` removed, `sku.go` reads `0.0%` by default and `64.3%` with
    `-coverpkg=./...` (the `httpapi` tests build a SKU): the reason for D5's "no `-coverpkg`" is now a number.
  - **Settled by running, now in the skill:** a bubble over `httptest.NewTestServer` runs on the fake
    clock (`time.Since` is exactly `300ms` over two backoffs, `250ms` at a context deadline); a **loopback**
    `httptest.NewServer` inside a bubble hangs until `-timeout` on 1.26 and on 1.27; `synctest.Test` forbids
    `t.Run` inside the bubble, so a table's `t.Run` is outside it; a `go 1.26` line on a 1.27 toolchain fails the
    build with `httptest.NewTestServer requires go1.27 or later (module is go1.26)`, a 1.26 toolchain says
    `undefined`, and its `testing/synctest` holds only `Test` and `Wait`; `go 1.27` under
    `GOTOOLCHAIN=local` 1.26 is refused (`go.mod requires go >= 1.27`); `cmd/cover` "does not probe inside `&&`
    and `||`"; `-race` selects `atomic`; a package with no test file is in the profile at count `0`; `-update`
    must follow the package (`go test -run X -update ./pkg` fails); a leaked goroutine fails
    `goleak.VerifyTestMain` with its stack; rapid writes `testdata/rapid/<Test>/….fail` and replays it first;
    `-fuzz` with several packages is refused; fuzz ran 231,761 executions in 11 s on `ParseSKU`, no finding;
    `ſ` (U+017F) uppercases to `S`, so the fuzz property is a fixed point, not a round trip; seeded
    `rand.New(rand.NewPCG(1, 2))` repeats. Three mutants made by hand (a boundary, a negated window, a doubled
    delay made constant) each turned a named test red.
  - **The mutation tool (D11): there is one, Gremlins, and the skill teaches it.** Checked with `gh api` on
    2026-12-17: `go-gremlins/gremlins` v0.9.2 released 2026-12-17 (v0.7.0 12-01, v0.8.0 12-06, v0.9.0 12-14,
    v0.9.1 12-16; v0.6.0 was 2025-12-06), `go 1.27.0` in its `go.mod`, Apache-2.0, not archived, 58 open issues,
    most of them 0.9/1.0 roadmap items; `avito-tech/go-mutesting` v2.3.1 (2025-12-26, last push 2026-10-02, 27
    open); `zimmski/go-mutesting` v1.2 (2021-06-10, last push 2024-07-04); `gtramontina/ooze` (no release, last push
    2026-11-10, 15 open). **Not run:** auto mode refused `go install …gremlins@v0.9.2` in the container, so the
    skill's command (`gremlins unleash --diff origin/main --threshold-efficacy 80 ./internal/orders`) is from the
    v0.9.2 `unleash` documentation, and the skill says so. D11's "otherwise G1's Status carries it" does not apply.
  - **CRAP for Go** (`risk-hotspots.md`) is `golangci-lint`'s `gocyclo` with `min-complexity: 1`, `go tool cover
    -func` and an `awk` join, run end to end (`isSKU`: complexity 9, 0% → 90.0); no extra binary.
  - Built beyond §4.4: the CRAP pipeline, the goldentest assertion object, D21. `go-tests.md` (B7) names
    `orderstest` and `goldentest` as the role-named support packages.
  - Found, for B7 and G1, not changed here: B2's `references/service-skeleton.md` tests drive the app through
    `newHarness`, `h.do` and `decodeProblem`, private functions of the test file; `go-tests.md` bans a private
    method that drives the app, so B7 decides whether a `harness` counts as a fixture or G1 reshapes them.
  - Built but unverified: Gremlins (see above); nothing under `-tags integration` was touched; the seam table's
    `func() time.Time` line for `go` below 1.25 was not compiled (those lines are flagged, never targeted); no
    session has loaded `unit-testing` and no service has been tested from it.

### B5 — `concurrency` and `performance`

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/concurrency/SKILL.md` holds §4.5 and
`backend/go/skills/performance/SKILL.md` holds §4.6; both are registered in `be-go`. The shutdown sequence, the
job loop and one benchmark compile and run in Docker; the shutdown and job tests pass in a `synctest` bubble.
**Depends on:** B4 (same manifest; concurrent code is tested the way B4 teaches).
**Budget:** ~125k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §4.5, §4.6, §7, D8, D11 6k.
- `backend/rust/skills/async-concurrency/SKILL.md` and `performance/SKILL.md` for the shape ~14k.
- `context`, `sync`, `errgroup`, `runtime/pprof`, the diagnostics guide, the GC guide ~16k.
- Two files written ~16k; Docker output ~10k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §7's Docker run.

- **Not in B5:** telemetry and continuous profiling backends (O1), load tests (`qa-performance-dotnet`).
- **As built (2026-12-17):**
  - Files: `backend/go/skills/concurrency/SKILL.md` (`name: concurrency`, hidden; body 15,830 of 16,000 chars;
    description 190 of 200) with `references/concurrency-module.md` (1,836 lines: the scratch module's files
    verbatim, with a contents list), and `backend/go/skills/performance/SKILL.md` (`name: performance`, hidden;
    body 12,240; description 187) with `references/performance-module.md` (263 lines). The manifest diff is two
    lines, `./backend/go/skills/concurrency` and `./backend/go/skills/performance` after `unit-testing` in
    `be-go`'s `skills` (`git diff .claude-plugin/marketplace.json`: 2 insertions). B1's scripts:
    `plugin-surface-check` `OK`, `skill-lint | tail -1` `0 findings`, `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline), `pytest tools/test_skill_lint.py -q` `95 passed`, `qa-version-check` `OK`.
  - **The scratch module and its gate**: `/tmp/b5scratch` (outside the repo; `example.com/jobs`, `go 1.27`,
    `golang.org/x/sync` v0.25.0, pgx v5.13.0, testify v1.12.1): `lifecycle` (an errgroup-owned set of servers and
    workers, ordered shutdown, `guarded`), `job` (`Loop`: clamp, first-run jitter, `Ticker`, `Locker`, recover per
    run), `outbox` (the relay over a `Store` and a `Publisher`, a pgx store, `Render` and its benchmark pair),
    `pglock` (the Postgres advisory-lock `Locker`), `fanout` (`Fetch` with `SetLimit`, `Stream`), `audit` (the
    `WithoutCancel` owner), `stats` (mutex, atomic, `OnceValues`), `pprofserver` (internal mux, flight snapshot),
    `pgfixture`, and `cmd/jobs`. `docker run … golang:1.27` → `gofmt -l` empty, `go mod tidy -diff` clean,
    `go vet ./...`, `go test -race -shuffle=on ./...` `ok` for all seven packages with tests (the shutdown and job
    tests run in `synctest` bubbles), `go test -bench . -benchmem -run '^$' ./...` (below), `golangci-lint run`
    (v2.16.0, default linters) `0 issues`, and `go test -race -shuffle=on -count=20 ./internal/...` `ok`. With
    `-tags integration` and `DATABASE_URL` on `postgres:18` (18.7, on a Docker network) the three Postgres tests
    pass under `-race`. A copy on `go 1.26` ran on `golang:1.26` (go1.26.12, `GOTOOLCHAIN=local`): everything
    passes, and the `goroutineleak` endpoint test fails with `404 Unknown profile` until `GOEXPERIMENT=goroutineleakprofile`
    is set (then it passes).
  - **The benchmark** (`BenchmarkRenderNaive` against `BenchmarkRender`, 200 events, `linux/arm64`, 10 CPUs):
    `246345 ns/op 1317350 B/op 802 allocs/op` against `5338 ns/op 16384 B/op 1 allocs/op`;
    `benchstat` (x/perf `v0.0.0-20261209194708-331cfee220ce`, `go run`, `-count=6`): `sec/op -97.52% (p=0.002 n=6)`,
    `B/op -98.76%`, `allocs/op -99.88%`. `-memprofile` with `-sample_index=alloc_space` puts 98.74% of 6,032 MB on
    `renderNaive`. `benchstat` printed each file as its own table when the file held `go: downloading` lines
    (stderr in the file); the skill tells the reader to send stderr away.
  - **Settled by running, now in the skills:** `go vet` reports `Copy passes lock by value`, `WaitGroup.Add called
    from inside new goroutine` and `the cancel function is not used on all paths`; `-race` prints `WARNING: DATA
    RACE` with both stacks; the `goroutineleak` profile prints `goroutineleak profile: total 1` and the blocked
    frame; `errgroup`'s `Go` still starts the next call after a failure, with a cancelled context (limit 1, the
    second of four fails: three calls, one refused); two errgroups over one channel hang when the consumer's fails
    (the sender's context is never cancelled), so `Stream` is one group; a worker on the errgroup's own context
    stops before the servers drain when `Serve` fails to listen, so workers get `workersCtx`, cancelled only
    after the servers are down; `pool.Close` blocks while a connection from `Acquire` is held (the first
    integration test hung); `t.Context()` is already cancelled when `t.Cleanup` runs (the drop-schema cleanup
    failed `context canceled`); a failed `pg_advisory_unlock` is handled by hijacking and closing the connection
    (a `pg_terminate_backend` test, then another locker takes the key); `sync.OnceValues` caches the first error
    for every later call; `cmd/jobs` built, sent `TERM`, exits `0`, the public mux answers `404` on `/debug/pprof/`,
    the internal one `200` on `/debug/pprof/goroutineleak?debug=1` and `/debug/flight` (43,686 bytes three seconds
    in; `go tool trace -d=parsed` read it); `net/http/pprof` registers on `http.DefaultServeMux` whatever the import
    name (`200`); the Go 1.27.5 `net/http/pprof` source extends the write deadline by `?seconds=`, so a `?seconds=1`
    profile against a `500ms` `WriteTimeout` returned `200` (the common advice that `WriteTimeout` must exceed the
    profile length is out of date on 1.27, and the skill says so); `GOMAXPROCS` under `docker run --cpus=2` is `2`,
    under `--cpus=1.5` is `2` (rounded up), with no limit `10` (`NumCPU`), `GOMAXPROCS=3` wins, and
    `GODEBUG=containermaxprocs=0` restores `10`; `--memory=512m` leaves `GOMEMLIMIT` unlimited, `GOMEMLIMIT=460MiB`
    is `482344960`; `GOEXPERIMENT=nogreenteagc` is still accepted by go1.27.5 (an unknown experiment is a build
    error); `go version -m` shows `build -pgo=default.pgo` and `-trimpath=true`, and `-ldflags "-X main.version=1.4.2"`
    reached the log line.
  - Built beyond §4.5 and §4.6: the whole scratch module in two references (D22); a lease-row row beside the
    advisory lock, with PgBouncer's features page as the reason (session-level advisory locks: `Never` under
    transaction pooling); the `fanout`, `audit`, `stats` and `pprofserver` packages as the worked code for the
    channel, `WithoutCancel`, shared-state and profile bullets.
  - **For B7 (rule files).** `go.md`: `ctx` first and never a struct field; every outbound call under
    `context.WithTimeout` with `cancel` called; `context.WithoutCancel` only with a named owner that waits and a
    timeout of its own; no bare `go f()` in a handler; a `recover` at the top of every goroutine the code starts;
    the sender closes a channel; every blocking send and receive sits in a `select` with `ctx.Done()`; a mutex above
    the fields it guards, never held across I/O; typed atomics; no copying a struct that holds a lock; no
    package-level mutable state. `go-jobs.md`: one owner per loop, the interval clamped and jittered, `Ticker`
    stopped, the failure or panic of one run never ends the loop, once per cluster (an advisory lock on a dedicated
    connection that is released or dropped, or a lease row behind PgBouncer), items idempotent and consumers
    deduplicate on the id, a run stopped by the signal is not an error. `go-api.md`: `net/http/pprof` never on the
    public server, never `http.ListenAndServe(addr, nil)`. `go-lint.md`: `go vet`'s `copylocks`, `lostcancel`
    and `waitgroup` analyzers stay on. `go-tests.md`: a fake a goroutine writes uses a mutex or an atomic;
    `-race -shuffle=on` is the gate; cleanup that needs a context uses `context.WithoutCancel(t.Context())`.
  - **For R3 (the Docker template).** The runtime does not read the container's memory limit: the template sets
    `GOMEMLIMIT` to about 90% of it explicitly. `GOMAXPROCS` follows the CPU limit by itself on 1.25 and later
    (rounded up), so no `automaxprocs` and no setting unless the limit is unset. The template names an internal
    debug port that no `EXPOSE`, Service or Ingress publishes.
  - Built but unverified: the lease-row SQL (never run); `go-jobs.md`'s clamp bounds (1 s, 24 h) are this
    module's choice, not measured; the Green Tea gain (the release notes' 10–40%) and PGO's 2–14% (as of 1.22,
    `go.dev/doc/pgo`) were not measured; the `goroutineleak` profile ran on a one-goroutine leak, not on a
    service under load; no session has loaded either skill and no service has been built from them.

### B6 — `money`: the skill, the type and its tests

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/money/SKILL.md` with `references/money-type.md` (the `Money` type and its
table, property and fuzz tests) and `references/decimal-postgres.md` (columns, `sqlc.yaml` overrides, the
`SUM` cast, the wire shapes) holds §5 and is registered in `be-go`. In Docker: the type's tests pass with
`-race`, its statement coverage is ≥ 90%, and a `NUMERIC` value and a `BIGINT` total round-trip through pgx
and sqlc against `postgres:18` without a float.
**Depends on:** B5 (same manifest), B3 (the sqlc setup the overrides extend), B4 (the test form).
**Budget:** ~145k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §5, §7, D13 8k.
- `backend/go/skills/database-code` and `unit-testing` as B3 and B4 left them ~14k.
- shopspring/decimal, `x/text/currency`, the Go spec's integer sections, `math/bits`, `math/big` (1.27's
  `Divide`), pgx `numeric`, sqlc overrides, oapi-codegen extensions ~18k.
- Three files written ~20k; the scratch module, generation and Docker output ~16k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2. Near the target because the type is compiled and proved; the split, if it runs over, is
  `decimal-postgres.md` with its Postgres round trip.

**Gate: own tests.** B1's four scripts, plus §7's Docker runs: the type's tests, its coverage total, and the
Postgres round trip.

- Settle by running: that pgx reads `NUMERIC` into `decimal.Decimal` with no codec module, and what sqlc
  generates for `SUM(bigint)` with and without the cast. If the first is false, record a `D<n>` with what
  works and rewrite §5 rule 11 and B7's prompt.
- The skill's worked examples use figures stated in the text (a fee tier, a three-way split of 100 minor
  units, a JPY amount, a negative refund), and the tests assert those literals.
- **Not in B6:** the rule file and lint rows (B7), the audit rows (B8), money in telemetry (O1).
- **As built (2026-12-17):**
  - Files: `backend/go/skills/money/SKILL.md` (`name: money`, hidden; body 13,263 of 16,000 chars; description 197 of
    200) with `references/money-type.md` (1,492 lines: the type, `moneytest` and every test file verbatim, the
    commands, the mutants) and `references/decimal-postgres.md` (839 lines: the migration, `sqlc.yaml`, the queries,
    the store, the trimmed fixture, the integration tests, the contract with its generated structs, the wire tests).
    The manifest diff is one line: `./backend/go/skills/money` after `performance` in `be-go`'s `skills`
    (`git diff .claude-plugin/marketplace.json`: 1 insertion). B1's scripts: `plugin-surface-check` `OK`,
    `skill-lint | tail -1` `0 findings`, `token-audit --violations-only | tail -2` `1  be-java` (the baseline),
    `pytest tools/test_skill_lint.py -q` `95 passed`, `qa-version-check` `OK`.
  - **The scratch module and its gate**: `/tmp/b6scratch` (outside the repo; `example.com/ledger`, `go 1.27`;
    `shopspring/decimal` v1.6.0, `x/text` v0.45.0, rapid v1.3.0, testify v1.12.1, pgx v5.13.0, goose v3.30.2,
    testcontainers-go v0.45.0; `sqlc` v1.31.1 and `oapi-codegen` v2.9.0 as `tool` directives). `internal/money`
    (seven files, 431 lines), `moneytest`, `internal/ledger` (store, queries, the generated `ledgerdb`),
    `internal/api` (generated structs and wire tests), the trimmed `postgrestest`. `docker run … golang:1.27`:
    `gofmt -l` empty; `go vet ./...` and `go vet -tags integration ./...`; `go test -race -shuffle=on -count=1 ./...`
    `ok` for `internal/api` and `internal/money` (51 tests and 211 passing tests and subtests in `money`); D5's three commands
    over `/internal/money/[a-z]+\.go:` printed `total: (statements) 100.0%` (148 profile lines; the support package is
    left out by name); `go test -race -tags integration -count=1 ./...` `ok  example.com/ledger/internal/ledger 4.87s`
    (15 tests) beside `postgres:18` (18.7); `go mod tidy -diff` and `go tool sqlc diff` clean; the `sqlc/sqlc:1.31.1`
    image's output is identical to `go tool sqlc`'s; `golangci-lint run` (v2.16.0, default linters) `0 issues` with and
    without `--build-tags integration`; the money package on `golang:1.26` (go1.26.12, `GOTOOLCHAIN=local`, `go 1.26`
    line) `ok`. `go test -fuzz FuzzParse -fuzztime 20s`: 1,518,150 executions, no finding.
  - **Asked for in the prompt, answered by running.**
    - *Does pgx read `NUMERIC` into `decimal.Decimal` with no codec module?* **Yes**, and into `decimal.NullDecimal`
      (a `NULL` gives `Valid: false`), and a wide parameter (`12345678901234567890.123456789`) goes out and back intact:
      through `sql.Scanner` and `driver.Valuer`, with no `pgx-shopspring-decimal`. A `NULL` into a plain `Decimal` fails
      with a message that says to use `NullDecimal`; `NaN` is refused. pgx also scans `numeric` into a `float64` if
      the target asks (`0.0125`, no error) and into an `int64` only when the value is whole. So §5 rule 11 stands as
      written on this point.
    - *What sqlc generates for `SUM(bigint)`.* **`int64`, with and without the cast, and with or without `COALESCE`**:
      `SUM(amount_minor)`, `SUM(amount_minor)::bigint` and `COALESCE(SUM(amount_minor), 0)::bigint` all generate
      `(int64, error)`; so does `SUM(rate)` over a `numeric` column, where Postgres returns `numeric` (`pg_typeof` of
      `SUM(bigint)` is `numeric`, of `SUM(int)` `bigint`). The first two compile and fail at run time on no rows
      (`cannot scan NULL into *int64`); `SUM(rate)` fails on a fraction (`cannot convert … to integer`). With rows,
      `SUM(bigint)` into an `int64` works when the total is whole. A `numeric` sum is right only as
      `COALESCE(SUM(rate), 0)::numeric(18,6)`, which generates `decimal.Decimal` (D23).
    - *What `big.Int.Divide` offers on 1.27.* `func (z *Int) Divide(x, y, r *Int, mode RoundingMode) (*Int, *Int)` with
      the modes `Trunc`, `Floor`, `Round` (an alias of `ToNearestEven`: half to even) and `Ceil`; it sets the
      remainder `r = x - y*q` and panics on `y == 0`. Run on `5/2`, `-5/2`, `7/2`, `-7/2`, `5/3`, `-5/3`: `Round` gives
      `2, -2, 4, -4, 2, -2` (ties to even), `Floor` rounds `-5/2` to `-3`. **There is no half away from zero**, which
      is why `DivInt` is written over `uint64` and not on `Divide`.
  - **Settled by running, now in the skill or the references:** a bare `db_type: numeric` is **not** matched by sqlc
    v1.31.1 (`pgtype.Numeric` stays, no warning) and `pg_catalog.numeric` is (the opposite of `timestamptz`, B3);
    `emit_pointers_for_null_types: true` leaves the nullable override as `decimal.NullDecimal`; shopspring `Round` is
    half away (`2.5` → `3`, `-2.5` → `-3`), `RoundBank` half to even (`2.5` → `2`), `DivRound` half away,
    `1.0 == 1.00` is `false` and `Equal` `true`, `Div` by zero panics with `decimal division by 0`, `Div` after
    `DivisionPrecision = 3` gave `0.333` (the global, restored at once), `IntPart()` of `9223372036854775808` is
    `-9223372036854775808`, `NewFromString("1e999999")` is refused by `MaxDecodeExponent` (10,000); Go's `-5 / 3` is
    `-1` and `-5 % 3` is `-2`; `int64(price * 100)` on a variable is `1998` and on the constant `19.99 * 100` is `1999`
    (D18); `currency.ParseISO` accepts `"eur"` and `XXX`, `Kind.Rounding` gives EUR 2, JPY 0, KWD 3 and for
    `currency.Cash` CHF `(2, 5)` and DKK `(2, 50)`; Postgres `round(2.5)`, `round(-2.5)` and `round(0.125, 2)` give
    `3`, `-3`, `0.13`, and a `NUMERIC(18,6)` column stores `0.0000005` as `0.000001`; a `BIGINT` total of
    `9007199254740993 + 2` reads back as `9007199254740995`; oapi-codegen v2.9.0 maps `type: number` to `float32` (a
    `16777217` body becomes `16777216`), `format: double` to `float64`, `integer` without `format` to `int`, and emits
    only the schemas a path uses; `x-go-type: money.Money` on an object schema generates `type Money = money.Money`;
    `x-go-type: '*decimal.Decimal'` on a required property generates a pointer; shopspring's `UnmarshalJSON` reads a
    bare JSON number from its text (`0.1234567890123456789` survives), and a missing required decimal is `0`.
  - Built beyond §5: `DivInt` (rule 4 needs a division that names its mode), `Neg`, `ApplyRate`, `Rounding` (zero
    value invalid), `RequireCurrency`, `Currency.MarshalText` and `UnmarshalText`, and `moneytest` (`Of`, `Parts`,
    `Total`, `Spread`). `Money` refuses `math.MinInt64` (D23). Tests the plan did not list: the shopspring and float
    pins (`shopspring_test.go`), the wire tests, and the sqlc and pgx pins.
  - Found, for B7, B8 and G1, not changed here: `unit-testing`'s selection matrix says amounts are "compared with the
    type's `Equal`": `Money` compares with `==` and `assert.Equal`, `decimal.Decimal` with `Equal`; the money skill
    says so. `persistence`'s sentence about the `pg_catalog.` prefix not matching is true for `timestamptz` only; a
    reader could generalise it, and `numeric` needs the prefix. B7 and B8 prompts carry the new rows (D23).
  - Built but unverified: `numeric[]` into `[]decimal.Decimal`, `CopyFrom` and `pgx.Batch` with a decimal, `UNNEST` over
    decimals; the `x-go-type: '*decimal.Decimal'` form through oapi-codegen's strict server (only the models were
    generated and decoded); the `Schedule.Fee` sketch in `SKILL.md` (it names a project type and is not compiled); a
    Postgres below 18.7; the type on a `go` line below 1.26; Gremlins over the type; no session has loaded `money` and
    no service has used it.

### B7 — `/be-go:rules` installs nine rule files, and the reviewer reads them

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/rules/SKILL.md` and §3's nine rule files exist;
`backend/go/skills/code-review/SKILL.md` (`name: conventions-review`) reads them as its checklist; both skills
are registered in `be-go`. The `.golangci.yml` in `go-lint.md` passes `golangci-lint config verify` and runs
over B2–B6's scratch code in Docker.
**Depends on:** B6 (same manifest; the rule files restate, as rules, what B1–B6 teach).
**Budget:** ~150k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3 (the rule-file table), §4.8, §5, D3, D5, D9, D10, D12 10k.
- `backend/dotnet/skills/rules/` (9 files) and `backend/dotnet/skills/code-review/SKILL.md` as the shape ~24k.
- `backend/go/skills/*/SKILL.md` "Rules" sections as B1–B6 left them ~14k.
- The golangci-lint v2 configuration reference and the settings of the linters in §4.8 ~12k.
- Eleven files written ~26k; lint output 6k. The manifest script 3k. Gate read-back 10k.
- Churn ×1.2. At the target; the split, if it runs over, is `conventions-review` as B7b.

**Gate: own tests.** B1's four scripts, plus
`for f in backend/go/skills/rules/go*.md; do head -12 "$f"; done | grep -c '^paths:'` prints `9`, and the
lint config verified and run in Docker.

- `rules/SKILL.md` follows `backend/dotnet/skills/rules/SKILL.md` step for step. Step 5, fitting the paths,
  finds the Go code with:
  - modules: `git ls-files -- '*go.mod'`
  - entry points: `git grep -l 'func main()' -- '*.go'`
  - handlers: `git grep -l -e 'chi\.' -e 'http.Handler' -- '*.go'`
  - persistence: `git ls-files -- '*sqlc.yaml' '*/migrations/*.sql'`, `git grep -l 'pgxpool' -- '*.go'`
  - background work: `git grep -l -e 'errgroup' -e 'time.NewTicker' -- '*.go'`
  - money: `git grep -l -e 'shopspring/decimal' -e '/internal/money' -- '*.go'`
  - lint config: `git ls-files -- '*.golangci.y*ml'`
- Its opening paragraph says why `go.md` matches every `.go` file (D12), in place of `be-dotnet`'s paragraph
  about `*.cs` being shared.
- `go-lint.md`: §4.8's table as "Enforced by the build", then the `.golangci.yml` (`version: "2"`) a project
  copies, as a fenced block. A linter goes in only if it exists in the pinned version;
  `sqlclosecheck` and `rowserrcheck` only if their docs say they see pgx v5 rows.
- `go-tests.md` holds D3, D5, D9 and D10 as rules, word for word with the decisions. `go-money.md` holds §5's
  thirteen rules, each with its severity (float money is a blocker).
- `conventions-review`: "the checklist is the rule file", the project's copies first; walk order for Go:
  error handling, goroutine ownership and `context`, authorization and row ownership, money, persistence,
  the rest.
- **Not in B7:** telemetry rules. They stay in the observability skills, as in `.NET`.
- **As built (2026-12-17):**
  - Files: `backend/go/skills/rules/SKILL.md` (`name: rules`, front door, no `disable-model-invocation`; step for
    step `be-dotnet`'s, with D12's paragraph and the plan's `git ls-files` and `git grep` lists in step 5, and step 8
    reading `.golangci.yml`), the nine rule files `go.md` (11.4k), `go-api.md`, `go-config.md`, `go-contracts.md`,
    `go-jobs.md`, `go-lint.md` (11.5k), `go-money.md`, `go-persistence.md`, `go-tests.md`, and
    `backend/go/skills/code-review/SKILL.md` (`name: conventions-review`, hidden, description 190 of 200, walk order
    error handling, goroutine ownership and `context`, authorization and row ownership, money, persistence, the
    rest). The manifest diff is two lines: `./backend/go/skills/rules` and `./backend/go/skills/code-review` after
    `money` in `be-go`'s `skills` (`git diff --stat .claude-plugin/marketplace.json`: 2 insertions).
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline; the reviewer's first description was 204 of 200 and was cut to 190);
    `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`;
    `for f in backend/go/skills/rules/go*.md; do head -12 "$f"; done | grep -c '^paths:'` prints `9`.
  - **The lint config** (`go-lint.md`, extracted from the markdown and byte-identical to the file that was run):
    `docker run --rm -v "$S":/w -w /w golangci/golangci-lint:v2.16.0 sh -c 'golangci-lint config verify && golangci-lint run ./...'`
    in `/tmp/b7scratch` (outside the repo; `example.com/lintcheck`, `go 1.27`, shopspring v1.6.0, pgx v5.13.0, otel
    v1.48.0, testify v1.12.1): `config verify` printed nothing and exited 0; the run reported 21 issues over
    `internal/hostile`, one per ban, each on its own line: `fmt.Println`, `fmt.Printf`, `os.Getenv`, `os.LookupEnv`,
    `log.Fatal`, `log.Fatalf`, `os.Exit`, `http.DefaultClient`, `http.Get`, `http.Head`, `http.Post`,
    `decimal.NewFromFloat`, `NewFromFloat32`, `NewFromFloatWithExponent`, `InexactFloat64`, `Float64`, `IntPart`, `Div`,
    `time.Sleep` in a test, plus `depguard` on `log` and `reassign` on `decimal.DivisionPrecision` (`http.PostForm` shares
    `Post`'s pattern and was not provoked on its own). `cmd/app` (print,
    `os.Getenv`, `log.Fatal`, `os.Exit`) and `internal/config` (`os.Getenv`, `os.LookupEnv`) came back clean, a
    non-test `time.Sleep` and a test's `decimal.NewFromFloat` are not reported, and `golangci-lint fmt --diff` printed
    nothing on the clean files. A second package fired `depguard` (`io/ioutil`, `math/rand`), `errorlint`, `exhaustive`,
    `gochecknoglobals`, `gochecknoinits`, `gosec`, `govet` (`copylocks`, `waitgroup`), `ireturn`, `musttag`, `noctx`,
    `nolintlint`, `recvcheck`, `sloglint`, `spancheck`, `testifylint`, `testpackage` (on an `export_test.go`),
    `thelper`, `unused`, `usetesting`, `containedctx`, `contextcheck`, `durationcheck`, `fatcontext`, `nilerr` and
    `nilnil`. In the table and not provoked (each is in `golangci-lint linters` on v2.16.0): `bodyclose` (it fired on
    an unclosed `http.Get` body), `tparallel`, `copyloopvar`, `unparam` (it fired on B2's test helper), `gocritic`,
    `errcheck` (it fired on B2).
  - **`rowserrcheck` goes in, `sqlclosecheck` stays out (checked by running).** With `packages:
    [github.com/jackc/pgx/v5]`, `rowserrcheck` reported `rows.Err must be checked` on two pgx v5 loops and nothing on
    the loop that checks it or on `pgx.CollectRows`; with no `packages` it reported nothing. `sqlclosecheck` reported
    nothing on a function that never closed a pgx v5 `Rows`, with `uniq-by-line` off, so it does not see them
    whatever its description says. `forbidigo`'s `analyze-types` matched the method form `decimal.Decimal.Div` with a
    `pkg:` pin, as the plan expected.
  - **Run over B2–B6's scratch code** (`/tmp/b2scratch` … `/tmp/b6scratch`, copied config, `golangci-lint run -c`):
    37 findings, none a lint-config fault, and the skills' code is not changed here. B2 11: `errcheck` on
    `response.Body.Close` (`inventory/client.go:53`), `errorlint` twice (`httpapi/problem.go:113`, `router.go:78`),
    `noctx` on `net.Listen` and `Client.Get`, `http.Get` in `main_test.go`, `testifylint`, `thelper` three times (the token closures in the
    table rows of `router_test.go`, which take a `*testing.T` and never call `t.Helper()`). B3 2: `FirstPage` as a package `var`, `empty`. B4 5: the `-update` flag as a package `var`,
    `gosec` G301, G304 and G306 in `goldentest`, `require-error`. B5 8: `time.Sleep` three times in tests,
    `os.Getenv` in `pgfixture`, `G404` on the jitter, `noctx` on `net.Listen` twice, a `thelper` miss. B6 11: `exhaustive`
    on `rounding.go:23` (a switch with a default that does not name `TowardZero`), `G115` six times (each a
    range-checked conversion in `allocate.go`, `decimal.go`, `money.go`), `testifylint` four times (the float pins in
    `wire_test.go` and `store_integration_test.go`, which assert a float on purpose). **For G1, not changed here:**
    each needs a fix or a `//nolint:<linter> // <reason>`; B4's `-update` flag is the sanctioned package `var` of a
    test binary, which the config excludes only in `_test.go` files, so `goldentest` (a non-test file) needs the
    directive.
  - **Tuned after the first run on that code, and in `go-lint.md`'s wiring bullets:** `thelper.tb.name: false`
    (`t testing.TB` is how the skills name it); `os.Exit` allowed in `_test.go` files (`TestMain`); `gochecknoglobals`,
    `gosec` and `unparam` off in `_test.go` files; `ireturn` ignores `…ResponseObject)`, because the generated
    `StrictServerInterface` demands the interface (D14). `golangci-lint` reports one issue per line by default, so the
    run that proved each ban put each violation on its own line; the bullet says so.
  - **Decided here, for B4's open question:** a harness is a fixture, not a banned helper. `go-tests.md` says a
    fixture is an object named for its role (`harness`, `stockServer`, `scriptedTransport`, `fakeLocker`) whose methods
    are infrastructure and may branch, and a free function that drives the app or builds data is not one (*minor*).
    B2's `newHarness` and `h.do` pass; `decodeProblem` and the three table-row closures `thelper` flags are G1's to
    reshape or justify. D24 records the four plan lines that did not hold and the harness decision.
  - Built but unverified: `golangci-lint` was not run over a real project with the config (only the scratch module and
    B2–B6's code); `tparallel`, `copyloopvar` and `gocritic` were not provoked; `go-money.md`, `go-tests.md` and the
    others restate B1–B6's skills and were not run against code; `govulncheck` v1.11.0 ran on the scratch module and
    printed `No vulnerabilities found.`, but not on a service; the `gopls` `buildFlags` mention is from the
    persistence skill, not run; no session has loaded `rules` or `conventions-review`, and `/be-go:rules` has not
    been run on a project.

### B8 — `/be-go:audit` sweeps a Go service against the rules

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/standards-audit/SKILL.md`, its
`references/conformance-checklist.md` and `backend/go/commands/audit.md` exist and are registered in `be-go`.
Every rule in B7's nine files has a checklist row with a "find it with" command.
**Depends on:** B7 (same manifest; one checklist row per rule).
**Budget:** ~110k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, §5 5k.
- `backend/dotnet/skills/standards-audit/` with its checklist and `commands/audit.md` as the shape ~22k.
- `engineering/standards-audit-engine/SKILL.md` 8k.
- B7's nine rule files ~10k.
- Three files written ~18k. The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts.

- The checklist's sections are Go's: build health and version lane, errors, concurrency and `context`,
  state and zero values, layering and module boundaries, persistence, API, contracts, jobs, money, tests,
  config, lint. Each "find it with" is a `git grep`, a `go vet` or linter run, or a file to read.
- **Not in B8:** the two observability invariants' rows are written here but cite O1's skills by path; O1
  corrects them if a name differs.
- **As built (2026-12-17):**
  - Files: `backend/go/skills/standards-audit/SKILL.md` (`name: standards-audit`, hidden, description 185 of 200;
    be-dotnet's skill step for step: engine first, the fence table with `conventions-review`, `qa-dotnet:standards-audit`,
    `qa-security`, `data-architect` and the `be-go` agent as the one who fixes, a Go Step 0 that records the `go` and
    `toolchain` line per module, and an applicability table), `references/conformance-checklist.md` (86.7k, 268 rows in
    sections A–O, `| # | Check | Violation looks like | Find it with | Sev |`) and `backend/go/commands/audit.md`
    (`disable-model-invocation: true`, be-dotnet's command pointed at this skill, report
    `docs/audits/<NNN>-be-go-conformance-r<N>.md`). The manifest diff is three lines:
    `./backend/go/skills/standards-audit` after `code-review` in `be-go`'s `skills`, and `./backend/go/commands/audit.md`
    in its `commands` (`git diff --stat .claude-plugin/marketplace.json`: 3 insertions, 1 deletion for the comma).
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings` (the first run said `R9`: the contents list
    must repeat each `##` heading text, so the section name carries no backticks); `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`.
  - **Every rule has a row.** Checked file by file against B7's nine: `go.md` A–E, N, O (and F28, H9); `go-persistence.md`
    F, with its money columns in J2, J3, J18–J20; `go-api.md` G; `go-contracts.md` H, its money on the wire in J21–J24;
    `go-jobs.md` I; `go-money.md` J1–J32 (thirteen rules, the three traps, the six test bullets, the build-enforced
    rows in M4, M13, M14, M16); `go-tests.md` K, with the lanes in F29–F32; `go-config.md` L; `go-lint.md` M (one row per
    "Enforced by the build" row and per module-hygiene bullet). The sources the prompt named are in: C9 `go func(` with
    an owner file check, C2 `ctx context.Context` on a struct field, C6 `WithoutCancel`, C17 and I10
    `time.(Tick|After)(` in a loop, G24 `net/http/pprof` beside a public listener, C4/C14/C19 `go vet` (`lostcancel`,
    `copylocks`, `waitgroup`), C15 `go test -race`; J1 first of the money rows, a blocker; J19 and J20 the `db_type` and
    `SUM(` leads; J21 and J24 the contract rows; M12 `sqlclosecheck` with "none"; M4 the five `reassign` names; M11
    `rowserrcheck` with `packages`; K14 the free-function lead (`^func [a-z]…testing.(T|TB)` with a router or builder in
    the next lines, D24 point 5). The two observability invariants are N10 and N11; N1 and the owning-skills line cite
    `observability/opentelemetry-go` and `observability/structured-logging-go` by path, in backticks and not as links,
    because O1 writes them after this task.
  - **Leads were run, not only written.** `python3 -I /tmp/b8scratch/run_spans.py` ran all 341 `git …` leads in this
    repository (which holds no Go code) with `<prod>` and `<test>` expanded: 0 errors. It found five rows whose option
    came after the pattern (`git grep -nE 'x' -A3 --` reads `-A3` as a revision) and one with a trailing `||` that is an
    empty sub-expression; each is fixed. J20's pipe, C9's two commands and J19's `db_type` lead ran with `--no-index`
    on a scratch tree and hit the lines they should and none they should not.
  - Built but unverified: no audit has been run on a Go project, so no row's hit rate is known and some leads will be noisy
    (D1, D12, D14, K2, K9, K30 are the loosest); every lead marked *opt-in run* (`go vet`, `go test -race`,
    `golangci-lint run --enable-only <linter>`, `govulncheck`, `sqlc diff`, `go generate`) was written from the rule
    files and not executed here; the `git grep -P` rows (D12, O1) need git built with PCRE; no session has loaded
    `standards-audit` or run `/be-go:audit`.

### O1 — Go telemetry: `observability-engineer-go`, `opentelemetry`, `structured-logging`

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** These files exist and are registered in `be-go`:
- `observability/agents/observability-engineer-go.md`
- `observability/opentelemetry-go/SKILL.md` (`name: opentelemetry`)
- `observability/structured-logging-go/SKILL.md` (`name: structured-logging`)
- `observability/commands/go/observability.md`

The shared `observability/{logs-traces-setup,metrics-setup,queries,dashboards}` skills are registered in `be-go`
as they are in `be-dotnet`, and `logs-traces-setup`'s derived-field table has a Go row. The SDK setup, the log
handler and one test reading a span and a metric compile and pass in Docker.
**Depends on:** B8 (same manifest; the agent points at B7's rule files and B8's checklist rows).
**Budget:** ~135k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, §4.7, §7, D15 6k.
- `observability-engineer-dotnet.md`, `opentelemetry-dotnet`, `structured-logging-dotnet`, the `.NET`
  observability command, and the Rust pair for a stdout-JSON lane ~24k.
- `observability/logs-traces-setup/SKILL.md` lines 275–295 2k.
- The OTel Go SDK, otelhttp, otelpgx and `log/slog` docs ~14k.
- Four files written and one edited ~18k; Docker output ~8k.
- The manifest script 3k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §7's Docker run.

- Settle what `otelhttp` names a span under chi v5.5 and how the route pattern gets there; As built records it.
- The trace-id field is `trace_id`. Add the Go row to `logs-traces-setup`'s table, and check the derived-field
  regex there already matches it.
- The agent mirrors `observability-engineer-dotnet.md`: it owns the telemetry base (SDK, exporters, the local
  Grafana stack in `deploy/local/`), and `be-go` adds signals onto it.
- **Not in O1:** routing (R1).
- **As built (2026-12-17):**
  - Files: `observability/agents/observability-engineer-go.md` (8.6k chars, description 330 of 360, Steps and Report as
    the lint wants them), `observability/opentelemetry-go/SKILL.md` (`name: opentelemetry`, hidden, body 15,864 of 16,000,
    description 197 of 200), its `references/telemetry-module.md` (13 files of the scratch module, each checked equal to
    the module that ran; not in the deliverable list, added because the skill's body is already at its 16,000-char budget),
    `observability/structured-logging-go/SKILL.md` (`name: structured-logging`, hidden, body 11.9k, description 193) and
    `observability/commands/go/observability.md`. `logs-traces-setup/SKILL.md`: `:283` "four" is "five", and the Go row is
    `:291` (`trace_id`, with the nested-under-`WithGroup` case said in the cell). The manifest diff is `be-go` only
    (`git diff --shortstat`: 11 insertions, 3 deletions for commas): the six observability skills after
    `./backend/_shared/code-review`, the command and the agent; 27 plugins; §8's manifest script prints `OK`. `be-go`'s
    description is untouched (M1 writes it).
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`. The scratch
    module (`/tmp/o1scratch`, `example.com/shop`, `golang:1.27` = go1.27.5, `go vet ./... && go test -race
    -shuffle=on -count=1 ./...`): `ok` in `httpapi`, `orders`, `outbound`, `telemetry` (24 tests); `-count=3` also `ok`;
    `go mod tidy -diff` clean; 90.8% of statements over those four packages (the misses are the SDK constructors'
    error returns: an instrument or exporter that fails on invalid input). `golangci-lint` v2.16.0 with `go-lint.md`'s
    `.golangci.yml`: `0 issues` over the shipped files (its first run found two: `contextcheck` on a closure that called
    `r.Context()`, and `sloglint` wanting `slog.DiscardHandler`; both fixed). The built binary, `SIGTERM`ed, exits `0`.
  - **Settled: what `otelhttp` names a span under chi v5.5.0, and how the route gets there.** chi v5.5.0 never sets
    `http.Request.Pattern` (no assignment in `mux.go`; only `Context.RoutePattern()` on the route context), and otelhttp
    v0.73.0 reads the route from `Request.Pattern`. Run bare, `GET /orders/42` is the span `GET` (the method alone), with
    only `url.path=/orders/42` as an attribute and **no `http.route` on the span or on `http.server.request.duration`**;
    an unknown method is `HTTP` with `http.request.method=_OTHER`. contrib v1.48.0 added `otelhttp.RouteMiddleware` and
    `WithRouteTracking()` for a router that copies the request. With `otelhttp.RouteMiddleware` first in chi's `Use`, a
    6-line `chiPattern` after it that sets `r.Pattern = chi.RouteContext(r.Context()).RoutePattern()` in a `defer` after
    `next`, and `WithRouteTracking()` on the handler, the span is `GET /orders/{id}` with `http.route=/orders/{id}`, the
    same `http.route` is on the duration metric, a subrouter gives `GET /v1/customers/{customerID}/orders`, and a 404 is
    `GET` with no route (six `httpapi` tests). `Request.Pattern` is set after the router returns, so the two middlewares
    must be in that order (D26).
  - Read for the later tasks: **versions for M1's `CLAUDE.md`** (all `proxy.golang.org`, 2026-12-17): `go.opentelemetry.io/otel`
    and its `sdk`, `sdk/metric`, OTLP gRPC exporters v1.48.0 (2026-12-03); contrib release **v1.48.0** (2026-12-05, its title
    `v1.48.0/v2.7.0/v0.73.0/v0.39.0/v0.28.0/v0.21.1/v0.17.1/v0.20.0`): `otelhttp` and `instrumentation/runtime` v0.73.0,
    `bridges/otelslog` v0.21.1, `exporters/autoexport` v0.73.0; `exaring/otelpgx` v0.14.0 (2026-12-03). All need `go 1.26`
    (`otelpgx` 1.25, `chi` 1.24), so a project on an older line pins the last release that fits instead of letting `go get`
    raise it. **§4.7's "traces, metrics and logs are all stable" holds** (the `opentelemetry.io/docs/languages/go` status
    table; `otel/log` and `otel/sdk/log` are v1.48.0), but the OTLP log exporters are still v0.24.0.
  - Found by running it, now in the skills: the global propagator is a no-op until `SetTextMapPropagator` (the doc says so;
    the `Setup` test reads the three fields); the SDK default sampler is `parentbased_always_on` (`sdk/trace/doc.go`);
    `resource.Default()` is computed once per process and falls back to `unknown_service:<binary>`; the SDK's error
    handler prints text through `log` until replaced (D26); with no span in the context `otelpgx` creates no span, against
    `postgres:18`, and with one it emits `connect`, `pool.acquire` and a `SELECT` child of the caller's span, with
    `db.query.text` and no parameters; its pool metrics are `pgxpool.acquires`, `acquire_duration`, `acquired_connections`,
    `idle_connections`, `max_connections` and eight more, and the tracer adds `db.client.operation.duration`; runtime
    metrics are `go.memory.used`, `go.memory.allocated`, `go.memory.allocations`, `go.memory.gc.goal`,
    `go.goroutine.count`, `go.processor.limit`, `go.config.gogc`; a metric recorded under a sampled span carries an
    exemplar (`trace_based` is the default filter), so `metricdatatest.AssertEqual` needs `IgnoreExemplars()`;
    `WithGroup` nests `trace_id` under the group while the Loki regex still matches the raw line; `slog.NewLogLogger`
    on `http.Server.ErrorLog` turns a recovered handler panic into one JSON `ERROR` line.
  - **B8's checklist, section N:** the two skills are cited by path already; rows N8, N9 and N11 differ from the skills
    and are corrected. N8 adds "with a constant description" and a lead for `SetStatus(codes.Error, err.Error())`; N9
    becomes "span name and `http.route` are the route pattern ... never the raw path", with the `otelhttp.NewHandler`
    against `RouteMiddleware`/`WithRouteTracking` lead; N11 adds "the endpoint comes from `OTEL_EXPORTER_OTLP_ENDPOINT`,
    never code". N10 and N11 stay the two invariants. `python3 -I /tmp/b8scratch/run_spans.py` over the checklist:
    344 commands, 0 errors (B8's 341 plus these three); `check_rows.py`: 268 rows, 0 bad. The N8 lead hit a planted
    `err.Error()` status; the N9 pair lists `router.go` for `NewHandler` and `route.go` for the middleware, so a project with
    only the first is the finding.
  - Built but unverified: `Setup` with export on has reached no real Collector (only the failure path ran, with a
    500 ms flush); `deploy/local/` and the Collector config are written by the project's telemetry-base task, not here;
    no session has loaded `observability-engineer-go` or run `/be-go:observability`; the `otelslog` plus
    `slog.NewMultiHandler` pairing, `OTEL_GO_X_RUNTIME_METRICS_OPTIN`'s metric names and the Alloy-added `level` label are
    from release notes and docs, not run; the module ran on go1.27.5 only, not 1.26; the three `otelpgx` tests need a
    database and are not shipped (`go-lint.md` bans `os.Getenv` in tests; `persistence` owns the integration lane).
    `observability/dashboards/SKILL.md:78` still says "The three stacks emit different field names (dotnet `TraceId` ·
    java/node `trace_id`)": it predates this plan and was not asked for, so it is a follow-up for G1's Status.

### R1 — Every routing reference names `be-go` beside `be-dotnet`, and `be-python` as frozen

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every R1 row of §6 holds. With M1's four files left out (`README.md`, `CLAUDE.md`,
`CONTRIBUTING.md`, `docs/skills-catalog.md`), §8's second and third `git grep` print nothing, and every line
the first prints is a non-routing mention listed in R1's As built. `plan-format.md` has a Go coverage row and a
Go gate example. B1's gate passes.
**Depends on:** O1 (every agent it routes to exists).
**Budget:** ~125k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6 (R1), D5, D9 and 019 §4's rule 7k.
- The `git grep` hits and their surrounding paragraphs, about 20 files ~40k.
- `plan-format.md` §4–§5 12k.
- About 16 files edited ~14k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §8's first three `git grep` lines with
`':!README.md' ':!CLAUDE.md' ':!CONTRIBUTING.md' ':!docs/skills-catalog.md'` added to the array, and
`python3 tools/qa-version-check.py`. G1 runs them over everything.

- Edit each hit by hand. The sentence around each one changes, so a script cannot do the rewrite (019 §7).
- The plan-format coverage row is D5's three commands, and the sentence beside the Swift and Rust line-floor
  cases names Go's statement floor.
- **Not in R1:** files under `qa/` (R2) and the Go build content in `devops/` (R3); README, catalog and the
  rest of `CLAUDE.md` (M1).
- **As built (2026-12-17):**
  - Every R1 row of §6 holds, edited by hand: `solution-blueprint/SKILL.md:112,118,125` (Backend `be-dotnet` · `be-go`;
    Observability `observability-engineer-dotnet` · `-go`; the frozen-lane line adds `be-python` and the three frozen
    `observability-engineer-*`), `writing-plans/SKILL.md:137-138` and `plan-format.md:138` (`be-go` in the agent list,
    `be-python` beside `be-node` among frozen agents), `data/redis/references/operations.md:97`,
    `data/mongodb/references/performance.md:94`, `devops/cloud-posture/SKILL.md:199`,
    `devops/container-runtime-security/references/falco.md:175`, `devops/infra-controls-validation/SKILL.md:34,149,209`
    and `references/monitoring-and-pipeline.md:140` (`observability-engineer-<stack>` (`dotnet` or `go`)),
    `desktop/_shared/observability/references/windows.md:91`, `devops/rules/docker.md:13`,
    `ai-development/python/agents/ai-python.md:3,44` (frozen `be-python`, "on a project that still uses one"),
    `backend/dotnet/agents/be-dotnet.md` Boundaries (`be-go` is the peer backend), `CLAUDE.md:304` (D9's fence and
    D3's exception; the rest of `CLAUDE.md` is M1's).
  - Beyond the rows, found by reading each hit's paragraph and the `be-dotnet`-only lists: `devops/rules/SKILL.md:37`,
    `ai-development/python/skills/rules/SKILL.md:30` and `rules/ai-python.md:10` (the upload worker is a frozen
    `be-python` project's), and `ai-development/{python,typescript}/agents/*.md` "service backends" peer line
    (`be-dotnet` or `be-go`).
  - `plan-format.md`: a Go example in the filtered-command list (`go build ./internal/orders/...`,
    `go test -race ./internal/orders/...`), a `Go — go test -cover` coverage row (`go test -race -covermode=atomic
    -coverprofile=cover.out ./...`, the `head -1`/`grep -E '/internal/orders/(quantity|order)\.go:'` filter with the D21
    pattern, `go tool cover -func=changed.out | tail -1` → `total: (statements)`; 80% of statements, 90% for money,
    authorization and deletion; no `-coverpkg`, no `-tags integration`), and a sentence naming the line floor
    (Swift, Rust without nightly) and the statement floor (Go).
  - Non-routing mentions §8's first grep still prints: **none** — every remaining `be-python` line outside M1's four
    files and the never-rewritten folders says "frozen" or "still uses". Left as they are on purpose:
    `prompts-section-template.md`, `agent-orientation-cache/references/file-template.md`, `example-skeleton.md`,
    `system-plan-format.md` (worked examples using `be-dotnet`), `plan-format.md`'s `be-node` worked example,
    `engineering/standards-audit-engine/SKILL.md:50` (a list of example plugin names), and `tooling/skills/{cli,mcp}-builder`
    (`be-java` named as frozen).
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`; §8's three
    `git grep` lines with M1's four files left out print nothing.
  - Built but unverified: no session has loaded the edited agents.

### R2 — `qa-dotnet` starts and drives a service that is not .NET

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every R2 row of §6 holds.
`qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md` exists and is linked from
`api-project-setup/SKILL.md`, `db-testing/testcontainers/SKILL.md` and `qa/dotnet/agents/qa-api-dotnet.md`.
Its fixture compiles with `dotnet build` in a scratch project. B1's gate passes.
**Depends on:** R1 (the fence in `CLAUDE.md` it cites).
**Budget:** ~115k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6 (R2), D2, D3, D11 6k.
- `api-project-setup/SKILL.md`, `db-testing/testcontainers/SKILL.md`, `time-and-concurrency-testing/SKILL.md`,
  `qa-api-dotnet.md`, `qa/dotnet/skills/standards-audit/SKILL.md` ~34k.
- Testcontainers for .NET docs (`ContainerBuilder`, networks, wait strategies) 8k.
- One file written and seven edited ~16k; build output 6k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, `python3 tools/qa-version-check.py`, and `dotnet build` of the fixture
in a scratch project (`-p:AspectInjector_Enabled=false` if it references Allure.NUnit).

- The reference is black-box: nothing Go-specific beyond the image or binary. Package versions are the ones
  `tools/qa-version-check.py` pins.
- **Not in R2:** any change to how a .NET service is hosted in tests.
- **As built (2026-12-17):**
  - Every R2 row of §6 holds, edited by hand. New: `qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md`
    (494 lines, nine-step table, five fixture classes in `TestCore/Hosting/`: `ServiceHost`, `ServiceHostFixture`,
    `ServiceHostOptions`, `ServiceEndpoints`, `ExitedSuccessfully`, plus `ServiceProcess` for a host without Docker, and
    the table of what a black-box suite cannot do and who does it). Linked from `api-project-setup/SKILL.md` (after
    the `appsettings.json` line that sets `API_BASE_URL`), `db-testing/testcontainers/SKILL.md` (new `### A service that
    is not .NET`, before the SQL Server variant) and `qa/dotnet/agents/qa-api-dotnet.md:37`. Edited: `qa-api-dotnet.md:37,45`
    (the backend agent, `be-dotnet` or `be-go`), `time-and-concurrency-testing/SKILL.md` (Inputs item 2, the seam
    order, the three hook requests and both Hard rules naming the backend agent, and the `be-go` `synctest` deferral),
    `standards-audit/SKILL.md:17,60`, `references/conformance-checklist.md:23` and `commands/audit.md:15`
    (`be-go:standards-audit` beside `be-dotnet:standards-audit`).
  - The fixture was built in a scratch project (`/tmp`, net10.0, NUnit 4.3.2, RestSharp 112.1.0, Allure.NUnit 2.15.0,
    Testcontainers and `Testcontainers.PostgreSql` 4.16.0, WireMock.Net 2.36.0, `TreatWarningsAsErrors`):
    `dotnet build -p:AspectInjector_Enabled=false` → `Build succeeded`, 0 warnings. It also **ran** against a fake
    service image (busybox: a migrate verb that checks the `db` alias and calls the WireMock stub through
    `host.testcontainers.internal`, an `httpd` readiness path): 2 tests passed (health through `API_BASE_URL`, a query
    through `DatabaseConnectionString`); a migration exiting `4` failed the setup at once with the exit code (D27); a
    failed test's `[TearDown]` attached the logs without error; the `ServiceProcess` variant passed against `python3 -m
    http.server`. The reference's code blocks are the scratch files byte for byte.
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`.
  - Built but unverified: no real Go image was started (the fake image stands in for one); `Allure` attachments were
    written but no report was generated; `time-and-concurrency-testing`'s Go deferral points at `be-go`'s `unit-testing`
    `synctest` text, which no session has loaded. Not done, by the task's own rule: a commit (the queue commits).

### R3 — `devops` builds, images and pipes a Go service

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every R3 row of §6 holds: a Go template in `devops/docker/SKILL.md` and a Go job block in each
of `devops/github-actions/SKILL.md`, `devops/gitlab-ci/SKILL.md` and `devops/azure-pipelines/SKILL.md`. The
Dockerfile builds a scratch copy of B2's skeleton with `docker build`, and the image runs as a non-root user.
**Depends on:** R2 (runs after it; the pipeline's integration job is the lane R2's suite and B3's tests use).
**Budget:** ~130k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6 (R3), §4.6 4k.
- The four devops skills' per-stack sections and `aws-deployment`'s stack table ~40k.
- The official Go image, distroless, `actions/setup-go`, golangci-lint's CI docs ~12k.
- Five files edited ~14k; build output 6k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus `docker build` of the Go template over a scratch copy of the
skeleton, and `docker run --rm <image> id -u` printing a non-zero uid or the image's entrypoint refusing a
shell.

- Rebuild the skeleton from `backend/go/skills/pattern-writer/SKILL.md` in the scratchpad; B2's scratch
  module is gone.
- Each block sits beside the `.NET` one under the same heading, in that skill's own format.
- **Not in R3:** a Go section in the frozen-stack blocks' place: Java and Node blocks stay as they are.

- **As built (2026-12-17):**
  - Every R3 row of §6 holds, edited by hand: `devops/docker/SKILL.md:85` (`### Go`, beside the .NET block; the
    description, intro, Version policy line, Inputs item 1, the size-budget row and Generation step 2 name Go),
    `devops/github-actions/SKILL.md:89`, `devops/gitlab-ci/SKILL.md:88`, `devops/azure-pipelines/SKILL.md:119`
    (each under "Per-stack build/test jobs", after .NET; the intro, Version policy and Inputs lines name Go) and
    `devops/aws-deployment/SKILL.md:16` ("Go 1.27 (1.26 supported)" beside .NET). The Java and Node blocks are
    untouched. `devops/docker/SKILL.md` is 16,000 chars or under again: it grew past the body budget and the Go
    notes were compressed to fit, no reference file added.
  - **The Dockerfile, built and run.** The template's text, extracted from the skill, built with `docker build
    --no-cache -t be-go-scratch` over a scratch copy of B2's skeleton (rebuilt from `service-skeleton.md`'s set-up
    commands on `golang:1.27-trixie`, `go 1.27.5`, plus B3's two migrations and `embed.go`): `docker image inspect
    --format '{{.Config.User}}'` → `65532:65532`; size 9,129,743 bytes. Run with `--memory=512m`: the container
    answers `GET /health/live` `204`, `docker top` shows uid `65532`, the environment holds `GOMEMLIMIT=460MiB`;
    `docker run --entrypoint sh` fails (`"sh": executable file not found`). The goose one-shot from the template
    (`ghcr.io/pressly/goose:v3.30.2`, `postgres:18` on a Docker network) applied both migrations and ignored
    `embed.go`: `goose: successfully migrated database to version: 2`. The plan's `docker run --rm <image> id -u`
    cannot run (no `id` in the image), so the non-root proof is the inspect line and `docker top`.
  - **The CI commands, run** in Docker over the same scratch module (`golang:1.27-trixie`, a `git init` copy):
    `go mod tidy -diff`, `go generate ./...` then `git diff --exit-code`, `go vet ./...` and `go test -race
    -shuffle=on ./...` pass; `go run golang.org/x/vuln/cmd/govulncheck@v1.11.0 ./...` → "Your code is affected by 0
    vulnerabilities"; gotestsum v1.13.0 wrote the JUnit file (21 tests); the `go.mod` guard (`awk` → `1.27`) and
    the Azure `##vso[task.setvariable]` line printed `1.27`; `golangci/golangci-lint:v2.16.0` (built with go1.27.4)
    ran, wrote the code-climate file, and reports **one** `errcheck` finding on B2's skeleton
    (`internal/inventory/client.go:53`, `defer response.Body.Close()`) with default linters: B7's config, not these
    skills, decides it, and G1's sweep already counts the skeleton among its findings. The YAML blocks parse
    (`yaml.safe_load`); none ran on a GitHub, GitLab or Azure runner. `sqlc diff` was not run (the scratch module has
    no `sqlc.yaml`; B3 ran it). The integration command is B3's (`go test -race -tags integration -count=1 ./...`,
    31 tests on `postgres:18` from inside a `golang` container with only the socket mounted); the GitLab `docker:29-dind`
    service is testcontainers-go's documented setup, unrun.
  - Read and cited (2026-12-17): `golang` image tags (`1.27-trixie` go1.27.5, `1.26-trixie` go1.26.12; `GOTOOLCHAIN=local`),
    the distroless `static-debian13` README (`:nonroot` is 65532), `actions/setup-go` v7.1.0 README (`go-version-file`,
    the `toolchain` line, `cache-dependency-path`), `golangci/golangci-lint-action` v9.3.0, golangci-lint v2.16.0,
    govulncheck v1.11.0 (`proxy.golang.org`; exit codes from pkg.go.dev), gotestsum v1.13.0, `GoTool@0` v0.283 source,
    testcontainers-go's GitLab CI page, `docker:29-dind`.
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`.
  - Built but unverified: no pipeline has run on a real runner; the GitLab dind job and the Azure `container:` socket
    note are from the vendors' pages; `GOMEMLIMIT=460MiB` is a default for a 512 MiB limit and the template cannot see
    the real one. Not done: a commit (the queue commits). For M1: `docs/skills-catalog.md:345` says devops is "not
    stack-triplicated" and `:350` lists `docker` without a stack; neither names Go, and neither is wrong.

### M1 — The catalog, README, CONTRIBUTING and `CLAUDE.md` describe Go and the seventh frozen plugin

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:**
- `.claude-plugin/marketplace.json`: `be-go`'s description names what the plugin holds, written from the tree.
- `README.md`:
  - lists `be-go` in the install block and the backend commands table (`/be-go`, `/be-go:audit`,
    `/be-go:observability`);
  - moves `be-python` into "Frozen lanes", with `be-dotnet` or `be-go` as the move-to.
- `docs/skills-catalog.md` lists every `be-go` skill and agent.
- `CLAUDE.md`:
  - "Stack defaults" names Backend as .NET or Go, and moves the Python worker line into the frozen lanes;
  - "Version policy" has D6's Go line and the house stack's majors;
  - "Test runners" adds `go test` + testify;
  - "Code quality rules" and "Test code rules" each gain the one Go sentence D10 and D5 state;
  - "Backend code rules" names money in Go (`int64` minor units, `shopspring/decimal`, never a float) beside
    the fence R1 wrote;
  - the Repository map row for `backend/` reads `be-dotnet` · `be-go`, with `be-python` among the frozen, the
    plugin count is 27 (seven frozen), and the `observability/` row names `be-go`.
- `CONTRIBUTING.md` is checked, and changed only where it lists the backend lanes.

**Depends on:** R3 (describes what B1–R3 built).
**Budget:** ~135k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2, §3, D1, D5, D6, D10, D13 8k.
- `README.md` sections ~25k.
- `docs/skills-catalog.md` backend and observability sections ~12k.
- `CONTRIBUTING.md` 4k. The `be-go` skills' frontmatter and first paragraphs ~8k.
- Edits ~20k. Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four scripts, plus §8's manifest script.

- The "Frozen lanes" section keeps 019's switch steps. `be-python` gets one row.
- Every version written into `CLAUDE.md` is one a B or O task cited in its As built, not a new lookup.
- **Not in M1:** new skill content. A gap found here is a G1 Status follow-up.

- **As built (2026-12-17):**
  - `.claude-plugin/marketplace.json`: `be-go`'s `description` rewritten through a scratchpad script (`json.load`, one
    entry changed, `json.dumps(indent=2)`); `git diff --stat`: 1 insertion, 1 deletion, no other entry touched. It names
    the design decisions, the contract-first skeleton, persistence and the build-tagged Go-internal database tests, unit
    tests and the 80% statement floor, concurrency, performance, money, the nine rule files and `/be-go:rules`,
    `/be-go:audit`, the Go telemetry skills with the shared Grafana skills, the two agents, and "no `qa-go`".
  - `README.md`: 27 plugins; the install block swaps `be-python` for `be-go`; the rules table lists `/be-go:rules` (and
    drops `/be-python:rules`, as `be-java`, `be-node` and `be-rust` were never listed); the `be-python` plugin bullet is
    replaced by a `be-go` bullet; "Frozen lanes" reads seven plugins (`be-python` dated 2026-12-17), keeps 019's four
    switch steps (step 3 gains `/be-go:rules`), and `be-python` has one row; the backend command table has `/be-go`,
    `/be-go:audit` and `/be-go:observability`; 82 command files and 94 registrations (counted from the manifest: 94
    registrations, 82 distinct files); the layout and Status rows name `backend/go/` (10 skills + the agent).
  - `docs/skills-catalog.md`: 27 plugins and seven frozen; `be-go` in the plugin and command tables; a `go` paragraph in
    the Backend catalog with every skill; the Observability catalog names the Go skills and agent (14 skills, where the
    old text said 6); `be-python` marked frozen in three places and the lint-enforcement list names `go-lint.md`.
  - `CLAUDE.md`: the 82-command surface; Backend "Go — 1.27 primary / 1.26 supported"; the Python worker line is now in
    the Frozen lanes bullet (dated `be-python` 2026-12-17); Test runners `go test` + testify; Version policy has the
    `go.mod` detection, D6's Go line (1.27.5 and 1.26.12 from B1's As built, 1.25 out of support since 2026-08-19, the
    `go get` trap) and the house stack's majors (chi v5, pgx v5, sqlc v1.31, goose v3, oapi-codegen v2, OpenTelemetry
    v1.48, `shopspring/decimal` v1.6, testify v1.12, golangci-lint v2), each one a version a B or O task cited, no new
    lookup; Test code rules has D10's Go bullet (`for … t.Run`, `t.Cleanup`, the external `_test` package,
    `-shuffle=on`) and D5's statement floor in the coverage bullet; Backend code rules has a money bullet after R1's
    fence (R1's bullet is untouched); the Repository map reads 27 plugins (seven frozen), `be-dotnet` · `be-go` with
    `be-python` frozen, and `observability/` names `be-go`.
  - `CONTRIBUTING.md` checked and unchanged: it names the `be-*` category and `backend/dotnet/agents/be-dotnet.md` as the
    reference agent, and lists no backend lanes.
  - Gate: `plugin-surface-check` `OK`; `skill-lint | tail -1` `0 findings`; `token-audit --violations-only | tail -2`
    `1  be-java` (the baseline); `pytest tools/test_skill_lint.py -q` `95 passed`; `qa-version-check` `OK`; §8's manifest
    script prints `OK`. §8's first `git grep` prints one line, non-routing and correct: `README.md:145`, the
    `be-python` row of "Frozen lanes" (`docs/skills-catalog.md:568`, a fence line, was marked "the frozen `be-python`"
    and drops out); the next two `git grep` lines print nothing.
  - Not done: a commit (the queue commits). No follow-up for G1 beyond §3's "not verified" rows.

### G1 — The whole sweep, and filing the plan

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every command in §8 passes on the merged tree, and the plan is filed.
**Depends on:** M1.
**Budget:** ~95k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §8 and the As built notes 14k.
- The sweep output ~25k.
- Fixes ~15k.
- The merge ~5k.
- Churn ×1.2.

**Gate (this is the last runnable task, so it runs the whole set once more across the plan, in order):**
the commands in §8.

- Run §8 once. Fix each failure at the narrowest file, rerun only what failed, then run §8 once more.
- Merge `master` into the plan's branch (close-out step 6) when the plan ran on one.
- **Status, when filing.** Name as unverified: that no session has loaded `be-go` or run `/be-go:rules`, that
  no service has been built from the skills, and every row of §3's "not verified" table that a task could not
  settle. The user restarts, types `/be-go`, and installs it in the first Go project.
- **Not in G1:** new content. A finding outside §8 goes into Status as a follow-up.

## Close-out — every task

Before you stop, in this order, in this file. Another task may be running in this working tree:
re-read this file immediately before these edits, and touch only your own task block, your own prompt
block and the line that says which have landed.

1. **As built** — append a dated `**As built (YYYY-MM-DD):**` bullet to your task block: what differed
   from the plan, the ids and names you assigned, what is built but unverified, and the `file:line` or
   command output that proves the deliverable exists. Never edit an earlier note.
2. **Decisions** — where you built something differently from the plan, append a dated `D<n>` to
   `## Decisions` with both readings. A divergence is recorded, never absorbed.
3. **The blocks below yours** — rewrite, in place, every prompt block whose assumptions your work
   changed (a renamed file, a changed signature, a moved gate), and write any block left
   `Blocked on <your id>` from what you now know.
4. **Status** — rewrite the header `**Status:**` line: what is built, what is next, what is built but
   unverified. When a task is running beside you, leave it: the next task that waits for you rewrites it.
5. **Commit the work** — the code, its tests and these plan edits together, on the current branch (under
   Plan Queue, the plan's branch in its worktree; never check out the default branch), adding only your
   own files, by path — never `git add -A`. Your prompt block is still in the plan.
6. **Merge, gate task only** — if you are the task that ran the whole set and this plan runs on its own
   branch, merge the default branch into it now, resolve every conflict by keeping both sides' rows,
   re-run the failing suites if code conflicted, and commit the merge, so the plan merges back cleanly
   and the documentation task after you documents the merged code.
7. **Your own block** — only now delete it, and update the line above the blocks that says which have
   landed, in a follow-up commit of its own: `docs: delete <id>'s prompt (<plan>)`. Do not stop between
   the two commits. Stopping mid-task: keep it, with a `Picking up from:` line. Blocked: keep it, naming
   the blocker and its owner. When the queue says other tasks of this plan are running beside you, do
   not commit, stash, reset or check out at all: make this deletion your last edit, and the queue
   commits the work and the deletion together.
8. **Filing** — if your deletion left no blocks, rewrite `**Status:**` one final time (what the plan
   delivered, what is still unverified), `git mv` this plan into `docs/plans/implemented/`, same name and
   number, and add its row to that folder's README where there is one, in the same follow-up commit.

## Prompts — one per task

Run them in order, one session each. Each block is complete on its own. Every gate runs locally, in the
session that runs the task; the Docker runs are local containers.

- All fourteen run one after another. B1–O1 each edit `.claude-plugin/marketplace.json`, and R1–G1 each read
  what the one before wrote, so none runs beside another.
- No prompt edits a file inside a frozen plugin's folder (`backend/python/` included), switches a project over,
  or pushes.

| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| B1 | `docs` | `general-purpose` | none | — | ~135k |
| B2 | `docs` | `general-purpose` | B1 | — | ~140k |
| B3 | `docs` | `general-purpose` | B2 | — | ~140k |
| B4 | `docs` | `general-purpose` | B3 | — | ~135k |
| B5 | `docs` | `general-purpose` | B4 | — | ~125k |
| B6 | `docs` | `general-purpose` | B5 | — | ~145k |
| B7 | `docs` | `general-purpose` | B6 | — | ~150k |
| B8 | `docs` | `general-purpose` | B7 | — | ~110k |
| O1 | `docs` | `general-purpose` | B8 | — | ~135k |
| R1 | `docs` | `general-purpose` | O1 | — | ~125k |
| R2 | `docs` | `general-purpose` | R1 | — | ~115k |
| R3 | `docs` | `general-purpose` | R2 | — | ~130k |
| M1 | `docs` | `general-purpose` | R3 | — | ~135k |
| G1 | `docs` | `general-purpose` | M1 | — | ~95k |
| — | restart, type `/be-go`, then install it in the first Go project | **the user** | G1 | — | — |

B1, B2, B3, B4, B5, B6, B7, B8, O1, R1, R2, R3 and M1 have landed; every other prompt below is live.

---

### G1 — The whole sweep, and filing the plan (general-purpose, docs)

````
Depends on: M1
Agent: general-purpose · Stack: docs

Task G1 of docs/plans/020-be-go-lane.md: run §8 on the whole tree, fix what fails, and file the plan.

Deliverable: every command in §8 passes on the merged tree, and the plan is filed.

Read, in this order:
1. CLAUDE.md.
2. The plan: §3's "Not verified at plan time" table, §8, every task's As built notes, ## Decisions (anything
   dated after 2026-12-17), task G1, and "Close-out — every task".

Gate (this is the last runnable task, so it runs the whole set once more across the plan, in order): the
commands in §8, saved to a scratchpad file and run with bash.

Fix loop: run §8 once. Fix each failure at the narrowest file, rerun only what failed, then run §8 once more
to close. Merge master into the plan's branch (close-out step 6) when the plan ran on one.

Then:
- Status: what the plan delivered; as unverified, that no session has loaded be-go or run /be-go:rules, that
  no service has been built from the skills, and each row of §3's "not verified" table no task settled. The
  user restarts, types /be-go, and installs it in the first Go project.
- You are the last task. Deleting your block files the plan: git mv it to docs/plans/implemented/ in the same
  follow-up commit.

Traps:
- git grep, not grep. A grep that "prints nothing" under ugrep proves nothing.
- A finding outside §8 is a Status follow-up, not new content.

Commit: `docs: 020 sweep green, As built and final Status (020 G1)`.
Close out per the plan's "Close-out — every task" before you stop.
````
