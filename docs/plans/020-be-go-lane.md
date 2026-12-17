# 020 — Go joins .NET as a backend stack, and `be-python` is frozen — plan (2026-12-17)

**Goal:** Make Go the library's second current backend stack, beside .NET, with a `be-go` plugin that is as
complete as `be-dotnet`. It covers patterns, persistence, unit tests, rules, a self-audit and observability.
After this plan:
- **The current backend stacks are `be-dotnet` and `be-go`.** `be-python` is frozen, on the same terms as
  plan 019's six frozen plugins.
- **Front ends stay `fe-react` only.** `fe-blazor` is already frozen.
- **There is no `qa-go`.** Tests that cross a Go service's process boundary (API, end-to-end, contract) are
  written in C#, by the `qa-*-dotnet` agents, against the running Go service. Go unit tests, and Go-internal
  tests against a real database, are `be-go`'s.

**Status:** Written 2026-12-17; nothing built. Next: B1. Built but unverified when it lands: no session has
loaded `be-go`, and no project has run `/be-go:rules`. The first user of the lane is the agentic-shop .NET-vs-Go
rewrite race. Its plans name the agents `be-go` and `observability-engineer-go`, and they run only after this plan
is filed and the user restarts.

**Test design:** none. The plan serves no stories. It adds skill text and manifest entries, and changes one
check script. The checks are the scripts that already exist: `tools/plugin-surface-check.py`,
`tools/skill-lint.py`, `tools/token-audit.py`, `tools/test_skill_lint.py` and `tools/qa-version-check.py`. The
greps and the manifest script in §6 come on top.

**Documentation task:** none. This is the skills library, and the skill text is the documentation. M1 updates
the catalog, `README.md`, `CONTRIBUTING.md` and `CLAUDE.md` from the changed tree.

**Telemetry smoke:** none. No service is built.

---

## 1. What already exists, and what is missing

| Need | Today | Gap |
|---|---|---|
| A Go backend plugin with an orchestrator agent, patterns, persistence, unit tests and a reviewer | No Go anywhere. `backend/` holds `dotnet`, `java`, `node`, `python`, `rust` and `_shared` | B1 (agent, command, pattern skills, reviewer, manifest entry), B2 (persistence, unit tests) |
| Path-scoped Go rule files a project installs with `/be-go:rules`, and a self-audit | `backend/dotnet/skills/rules/` (8 rule files + `SKILL.md`), `backend/dotnet/skills/standards-audit/` with `references/conformance-checklist.md`, `backend/dotnet/commands/audit.md` | B3 |
| Go telemetry: an observability agent, OTel and structured-logging skills | `observability/agents/observability-engineer-dotnet.md`, `observability/opentelemetry-dotnet/`, `observability/structured-logging-dotnet/`, `observability/commands/dotnet/observability.md`; shared `dashboards`, `logs-traces-setup`, `metrics-setup`, `queries` | O1 |
| The name check knows the Go suffix | `tools/plugin-surface-check.py:41` `BANNED_SUFFIXES = ("-java", "-dotnet", "-typescript", "-node", "-python", "-shared")` | B1 adds `"-go"` |
| `be-python` frozen | `.claude-plugin/marketplace.json` `be-python` is current. `CLAUDE.md:15` lists "Python worker" as a stack default. `product/skills/solution-blueprint/SKILL.md:112` offers `be-python` | B1 (manifest marker), R1 (routing), M1 (docs) |
| Kept plugins offer Go for new backend work | `product/skills/solution-blueprint/SKILL.md:112` (Backend: `be-dotnet` · `be-python`), `product/skills/writing-plans/SKILL.md:137` and `references/plan-format.md:138` (agent lists) | R1 |
| QA can drive a Go service | `qa/dotnet/skills/api-project-setup/SKILL.md:165-169` already targets `API_BASE_URL`. No skill says how a C# suite starts a non-.NET service, and `qa/dotnet/agents/qa-api-dotnet.md` assumes the SUT may be hosted in-process | R1 (a `references/non-dotnet-service.md` and one line in the agent) |
| The library's docs describe Go and the new frozen plugin | `CLAUDE.md` "Stack defaults" (`:11-25`), "Version policy" (`:140-163`), "Backend code rules" (`:297-305`), "Repository map" (`:306-330`); `README.md` "Frozen lanes" (`:132-155`); `docs/skills-catalog.md` | M1 |

## 2. The target lineup

| Plugin | State after 020 | Folder |
|---|---|---|
| `be-dotnet` | current | `backend/dotnet/` |
| **`be-go`** | **new, current** | `backend/go/` + `observability/{opentelemetry,structured-logging}-go/` + `observability/agents/observability-engineer-go.md` |
| `be-python` | **frozen** (2026-12-17) | unchanged |
| `qa-dotnet` | current, the QA stack for every backend, Go included | `qa/` |
| `fe-react` | current, the only front end | `frontend/react/` |
| `be-java`, `be-node`, `be-rust`, `qa-java`, `qa-typescript`, `fe-blazor` | frozen (019), unchanged | unchanged |
| Every other plugin | unchanged, except routing text (R1) | — |

The marketplace goes from 26 plugins to 27, seven of them frozen.

## 3. What `be-go` holds

Modelled on `be-dotnet`'s registration. The skill and agent shapes come from `backend/dotnet/` and
`backend/rust/`, the most recent backend lanes.

| Kind | Path | Registered from |
|---|---|---|
| Agent | `backend/go/agents/be-go.md` | B1 |
| Agent | `observability/agents/observability-engineer-go.md` | O1 |
| Command | `backend/go/commands/be-go.md` (`/be-go`) | B1 |
| Command | `backend/go/commands/audit.md` (`/be-go:audit`) | B3 |
| Command | `observability/commands/go/observability.md` (`/be-go:observability`) | O1 |
| Skill | `backend/go/skills/pattern-guide`, `pattern-writer`, `code-review` | B1 |
| Skill | `backend/go/skills/database-code`, `unit-testing` (+ `references/`) | B2 |
| Skill | `backend/go/skills/rules` (+ 8 rule files), `standards-audit` (+ `references/conformance-checklist.md`) | B3 |
| Skill | `observability/opentelemetry-go`, `observability/structured-logging-go` | O1 |
| Skill (shared, registered again as `be-dotnet` does) | `backend/_shared/pattern-guide`, `backend/_shared/code-review`, `observability/{logs-traces-setup,metrics-setup,queries,dashboards}` | B1 (backend), O1 (observability) |

