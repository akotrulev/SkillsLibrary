---
name: standards-audit
description: Use when auditing a whole .NET service against be-dotnet conventions into a re-runnable docs/audits/ report, read-only. Triggers "audit our .NET service". Not for one diff (conventions-review).
disable-model-invocation: true
---

# be-dotnet Conformance Audit

Audit an existing **.NET service** against the conventions this plugin defines — the global + backend code rules in `CLAUDE.md` plus the hard rules each `backend/dotnet/skills/*` skill owns, and the two observability invariants the bundled `observability/*` skills own — and produce **one saved report**: every finding evidenced at `file:line`, severity-tabled, mapped to the skill that owns the fix.

**Read-only analysis on product code.** The audit points; the `be-dotnet` agent fixes.

State the mode — Mode A (baseline) or Mode B (re-audit) — and the target path in the first line of output.

## Read before sweeping

1. **[`engineering/standards-audit-engine`](../../../../engineering/standards-audit-engine/SKILL.md)** — the engine: Mode A/B rounds, the artifact contract, evidence rules, severity semantics, grouping/coverage policy, the 5 steps, the hostile self-review. **Read it first.**
2. [`references/conformance-checklist.md`](references/conformance-checklist.md) — the 15 lettered sections (A–O) and every check. **Read end-to-end** before Step 2.
3. `engineering/standards-audit-engine/references/report-template.md` — the Round-1 / Round-N skeletons. Read before Step 3.

Load the **owning skill** (named per section in the checklist) whenever a check is ambiguous, version-keyed, or you are about to write its fix direction. The per-file form of these conventions is the be-dotnet rule files (`.claude/rules/be-dotnet/`, else `backend/dotnet/skills/rules/`). When the checklist and a rule file or skill disagree, **the rule file, then the skill, wins** — and report the disagreement.

Report path: `docs/audits/<NNN>-be-dotnet-conformance-r<N>.md`.

## The fence — what this is not

| Job | Owner |
|---|---|
| Review one file / one diff, inline severity table, no artifact | [`code-review`](../code-review/SKILL.md) — it checks a diff against the rule files; this skill sweeps the whole service |
| Code vs a written spec / stories / ACs | `engineering:audit-spec` (or the `code-auditor` agent) |
| "How does feature X actually work / where is it defective" | `engineering:audit-feature` |
| Auditing the **test suite** that covers this service | **peer** `qa-dotnet:standards-audit` — this skill audits production code only |
| Attacking authz / injection (proving exploitability) | **peer** `qa-security` — section I inventories the gates; it does not attack them |
| Schema / DDL / index design, cross-engine migration strategy | **peer** `data-architect` — section G covers EF Core mechanics only |
| Applying any fix found here | the `be-dotnet` agent (Mode FIX / EXTEND) |

## Step 0 — the .NET version lane *(never skip)*

```bash
ls *.sln **/*.csproj 2>/dev/null
cat Directory.Build.props Directory.Packages.props 2>/dev/null   # TFM + central package management
grep -rh "TargetFramework\|LangVersion\|Nullable\|TreatWarningsAsErrors" --include='*.csproj' --include='*.props' .
grep -rh "Microsoft.EntityFrameworkCore\|Npgsql\|SqlServer\|Serilog\|OpenTelemetry\|MediatR\|FluentValidation\|Polly" --include='*.csproj' --include='*.props' .
ls global.json 2>/dev/null; dotnet --version 2>/dev/null   # SDK pin
git log --oneline -5
```

Record: **TFM** (net10.0 / net11.0, an out-of-support net8.0 / net9.0, or a mix across projects) · **`Nullable`** enable/disable per project · **EF Core major** (must match the TFM major) · **DB provider** · **project topology** (layered / vertical-slice / single project) · **web framework** (controllers vs minimal APIs) · **logging stack** (Serilog / MEL) · **OTel present?** · **auth SDK** (Auth0 / Cognito / other / none) · **MediatR / FluentValidation / Polly present?** · **replicas**, from the deployment files (D12, H14, K9 and O7 depend on the number; unknown = say so and assume more than one)

**The version rule binds every finding.** .NET 10 LTS is primary and .NET 11 STS is supported. .NET 8 and 9 are out of support since 2026-11-10: that is one finding for the service (A3), with the upgrade as its fix direction. Never flag a net8 project for lacking a net9/net10 API (e.g. `Activity.AddException` is net9+: on net8 `RecordException` is the only form, and only from net9 is it obsolete). A **mixed-TFM solution** is itself finding A2, not a licence to audit every project against the highest TFM present.

Then read 2–3 representative files (a controller/endpoint, a service, the `DbContext` + one configuration) to calibrate conventions.

## Step 1 — applicability

| Section | Applies when | Probe |
|---|---|---|
| G (persistence) | EF Core is referenced | `grep -rl EntityFrameworkCore --include='*.csproj' .` |
| I (service-side auth) | An auth SDK / JWT bearer wiring exists. The tenant rows (I12, I16–I21) need several tenants in one database instead | `grep -rl "AddJwtBearer\|AddAuthentication" --include='*.cs' .`; `grep -rli "tenant_\?id" --include='*.cs' .` |
| L (observability) | Serilog and/or OpenTelemetry referenced — **absent is finding L1**, not N/A | `grep -rl "Serilog\|OpenTelemetry" --include='*.csproj' .` |
| H (API contract) | The service exposes HTTP | `grep -rl "MapControllers\|MapGet\|ApiController" --include='*.cs' .` |
| B3, B6 (handlers) | Handler classes or MediatR exist | `grep -rl "Handler\b" --include='*.cs' .`; `grep -rl MediatR --include='*.csproj' .` |
| G32–G34 (audit trail) | The service records who changed what. No trail where someone will ask is an open question, not a finding | `grep -rli "audit_\?\(entry\|log\|trail\)" --include='*.cs' .` |
| O (caching) | Anything is cached | `grep -rl "HybridCache\|IMemoryCache\|IDistributedCache\|IFusionCache\|OutputCache\|IConnectionMultiplexer" --include='*.cs' .` |

A–F, J, K, M, N apply to every .NET service. Sections that are N/A must name the probe that decided it.
