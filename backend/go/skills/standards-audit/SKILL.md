---
name: standards-audit
description: Use when auditing a whole Go service against be-go conventions into a re-runnable docs/audits/ report, read-only. Triggers "audit our Go service". Not for one diff (conventions-review).
disable-model-invocation: true
---

# be-go Conformance Audit

Audit an existing **Go service** against the conventions this plugin defines — the global + backend code rules in `CLAUDE.md` plus the hard rules in the nine be-go rule files and each `backend/go/skills/*` skill, and the two observability invariants the bundled `observability/*` skills own — and produce **one saved report**: every finding evidenced at `file:line`, severity-tabled, mapped to the skill that owns the fix.

**Read-only analysis on product code.** The audit points; the `be-go` agent fixes.

State the mode — Mode A (baseline) or Mode B (re-audit) — and the target path in the first line of output.

## Read before sweeping

1. **[`engineering/standards-audit-engine`](../../../../engineering/standards-audit-engine/SKILL.md)** — the engine: Mode A/B rounds, the artifact contract, evidence rules, severity semantics, grouping/coverage policy, the 5 steps, the hostile self-review. **Read it first.**
2. [`references/conformance-checklist.md`](references/conformance-checklist.md) — the 15 lettered sections (A–O) and every check, one row per rule of the nine rule files. **Read end-to-end** before Step 2.
3. `engineering/standards-audit-engine/references/report-template.md` — the Round-1 / Round-N skeletons. Read before Step 3.

Load the **owning skill** (named per section in the checklist) whenever a check is ambiguous, version-keyed, or you are about to write its fix direction. The per-file form of these conventions is the be-go rule files (`.claude/rules/be-go/`, else `backend/go/skills/rules/`). When the checklist and a rule file or skill disagree, **the rule file, then the skill, wins** — and report the disagreement.

Report path: `docs/audits/<NNN>-be-go-conformance-r<N>.md`.

## The fence — what this is not

| Job | Owner |
|---|---|
| Review one file / one diff, inline severity table, no artifact | [`conventions-review`](../code-review/SKILL.md) — it checks a diff against the rule files; this skill sweeps the whole service |
| Code vs a written spec / stories / ACs | `engineering:audit-spec` (or the `code-auditor` agent) |
| "How does feature X actually work / where is it defective" | `engineering:audit-feature` |
| Auditing the **API, journey and end-to-end suite** that drives this service | **peer** `qa-dotnet:standards-audit` — section K audits the Go-side unit and integration tests only |
| Attacking authz / injection (proving exploitability) | **peer** `qa-security` — section G inventories the gates; it does not attack them |
| Schema / DDL / index design, cross-engine migration strategy | **peer** `data-architect` — section F covers pgx, sqlc and goose mechanics only |
| Applying any fix found here | the `be-go` agent (Mode FIX / EXTEND) |

## Step 0 — the Go version lane *(never skip)*

```bash
git ls-files -- '*go.mod' '*go.work'                     # modules and workspace
git grep -nE '^(go|toolchain) ' -- '*go.mod' '*go.work'  # the go and toolchain lines
go version 2>/dev/null; git ls-files -- '*.golangci.y*ml' '*sqlc*.y*ml' 'api/*.y*ml' '*oapi-codegen*.y*ml'
git grep -hE '^\s+(github\.com/(go-chi/chi|jackc/pgx|pressly/goose|caarlos0/env|shopspring/decimal|stretchr/testify|auth0/)|go\.opentelemetry\.io/otel|golang\.org/x/(text|oauth2))' -- '*go.mod' | sort -u
git ls-files -- '*/migrations/*.sql' | head -3; git log --oneline -5
```

Record: **`go` and `toolchain` line per module** (1.27 primary / 1.26 supported / below 1.26 flagged) · **module topology** (one module, several, a `go.work`) · **router** (chi / `net/http` only) · **contract generator** (oapi-codegen, strict server) · **persistence** (pgx + sqlc + goose, or another) · **config library** · **decimal library and a `Money` type** · **auth SDK** · **OTel present?** · **lint config version** (`version: "2"` or a v1 file or none) · **layout** (`cmd/<app>`, `internal/<module>`).

**The version rule binds every finding.** Go 1.27 is primary, 1.26 supported. Never flag a 1.26 module for lacking a 1.27 form (the standard `uuid` package, `httptest.NewTestServer`, `synctest.Sleep`), and never propose one as a fix. A **mixed `go` line across modules** is itself finding A2, not a licence to audit every module against the highest line present. A project already on `sqlx`, `database/sql`, another decimal library or another config library keeps it: apply the rule files' transaction, error-mapping, migration and money rules to it, and do not report the library as a finding.

Then read 2–3 representative files (a handler, a service, a store with its `InTx`, `cmd/<app>/main.go`) to calibrate conventions.

## Step 1 — applicability

| Section | Applies when | Probe |
|---|---|---|
| F (persistence) | pgx, sqlc or goose is present | `git grep -lE 'jackc/pgx\|pressly/goose' -- '*go.mod'`; `git ls-files -- '*sqlc*.y*ml'` |
| G (API) | The service exposes HTTP | `git grep -lE 'go-chi/chi\|http\.Handler\|http\.Server' -- '*.go'` |
| H (contracts) | An OpenAPI document or a generated file exists | `git ls-files -- 'api/*.y*ml' '*.gen.go' '*oapi-codegen*.y*ml'` |
| I (jobs) | A loop, worker, relay or consumer exists | `git grep -lE 'errgroup\|time\.NewTicker\|for \{' -- '*worker*.go' '*job*.go' '*/jobs/*.go'` |
| J (money) | Any amount, price, fee, rate or balance in code or schema — **a float amount is J1 with no money package present** | `git grep -liE 'amount\|price\|fee\|balance\|shopspring/decimal\|/money' -- '*.go' '*.sql'` |
| M (lint) | Always — **no config is M1**, not N/A | `git ls-files -- '*.golangci.y*ml'` |
| N (observability) | Always — **absence is N1**, not N/A | `git grep -lE 'go\.opentelemetry\.io/otel\|log/slog' -- '*go.mod' '*.go'` |

A–E, K, L and O apply to every Go service. Sections that are N/A must name the probe that decided it.

## Step 2 onward

Sweep section by section in the engine's order. A *Find it with* lead is a place to read, never a finding: open the code, cite `file:line`, tag `#confirmed` or `#inferred`, and name the search behind every negative claim. A row marked *opt-in run* executes the project's tools (`go test`, `go vet`, `golangci-lint`, `govulncheck`, `sqlc diff`): run it only when the user opted in for this audit, and let it corroborate a code trace, never replace it. Where a run is not opted in, read CI's config and its latest run instead, and say that was the evidence.