**The rule files** (`backend/go/skills/rules/`). Each takes its counterpart in `backend/dotnet/skills/rules/` as
its shape and carries `paths:` frontmatter:

| File | Default `paths:` | Holds |
|---|---|---|
| `go.md` | `"**/cmd/**/*.go"`, `"**/internal/**/*.go"`, `"**/pkg/**/*.go"` | The core rules: errors (wrap with `%w`, sentinel and typed errors, never `panic` across a package boundary), `context.Context` as the first parameter and never stored, no package-level mutable state, constructor wiring in one composition root, interfaces declared by the consumer, goroutine ownership (`errgroup`, cancellation, no leaked goroutine) |
| `go-lint.md` | `"**/.golangci.yml"`, `"**/.golangci.yaml"`, `"**/go.mod"` | golangci-lint v2 as the gate, with its "Enforced by the build" table. Each row is a linter and its settings: `govet`, `staticcheck`, `errcheck`, `errorlint`, `gosec`, `revive`, `bodyclose`, `noctx`, `sqlclosecheck`, `contextcheck`, `exhaustive`, `testifylint`, `gofumpt`. `forbidigo` bans `fmt.Print*` outside `cmd/`, `os.Getenv`/`os.LookupEnv` outside the config package and `log.Fatal*` outside `main`. `depguard` keeps the module boundaries |
| `go-api.md` | `"**/internal/**/http/**/*.go"`, `"**/internal/**/*handler*.go"` | chi v5 routing, RFC 9457 problem+json from one error mapper, `http.Server` timeouts, request size limits, graceful shutdown |
| `go-config.md` | `"**/internal/config/**/*.go"`, `"**/.env.example"` | `caarlos0/env` v11 struct tags: a required secret has `required,notEmpty` and no `envDefault`, and is validated at start |
| `go-contracts.md` | `"**/api/**/*.yaml"`, `"**/*.gen.go"`, `"**/oapi-codegen*.yaml"` | oapi-codegen v2 for contract types, generated files never hand-edited, a freshness test |
| `go-jobs.md` | `"**/internal/**/jobs/**/*.go"`, `"**/internal/**/*worker*.go"` | Background work under one owner: `errgroup` plus context cancellation, ticker loops with jitter, shutdown order |
| `go-persistence.md` | `"**/internal/**/db/**/*.go"`, `"**/sqlc.yaml"`, `"**/queries/**/*.sql"`, `"**/migrations/**/*.sql"` | pgx v5 (`pgxpool`), sqlc for typed queries, goose v3 for migrations, transactions through one helper, no ORM |
| `go-tests.md` | `"**/*_test.go"` | `testing` + testify (`require` for preconditions, `assert` otherwise), table tests, `t.Parallel()`, `testing/synctest` for time, hand fakes first and `go.uber.org/mock` second, the ≥ 80% block-coverage floor (D5), and the `integration` build tag (D3) |

**The house stack (D4).** The skills teach it, the rule files enforce it, and B2/B3 pin every version from the
module's page on pkg.go.dev, never from memory:

| Concern | Choice |
|---|---|
| Language | Go, the two releases the Go project supports (D6) |
| HTTP | `net/http` + `github.com/go-chi/chi/v5` |
| Database | `github.com/jackc/pgx/v5` (`pgxpool`) + `sqlc` (generated, typed queries) |
| Migrations | `github.com/pressly/goose/v3`, SQL files, run by an operator verb or a one-shot container, never at app start |
| Contract types | `github.com/oapi-codegen/oapi-codegen/v2`, types only by default |
| Config | `github.com/caarlos0/env/v11` |
| Logging | `log/slog`, JSON handler |
| Telemetry | `go.opentelemetry.io/otel` SDK, OTLP exporters, `otelhttp`, `github.com/exaring/otelpgx`, the `otelslog` bridge, runtime metrics |
| Tests | `testing`, `github.com/stretchr/testify`, `testing/synctest`, `github.com/testcontainers/testcontainers-go` (integration tag only, D3) |
| Lint | `golangci-lint` v2 |
| Ids | `github.com/google/uuid` (`NewV7`) |

## 4. Routing references in kept plugins

The rule is 019's: a kept file that hands work to a peer names the peer by its role, then the default. With
Go current, a backend list names both current stacks:

| File | Today | After R1 |
|---|---|---|
| `product/skills/solution-blueprint/SKILL.md:112` | Backend: `be-dotnet` · `be-python` (the isolated upload-processing worker only) | Backend: `be-dotnet` · `be-go` |
| `product/skills/solution-blueprint/SKILL.md:125` | the frozen-lane line | adds `be-python` |
| `product/skills/writing-plans/SKILL.md:137`, `references/plan-format.md:138` | agent list `be-dotnet`, `be-python`, … | `be-dotnet`, `be-go`, … with `be-python` among the frozen lanes "on a project that still uses one" |
| `backend/dotnet/agents/be-dotnet.md` and `backend/go/agents/be-go.md` | — | each names the other as the peer backend in its boundaries, and `qa-api-dotnet` as the API-test peer |
| `qa/dotnet/agents/qa-api-dotnet.md` | assumes a .NET SUT where it says how the suite reaches it | one line: the SUT may be any HTTP service (.NET or Go); for a non-.NET one, load `api-project-setup/references/non-dotnet-service.md` |
| `qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md` | — | new: start the service from the suite. Testcontainers for .NET (`ContainerBuilder` over the service's image, a wait strategy on its health endpoint), or a prebuilt binary started as a process. Pass `API_BASE_URL`, and stop the service in the one-time teardown |
| `CLAUDE.md:303-304` (Backend code rules, the unit-test fence) | names `WebApplicationFactory` / `@SpringBootTest` / supertest | adds Go: `httptest.NewRecorder` on a handler is a unit test. `httptest.NewServer` against a running service, or any container, is the `qa-api-dotnet` lane, except D3's `integration`-tagged persistence tests |

R1 re-runs the greps in §6 and fixes every hit, not only these rows. **Never rewritten:** the frozen plugins'
own folders (019 §4's list plus `backend/python/`), `docs/plans/implemented/`, `docs/audits/`, `tools/fixtures/`,
this plan.

## 5. How the work is done

Each B/O task reads the `.NET` counterpart of every file it writes and writes the Go file from its knowledge of
Go, never by search-and-replace. The `.NET` file gives the shape (sections, done-when lines, the rule-file
frontmatter); the content is Go's. Every library version a skill names is read from its pkg.go.dev page or its
release notes in that session and cited (`engineering/source-grounding`). `.claude-plugin/marketplace.json` is
edited with a scratchpad Python script that loads and dumps the JSON (019 §7), and the script never sits in the
repo.

## 6. What G1 sweeps

```bash
python3 tools/plugin-surface-check.py                     # OK
python3 tools/skill-lint.py | tail -1                     # findings ≤ B1's baseline
python3 tools/token-audit.py --violations-only | tail -2  # equal to B1's baseline
python3 -m pytest tools/test_skill_lint.py -q             # green
python3 tools/qa-version-check.py                         # OK
K='--exclude-dir=.git --exclude-dir=implemented --exclude-dir=audits --exclude-dir=fixtures'
F='^\./(backend/(java|node|rust|python)|qa/(java|typescript)|qa/(cicd|reporting)/(java|typescript)|frontend/blazor|auth/(auth0|cognito)-blazor|observability/(opentelemetry|structured-logging)-(java|node|rust))/|^\./\.claude-plugin/marketplace\.json|^\./docs/(plans|research)/'
grep -rnE $K '`be-python`' . | grep -vE "$F" | grep -vE 'frozen|Frozen|still uses'   # every line printed is in R1's As built list of non-routing mentions
grep -rnE $K 'be-dotnet` · `be-python|be-dotnet`, `be-python' . | grep -vE "$F"         # prints nothing
python3 - <<'PY'
import json
d = json.load(open('.claude-plugin/marketplace.json'))
p = {x['name']: x for x in d['plugins']}
frozen = ['be-java', 'qa-java', 'be-node', 'qa-typescript', 'be-rust', 'fe-blazor', 'be-python']
assert all(p[n]['description'].startswith('Frozen (') for n in frozen)
assert p['be-python']['description'].startswith('Frozen (2026-12-17)')
assert all(not x['description'].startswith('Frozen') for n, x in p.items() if n not in frozen)
g = p['be-go']
assert g['dependencies'] == ['engineering']
assert './backend/go/agents/be-go.md' in g['agents'] and './observability/agents/observability-engineer-go.md' in g['agents']
for s in ('pattern-guide', 'pattern-writer', 'code-review', 'database-code', 'unit-testing', 'standards-audit', 'rules'):
    assert f'./backend/go/skills/{s}' in g['skills'], s
for s in ('opentelemetry-go', 'structured-logging-go'):
    assert f'./observability/{s}' in g['skills'], s
assert len(p) == 27
print('OK')
PY
```

What none of these can show is whether Claude Code loads `be-go`. The user checks that after a restart (Status).

**What a halfway stop leaves:**
- After B1: `be-go` loads with its agent, command and pattern skills, but has no persistence, rules or
  telemetry, and `be-python` is marked frozen while kept text still offers it.
- After B2 or B3: `be-go` is usable for code and tests, but no kept file offers it yet.
- After O1: `be-go` is complete. Routing still names `be-python` and not `be-go`.
- After R1: routing is current, but README, catalog and `CLAUDE.md` describe the old lineup.

## 7. Decisions

**D1 — Go and .NET are the only current backend stacks; `be-python` is frozen (user, 2026-12-17).** Frozen
means 019 §3: still installable, marked, not maintained, not offered, removed when no project enables it. Cost:
agentic-shop's `workers/asset-py` keeps a frozen plugin until its owner moves it, and its marker date is
2026-12-17, not 019's. `ai-python` is not a backend lane and is unchanged.

**D2 — There is no `qa-go` (user, 2026-12-17).** API, contract and end-to-end tests of a Go service are written
in C# by `qa-api-dotnet` (and its peers) against the running service. Cost: a Go service's suite needs the .NET
SDK on the machine and in CI. A C# test cannot reach Go internals; D3 covers the one case where that matters.

**D3 — `be-go` owns Go-internal tests against a real database.** Some tests need both a real Postgres and the
service's internals: the connection's company setting, the transaction helper, a query's RLS behaviour. C#
cannot call those, and D2 leaves no Go QA lane to own them. So `database-code` teaches them as Go tests behind
`//go:build integration`, on `testcontainers-go`, run by `go test -tags integration`. The unit-test fence
(`CLAUDE.md` Backend code rules) gains this one exception, and nothing else crosses it: HTTP and end-to-end
tests stay with `qa-api-dotnet`.

| Option | Verdict | Why |
|---|---|---|
| No Go-internal DB tests | rejected | The isolation and transaction code would only be proven through HTTP, after the fact |
| A `qa-go` plugin for them | rejected (user, D2) | — |
| `be-go`, behind a build tag | **chosen** | The default `go test ./...` stays in-process and fast, and the tag makes the lane explicit |

**D4 — The house stack is §3's table.** chi over the standard-library mux: `http.ServeMux` (Go 1.22+) panics at
registration on overlapping patterns that neither outranks, and a large contract (the tcms one has 226 paths)
hits that. sqlc over an ORM: it keeps hand-written SQL, which ports from Java, TypeScript and .NET without
translation, and it type-checks queries against the migrated schema. goose over golang-migrate: plain SQL files
with an embedded runner, and no down-file pairing required.

**D5 — Go's coverage floor is ≥ 80% block coverage (`go test -coverprofile`, `go tool cover -func`) (user,
2026-12-17).** Go's tool counts statement blocks, not branches, so the bar is slightly looser than the
branch floor in `CLAUDE.md` Test code rules. That file gains a Go clause naming the difference, so a project
comparing stacks knows the two numbers measure different things.

**D6 — Version policy: the two Go releases the Go project supports.** Go supports each major release until two
newer ones exist. B1 reads them from `go.dev/doc/devel/release` and writes "Go 1.N primary / 1.N-1 supported"
into `CLAUDE.md` Version policy (M1). As with every lane, `go.mod`'s `go` line and `toolchain` directive are
read, never raised as a side effect.

**D7 — No Auth0 or Cognito skill in `be-go` in this plan.** `be-dotnet`'s `auth0` and `cognito` skills follow
`auth/_shared/` concept files. Service-side JWT validation in Go (`golang-jwt/jwt` v5, `go-oidc` v3) is taught
inside `pattern-writer`'s middleware section. The per-vendor skills are a follow-up plan when a Go project needs
one.

## Open questions

None.

## 8. Tasks

### B1 — `be-go` loads: agent, command, pattern skills, reviewer; `be-python` frozen

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The manifest has 27 plugins. `be-go` is registered with `backend/go/agents/be-go.md`,
`backend/go/commands/be-go.md` and the skills `backend/go/skills/{pattern-guide,pattern-writer,code-review}`
plus `backend/_shared/{pattern-guide,code-review}`, and depends on `engineering`. `be-python`'s description
starts with `Frozen (2026-12-17): no new projects. Kept until no project enables it; see README "Frozen lanes". `.
`tools/plugin-surface-check.py` bans `-go` and prints `OK`.
**Depends on:** none.
**Budget:** ~145k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2–§5, D4, D6, D7 8k.
- `backend/dotnet/agents/be-dotnet.md`, `commands/be-dotnet.md` and the three `.NET` skills as the shape ~30k.
- `backend/rust/agents/be-rust.md` for a non-.NET agent's boundaries ~6k.
- `engineering/writing-for-agents` 8k.
- Five files written ~25k.
- The manifest script and its diff 6k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py | tail -1`
- `python3 tools/token-audit.py --violations-only | tail -2`
- `python3 -m pytest tools/test_skill_lint.py -q`

- **Baseline first.** Record the outputs of `skill-lint | tail -1` and `token-audit --violations-only | tail -2`
  before any change, in As built. G1 compares against them.
- **The agent** follows `be-dotnet.md`'s skeleton: every run reads `.claude/rules/be-go/`, orients through
  `engineering/agent-orientation-cache` on `docs/agent-context/be-go.md` (a changed `go.mod`, `go.sum` or
  `.golangci.yml` invalidates the version lane), then confirms the build is green. Use `go build ./...`,
  `go vet ./...` and `golangci-lint run`. The steps table has the same four rows, with the Go commands in each
  "Done when": `go test ./...` green, ≥ 80% block coverage on what it wrote, no container and no listener in a
  unit test. Its boundaries name `qa-api-dotnet` for API and e2e tests (D2), `be-dotnet` as the peer backend,
  `data-architect` for schema design and `observability-engineer-go` for the telemetry base.
  Frontmatter: `model: inherit`, the same `tools:` as `be-dotnet`.
- **The skills** teach §3's stack. `pattern-writer` includes the composition root (`cmd/<app>/main.go` wiring
  plain constructors), chi middleware, RFC 9457 errors from one mapper, and JWT/OIDC validation middleware (D7).
  `code-review`'s checklist covers ignored errors, leaked goroutines, `context` misuse, nil-map writes,
  data races (`go test -race`), loop-variable capture before Go 1.22 when `go.mod` is older, SQL built by string
  concatenation, secrets in logs.
- **Manifest** (scratchpad script): add `be-go` after `be-dotnet`, with keywords `go`, `golang`, `backend`,
  `design-patterns`, category `development`, `dependencies: ["engineering"]`; prepend D1's marker to
  `be-python`'s description; change nothing else. Diff the file to prove it.
- **Check script:** add `"-go"` to `BANNED_SUFFIXES` at `tools/plugin-surface-check.py:41`. Nothing else.
- **Trap:** check 4 bans a stack suffix on a skill name that the namespace already says. Before naming anything,
  read how `observability/opentelemetry-dotnet/SKILL.md`'s `name:` passes it, and name the Go skills the same way.
- **Not in B1:** persistence and unit testing (B2), rules and audit (B3), telemetry (O1), routing text (R1),
  README and `CLAUDE.md` (M1).

### B2 — `be-go` persists and tests: `database-code` and `unit-testing`

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/database-code/SKILL.md` and `backend/go/skills/unit-testing/SKILL.md`,
the latter with `references/{coverage-measure,seam-examples,risk-hotspots}.md`, are registered in `be-go`. The
B1 gate passes.
**Depends on:** B1 (same manifest and agent).
**Budget:** ~140k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, D3, D4, D5 6k.
- `backend/dotnet/skills/database-code` and `unit-testing` with its references as the shape ~30k.
- pgx, sqlc, goose and testcontainers-go docs read for the pinned versions ~12k.
- Five files written ~25k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four commands.

- `database-code`: covers the `pgxpool` setup (one pool, `ConnConfig` hooks, statement timeout), sqlc
  (`sqlc.yaml` reading the migrations directory as the schema, one package per module, `emit_interface`), goose
  (embedded SQL migrations run by an operator verb or a one-shot container, never at app start), and a
  transaction helper (`InTx(ctx, func(q *Queries) error)`, commit on nil, roll back on error or panic). Then
  optimistic concurrency with a version column, keyset pagination, `COPY` and `UNNEST` for bulk work, `pgx.Batch`
  against N+1, and per-request Postgres session settings (a `set_config` on acquire, with a reset on release).
  Last, D3's `integration`-tagged tests on testcontainers-go: one container per package run (`TestMain`), a fresh
  schema per test.
- `unit-testing`: covers `testing` + testify, table tests, `t.Parallel()`, `testing/synctest` for anything that
  waits or reads time, hand fakes before `go.uber.org/mock`, `httptest.NewRecorder` for handlers, the fence (no
  container, no listener, no real database outside the `integration` tag), and `go test -race`. It also holds
  D5's floor and how to measure it per file set
  (`go test -coverprofile=cover.out ./... && go tool cover -func=cover.out`).
- **Trap:** the `.NET` `unit-testing` teaches `FakeTimeProvider` injection. Go's answer is `testing/synctest`
  (stable since Go 1.25), so a clock is injected only where a bubble cannot reach (another process). Say which
  Go version that needs, and what a project on an older `go` line does instead.
- **Not in B2:** rule files (B3).

### B3 — `/be-go:rules` installs eight rule files, and `/be-go:audit` sweeps them

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `backend/go/skills/rules/SKILL.md` and §3's eight rule files exist.
`backend/go/skills/standards-audit/SKILL.md` and `references/conformance-checklist.md` exist.
`backend/go/commands/audit.md` exists. The `rules` and `standards-audit` skills and the `audit` command are
registered in `be-go`. B1's gate passes.
**Depends on:** B2 (same manifest; the rule files restate what B1 and B2 teach).
**Budget:** ~150k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, D3–D5 6k.
- `backend/dotnet/skills/rules/` (9 files), `standards-audit` and `commands/audit.md` as the shape ~35k.
- The golangci-lint v2 linter list read for the pinned version 6k.
- 12 files written ~30k.
- Gate read-back 10k.
- Churn ×1.2.
- At the edge. If it runs over, the audit (`standards-audit` and `audit.md`) is the split, as B3b.

**Gate: own tests.** B1's four commands, plus
`for f in backend/go/skills/rules/*.md; do head -12 "$f"; done | grep -c '^paths:'` prints `8`.

- `rules/SKILL.md` follows `backend/dotnet/skills/rules/SKILL.md` step for step. Step 5, fitting the paths,
  finds Go code with these commands:
  - modules: `git ls-files -- '*go.mod'`
  - entry points: `git grep -l 'func main()' -- '*.go'`
  - persistence: `git grep -l -e 'pgxpool' -e 'sqlc' -- '*.go' '*.yaml'`, plus every `migrations/` folder
  - unit tests: `*_test.go` files without the `integration` build tag
  - background work: `git grep -l -e 'errgroup' -e 'time.NewTicker' -- '*.go'`
  - lint config: `git ls-files -- '*.golangci.y*ml'`
- `go-lint.md`'s "Enforced by the build" table is the source a project copies into `.golangci.yml`. Write the
  file as a fenced block inside it, pinned to golangci-lint v2's config schema (`version: "2"`).
- `go-tests.md` holds D3 and D5 as rules, word for word with the decisions.
- **Not in B3:** telemetry rules. They stay in the observability skills, as in `.NET`.

### O1 — Go telemetry: `observability-engineer-go`, `opentelemetry-go`, `structured-logging-go`

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** These files exist and are registered in `be-go`:
- `observability/agents/observability-engineer-go.md`
- `observability/opentelemetry-go/SKILL.md`
- `observability/structured-logging-go/SKILL.md`
- `observability/commands/go/observability.md`

The shared `observability/{logs-traces-setup,metrics-setup,queries,dashboards}` skills are registered in `be-go`
as they are in `be-dotnet`. B1's gate passes.
**Depends on:** B3 (same manifest; the agent points at B3's rule files).
**Budget:** ~125k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §3, D4 4k.
- `observability-engineer-dotnet.md`, `opentelemetry-dotnet`, `structured-logging-dotnet` and the `.NET`
  observability command as the shape ~20k.
- The OTel Go SDK, otelhttp, otelpgx and otelslog docs for the pinned versions ~12k.
- Four files written ~16k.
- The manifest script 3k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four commands.

- `opentelemetry-go` covers:
  - the SDK set up once in `main` from the OTLP environment variables, exporting only when
    `OTEL_EXPORTER_OTLP_ENDPOINT` is set, with shutdown on exit;
  - `otelhttp` around the chi router;
  - `otelpgx` on the pool;
  - the runtime metrics;
  - one tracer and meter per module, named `<app>.<module>`;
  - bounded attribute values on metrics, and no PII in any attribute;
  - in-memory exporters (`tracetest.SpanRecorder`, `sdk/metric`'s `ManualReader`) in unit tests.
- `structured-logging-go`: `slog` JSON to stdout, the `otelslog` bridge so every record carries the trace and
  span ids, `slog.Group` for request context, never a secret or a request body.
- The agent mirrors `observability-engineer-dotnet.md`: it owns the telemetry base (SDK, exporters, the local
  Grafana stack in `deploy/local/`), and `be-go` adds signals onto it.
- **Not in O1:** routing (R1).

### R1 — Every routing reference names `be-go` beside `be-dotnet`, and `be-python` as frozen

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every row of §4 holds. §6's second grep prints nothing, and every line its first grep prints
is a non-routing mention (a file glob, a description of what a frozen lane's project may hold) listed in R1's
As built.
`qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md` exists and is linked from
`api-project-setup/SKILL.md` and `qa/dotnet/agents/qa-api-dotnet.md`. B1's gate passes.
**Depends on:** O1 (every agent it routes to exists).
**Budget:** ~125k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §4 and 019 §4's rule 6k.
- The grep hits and their surrounding paragraphs ~35k.
- `api-project-setup/SKILL.md` 6k.
- One file written and ~10 edited ~20k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four commands, plus §6's two greps (as the deliverable says) and
`python3 tools/qa-version-check.py`.

- Edit each hit by hand. The sentence around each one changes, so a script cannot do the rewrite (019 §7).
- `non-dotnet-service.md`: Testcontainers for .NET's generic `ContainerBuilder` over the service's image, with
  `WithWaitStrategy` on its health endpoint and the mapped port turned into `API_BASE_URL`. For a CI host
  without Docker, a prebuilt binary is started with `Process.Start` and polled for health. Either way the
  service stops in `[OneTimeTearDown]`. It says nothing Go-specific beyond the image or binary: the suite is
  black-box.
- **Not in R1:** README, catalog and `CLAUDE.md` text other than the Backend code rules fence (M1).

### M1 — The catalog, README, CONTRIBUTING and `CLAUDE.md` describe Go and the seventh frozen plugin

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:**
- `README.md`:
  - lists `be-go` in the install block and the backend commands table (`/be-go`, `/be-go:audit`,
    `/be-go:observability`);
  - moves `be-python` into "Frozen lanes", with `be-dotnet` or `be-go` as the move-to.
- `docs/skills-catalog.md` lists every `be-go` skill and agent.
- `CLAUDE.md`:
  - "Stack defaults" names Backend as .NET or Go, and moves the Python worker line into the frozen lanes;
  - "Version policy" has D6's Go line;
  - "Test runners" adds `go test` + testify;
  - Test code rules carries D5's Go clause;
  - the Repository map row for `backend/` reads `be-dotnet` · `be-go`, with `be-python` among the frozen, and
    the plugin count is 27 (seven frozen);
  - the `observability/` row names `be-go`.
- `CONTRIBUTING.md` is checked, and changed only where it lists the backend lanes.

**Depends on:** R1 (describes what B1–R1 built).
**Budget:** ~130k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2, §3, D1, D5, D6 6k.
- `README.md` sections ~25k.
- `docs/skills-catalog.md` backend and observability sections ~12k.
- `CONTRIBUTING.md` 4k.
- Edits ~20k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.** B1's four commands, plus §6's manifest script.

- The "Frozen lanes" section keeps 019's switch steps. `be-python` gets one row.
- **Not in M1:** new skill content. A gap found here is a G1 Status follow-up.

### G1 — The whole sweep, and filing the plan

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every command in §6 passes on the merged tree, and the plan is filed.
**Depends on:** M1.
**Budget:** ~90k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6 and the As built notes 10k.
- The sweep output ~25k.
- Fixes ~15k.
- The merge ~5k.
- Churn ×1.2.

**Gate (this is the last runnable task, so it runs the whole set once more across the plan, in order):**
the commands in §6.

- Run §6 once. Fix each failure at the narrowest file, rerun only what failed, then run §6 once more.
- Merge `master` into the plan's branch (close-out step 6) when the plan ran on one.
- **Status, when filing.** Name as unverified that no session has loaded `be-go` or run `/be-go:rules`. The
  user restarts, types `/be-go`, and installs it in the first Go project.
- **Not in G1:** new content. A finding outside §6 goes into Status as a follow-up.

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
session that runs the task.

- B1, B2, B3, O1, R1, M1 and G1 run one after another. Each edits `.claude-plugin/marketplace.json` or files
  the next one reads, so none runs beside another.
- No prompt edits a file inside a frozen plugin's folder (`backend/python/` included), switches a project over,
  or pushes.

| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| B1 | `docs` | `general-purpose` | none | — | ~145k |
| B2 | `docs` | `general-purpose` | B1 | — | ~140k |
| B3 | `docs` | `general-purpose` | B2 | — | ~150k |
| O1 | `docs` | `general-purpose` | B3 | — | ~125k |
| R1 | `docs` | `general-purpose` | O1 | — | ~125k |
| M1 | `docs` | `general-purpose` | R1 | — | ~130k |
| G1 | `docs` | `general-purpose` | M1 | — | ~90k |
| — | restart, type `/be-go`, then install it in the first Go project | **the user** | G1 | — | — |

No task has landed; every prompt below is live.

### B1 — `be-go` loads: agent, command, pattern skills, reviewer; `be-python` frozen (general-purpose, docs)

````
Depends on: none
Agent: general-purpose · Stack: docs

Task B1 of docs/plans/020-be-go-lane.md: register the be-go plugin with its orchestrator agent, its
command and its pattern and review skills, freeze be-python, and teach the name check the -go suffix.

Deliverable: the manifest has 27 plugins. be-go is registered with backend/go/agents/be-go.md,
backend/go/commands/be-go.md and the skills backend/go/skills/{pattern-guide,pattern-writer,code-review}
plus backend/_shared/{pattern-guide,code-review}, and depends on engineering. be-python's description starts
with `Frozen (2026-12-17): no new projects. Kept until no project enables it; see README "Frozen lanes". `.
tools/plugin-surface-check.py bans -go and prints OK.

Read, in this order:
1. CLAUDE.md ("Backend code rules", "Test code rules", "Version policy").
2. The plan: §2, §3, §5, D1, D2, D4, D6, D7, task B1, and "Close-out — every task".
3. backend/dotnet/agents/be-dotnet.md and backend/dotnet/commands/be-dotnet.md: the skeleton to follow.
4. backend/dotnet/skills/pattern-guide, pattern-writer and code-review (SKILL.md each): the shape, not the
   content.
5. backend/rust/agents/be-rust.md: how a non-.NET agent states its boundaries.
6. engineering/writing-for-agents (SKILL.md): the authoring standard skill-lint enforces.
7. go.dev/doc/devel/release: the two supported Go releases (D6). Cite the page.
8. The be-dotnet entry in .claude-plugin/marketplace.json, and tools/plugin-surface-check.py lines 30–60.

Build:
- First, record the baseline: `python3 tools/skill-lint.py | tail -1` and
  `python3 tools/token-audit.py --violations-only | tail -2`, for As built.
- backend/go/agents/be-go.md: be-dotnet.md's skeleton in Go. Run-start: read .claude/rules/be-go/,
  orientation cache on docs/agent-context/be-go.md (go.mod, go.sum or .golangci.yml changing invalidates the
  version lane), then confirm `go build ./...`, `go vet ./...` and `golangci-lint run` are green. Four steps
  (Decide, Build, Unit test, Review), each with the Go "Done when" line. Boundaries: qa-api-dotnet for API and
  e2e tests (D2), be-dotnet as the peer backend, data-architect for schema design, observability-engineer-go
  for the telemetry base. model: inherit; the same tools as be-dotnet.
- backend/go/commands/be-go.md: be-dotnet's command, pointed at be-go.md.
- backend/go/skills/pattern-guide, pattern-writer and code-review: §3's stack. pattern-writer covers the
  composition root in cmd/<app>/main.go, chi middleware, one RFC 9457 error mapper, and JWT/OIDC validation
  middleware (D7). code-review covers ignored errors, leaked goroutines, context misuse, nil-map writes, races
  (go test -race), loop-variable capture when go.mod predates 1.22, SQL built from strings, secrets in logs.
- The manifest, through a scratchpad Python script (never in the repo): be-go after be-dotnet (keywords go,
  golang, backend, design-patterns; category development; dependencies ["engineering"]; the agent, command
  and five skills above); D1's marker prepended to be-python's description; nothing else changed. Diff it.
- tools/plugin-surface-check.py:41: add "-go" to BANNED_SUFFIXES. Nothing else.

Traps:
- Check 4 bans a stack suffix on a skill name. Read how observability/opentelemetry-dotnet/SKILL.md's name:
  passes before you name anything Go, and follow it.
- Every library version you write is read from pkg.go.dev or the project's release notes in this session,
  and cited. Never from memory.
- Write Go, not translated C#. The .NET files give the shape: sections, tables, done-when lines.
- Do not touch backend/python/ or any frozen plugin's folder.

Not in B1: database-code and unit-testing (B2), rules and audit (B3), telemetry (O1), routing (R1),
README and CLAUDE.md (M1).

Gate (local):
  python3 tools/plugin-surface-check.py
  python3 tools/skill-lint.py | tail -1
  python3 tools/token-audit.py --violations-only | tail -2
  python3 -m pytest tools/test_skill_lint.py -q

Commit: `feat(be-go): the be-go plugin, its agent and pattern skills; be-python frozen (020 B1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### B2 — `be-go` persists and tests: `database-code` and `unit-testing` (general-purpose, docs)

````
Depends on: B1
Agent: general-purpose · Stack: docs

Task B2 of docs/plans/020-be-go-lane.md: write be-go's persistence and unit-testing skills.

Deliverable: backend/go/skills/database-code/SKILL.md and backend/go/skills/unit-testing/SKILL.md, the
latter with references/{coverage-measure,seam-examples,risk-hotspots}.md, are registered in be-go. The B1 gate
passes.

Read, in this order:
1. CLAUDE.md ("Backend code rules", "Test code rules").
2. The plan: §3, §5, D3, D4, D5, task B2, B1's As built, and "Close-out — every task".
3. backend/dotnet/skills/database-code/SKILL.md, backend/dotnet/skills/unit-testing/SKILL.md and its
   references/: the shape.
4. backend/go/agents/be-go.md (B1): what step 2 and step 3 promise these skills hold.
5. The docs for the pinned versions of pgx v5, sqlc, goose v3 and testcontainers-go (pkg.go.dev and their
   project sites), and the Go release notes that made testing/synctest stable. Cite each.

Build:
- database-code: the pgxpool setup (one pool, ConnConfig hooks, statement timeout); sqlc (sqlc.yaml reading
  the migrations directory as the schema, one package per module, emit_interface); goose (embedded SQL
  migrations run by an operator verb or a one-shot container, never at app start); the transaction helper
  InTx(ctx, func(q *Queries) error), committing on nil and rolling back on error or panic; optimistic
  concurrency with a version column; keyset pagination; COPY and UNNEST bulk work; pgx.Batch against N+1;
  per-request session settings (set_config on acquire, reset on release); D3's //go:build integration tests on
  testcontainers-go (one container per package run in TestMain, a fresh schema per test).
- unit-testing: testing + testify (require for preconditions, assert otherwise), table tests, t.Parallel(),
  testing/synctest for anything that waits or reads time, hand fakes before go.uber.org/mock,
  httptest.NewRecorder for handlers, the fence (no container, no listener, no real database outside the
  integration tag), go test -race, and D5's floor with how to measure it over a file set.
- Register both skills in be-go through a scratchpad script; diff the manifest.

Traps:
- The .NET skill injects FakeTimeProvider. Go's answer is testing/synctest; inject a clock only where a
  bubble cannot reach. State the Go version synctest needs and what an older go line does instead.
- D5 is block coverage, not branch coverage. Say so where the floor is stated.
- An in-memory stand-in for Postgres is never offered, as in every lane.

Not in B2: the rule files (B3).

Gate (local): B1's four commands.

Commit: `feat(be-go): database-code and unit-testing (020 B2)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### B3 — `/be-go:rules` installs eight rule files, and `/be-go:audit` sweeps them (general-purpose, docs)

````
Depends on: B2
Agent: general-purpose · Stack: docs

Task B3 of docs/plans/020-be-go-lane.md: write be-go's rules skill and its eight rule files, the
standards-audit skill and the /be-go:audit command.

Deliverable: backend/go/skills/rules/SKILL.md and §3's eight rule files exist, as do
backend/go/skills/standards-audit/SKILL.md, its references/conformance-checklist.md, and
backend/go/commands/audit.md. The rules and standards-audit skills and the audit command are registered in
be-go. B1's gate passes.

Read, in this order:
1. CLAUDE.md.
2. The plan: §3 (the rule-file table and the house stack), D3, D4, D5, task B3, the As built notes of B1 and
   B2, and "Close-out — every task".
3. backend/dotnet/skills/rules/ (SKILL.md and all eight rule files), backend/dotnet/skills/standards-audit/
   with its checklist, and backend/dotnet/commands/audit.md: the shape.
4. backend/go/skills/ (B1, B2): the rule files restate what those skills teach, as rules.
5. golangci-lint v2's configuration reference and linter list for the pinned version. Cite it.

Build:
- rules/SKILL.md: backend/dotnet/skills/rules/SKILL.md step for step. Step 5 finds the Go code with:
  `git ls-files -- '*go.mod'`; `git grep -l 'func main()' -- '*.go'`;
  `git grep -l -e 'pgxpool' -e 'sqlc' -- '*.go' '*.yaml'` plus every migrations/ folder; `*_test.go` files
  without the integration tag; `git grep -l -e 'errgroup' -e 'time.NewTicker' -- '*.go'`;
  `git ls-files -- '*.golangci.y*ml'`.
- The eight rule files of §3, each with paths: frontmatter, its default globs, and what it holds.
- go-lint.md: the "Enforced by the build" table, and a fenced .golangci.yml (version: "2") a project copies.
- go-tests.md: D3 and D5 as rules, word for word with the decisions.
- standards-audit + references/conformance-checklist.md + commands/audit.md: be-dotnet's audit, one checklist
  row per rule.
- Register through a scratchpad script; diff the manifest.

Traps:
- A rule file's paths: must never widen go.md to every *.go in a repo where generated code lives
  (*.gen.go, sqlc output): go-contracts.md owns those.
- A row in go-lint.md that names a linter must name one that exists in the pinned golangci-lint v2.

Not in B3: telemetry rules (they stay in the observability skills, O1).

Gate (local):
  B1's four commands
  for f in backend/go/skills/rules/*.md; do head -12 "$f"; done | grep -c '^paths:'    (prints 8)

Commit: `feat(be-go): rules, standards audit and /be-go:audit (020 B3)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### O1 — Go telemetry: `observability-engineer-go`, `opentelemetry-go`, `structured-logging-go` (general-purpose, docs)

````
Depends on: B3
Agent: general-purpose · Stack: docs

Task O1 of docs/plans/020-be-go-lane.md: Go's observability agent, its two skills and its command.

Deliverable: these files exist and are registered in be-go:
- observability/agents/observability-engineer-go.md
- observability/opentelemetry-go/SKILL.md
- observability/structured-logging-go/SKILL.md
- observability/commands/go/observability.md
The shared observability/{logs-traces-setup,metrics-setup,queries,dashboards} skills are registered in be-go
as in be-dotnet. B1's gate passes.

Read, in this order:
1. CLAUDE.md ("Backend code rules": instrument as you build; "Stack defaults": Observability).
2. The plan: §3, D4, task O1, the As built notes so far, and "Close-out — every task".
3. observability/agents/observability-engineer-dotnet.md, observability/opentelemetry-dotnet/SKILL.md,
   observability/structured-logging-dotnet/SKILL.md, observability/commands/dotnet/observability.md.
4. The docs for the pinned versions of go.opentelemetry.io/otel (SDK, OTLP exporters, sdk/metric),
   otelhttp, github.com/exaring/otelpgx and the otelslog bridge. Cite each.

Build:
- opentelemetry-go covers:
  - the SDK set up once in main from the OTLP environment variables, exporting only when
    OTEL_EXPORTER_OTLP_ENDPOINT is set, with shutdown on exit;
  - otelhttp around the chi router, otelpgx on the pool, and runtime metrics;
  - one tracer and meter per module, named <app>.<module>;
  - bounded metric attributes, and no PII in any attribute;
  - in-memory exporters in unit tests (tracetest.SpanRecorder, ManualReader).
- structured-logging-go: slog JSON to stdout, the otelslog bridge so every record carries the trace and span
  ids, slog.Group for request context, never a secret or a request body.
- observability-engineer-go.md: mirrors the .NET agent. It owns the telemetry base and deploy/local/, and
  be-go adds signals onto it.
- The command, pointed at the agent. Register everything through a scratchpad script; diff the manifest.

Traps:
- The OTel Go modules move as one train: pin compatible versions of the SDK and the contrib packages, and say
  so.
- The skill names follow whatever B1 found for check 4 (its As built).

Not in O1: routing text (R1).

Gate (local): B1's four commands.

Commit: `feat(be-go): observability-engineer-go, opentelemetry-go, structured-logging-go (020 O1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### R1 — Every routing reference names `be-go` beside `be-dotnet`, and `be-python` as frozen (general-purpose, docs)

````
Depends on: O1
Agent: general-purpose · Stack: docs

Task R1 of docs/plans/020-be-go-lane.md: make every kept file route backend work to be-dotnet or be-go, name
be-python only as frozen, and teach qa-dotnet to drive a non-.NET service.

Deliverable: every row of §4 holds. §6's second grep prints nothing, and every line its first grep prints is
a non-routing mention (a file glob, a description of what a frozen lane's project may hold) listed in your As
built.
qa/dotnet/skills/api-project-setup/references/non-dotnet-service.md exists and is linked from
api-project-setup/SKILL.md and qa/dotnet/agents/qa-api-dotnet.md. B1's gate passes.

Read, in this order:
1. CLAUDE.md ("Backend code rules").
2. The plan: §4, D1, D2, D3, task R1, and "Close-out — every task".
3. docs/plans/implemented/019-freeze-legacy-lanes-and-ai-lanes.md §4 (the routing rule) only.
4. Run §6's two greps, then read each hit's paragraph.
5. qa/dotnet/skills/api-project-setup/SKILL.md and qa/dotnet/agents/qa-api-dotnet.md.

Build:
- Each §4 row, edited by hand. Every grep hit, not only the rows.
- non-dotnet-service.md: Testcontainers for .NET's generic ContainerBuilder over the service's image, with
  WithWaitStrategy on its health endpoint, the mapped port as API_BASE_URL, and the stop in
  [OneTimeTearDown]. For a CI host without Docker, a prebuilt binary started with Process.Start and polled
  for health. Black-box: nothing Go-specific beyond the image or binary.
- CLAUDE.md's Backend code rules fence: the Go clause and D3's exception, as §4 states them.

Traps:
- Never rewrite the frozen plugins' folders (019 §4 plus backend/python/), docs/plans/implemented/,
  docs/audits/ or tools/fixtures/.
- A list of current backend agents names be-dotnet and be-go. be-python appears only after "on a project
  that still uses one" or in a frozen-lanes line.

Not in R1: README, catalog and the rest of CLAUDE.md (M1).

Gate (local):
  B1's four commands
  python3 tools/qa-version-check.py
  §6's two greps (the second prints nothing; each line of the first is listed in As built)

Commit: `docs(routing): be-go beside be-dotnet, be-python frozen, qa-dotnet drives any service (020 R1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### M1 — The catalog, README, CONTRIBUTING and `CLAUDE.md` describe Go and the seventh frozen plugin (general-purpose, docs)

````
Depends on: R1
Agent: general-purpose · Stack: docs

Task M1 of docs/plans/020-be-go-lane.md: describe the new lineup in the library's own docs.

Deliverable:
- README.md lists be-go in the install block and the backend commands table (/be-go, /be-go:audit,
  /be-go:observability), and moves be-python into "Frozen lanes" with be-dotnet or be-go as the move-to.
- docs/skills-catalog.md lists every be-go skill and agent.
- CLAUDE.md:
  - "Stack defaults": Backend is .NET or Go; the Python worker line moves into the frozen lanes;
  - "Version policy": D6's Go line;
  - "Test runners": adds go test + testify;
  - Test code rules: D5's Go clause;
  - the Repository map: the backend/ row reads be-dotnet · be-go with be-python frozen, the count is 27
    (seven frozen), and the observability/ row names be-go.
- CONTRIBUTING.md is checked, and changed only where it lists the backend lanes.

Read, in this order:
1. CLAUDE.md, whole.
2. The plan: §2, §3, D1, D5, D6, task M1, every As built note so far, and "Close-out — every task".
3. README.md: the install block, the backend commands table, "Frozen lanes".
4. docs/skills-catalog.md: the backend and observability sections.
5. CONTRIBUTING.md.

Traps:
- Keep 019's switch steps in "Frozen lanes" as they are; be-python gets one row.
- Every version written into CLAUDE.md is the one B1 cited (D6), not a new lookup.

Not in M1: new skill content. A gap found here goes to G1's Status as a follow-up.

Gate (local): B1's four commands, plus §6's manifest script.

Commit: `docs: README, catalog, CLAUDE.md and CONTRIBUTING for be-go and the frozen be-python (020 M1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### G1 — The whole sweep, and filing the plan (general-purpose, docs)

````
Depends on: M1
Agent: general-purpose · Stack: docs

Task G1 of docs/plans/020-be-go-lane.md: run §6 on the whole tree, fix what fails, and file the plan.

Deliverable: every command in §6 passes on the merged tree, and the plan is filed.

Read, in this order:
1. CLAUDE.md.
2. The plan: §6, every task's As built notes, ## Decisions (anything dated after 2026-12-17), task G1, and
   "Close-out — every task".

Gate (this is the last runnable task, so it runs the whole set once more across the plan, in order): the
commands in §6.

Fix loop: run §6 once. Fix each failure at the narrowest file, rerun only what failed, then run §6 once more
to close. Merge master into the plan's branch (close-out step 6) when the plan ran on one.

Then:
- Status: what the plan delivered, and as unverified that no session has loaded be-go or run /be-go:rules.
  The user restarts, types /be-go, and installs it in the first Go project.
- You are the last task. Deleting your block files the plan: git mv it to docs/plans/implemented/ in the same
  follow-up commit.

Commit: `docs: 020 sweep green, As built and final Status (020 G1)`.
Close out per the plan's "Close-out — every task" before you stop.
````
