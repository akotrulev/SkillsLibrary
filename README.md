# SkillsLibrary

A shared library of Claude skills and rules for backend, frontend, DevOps, observability, QA, security, data, and agent-tooling work. Designed to be consumed by Claude Code, Claude Desktop, and CI agents across multiple repos.

## How to use

### Install as a Claude Code plugin (recommended)

The repo is a Claude Code plugin marketplace of **27 plugins**. Add it once, then install **one plugin per category** for your project — `qa-*`, `fe-*`, `mobile-*`, `desktop-*`, `be-*`, `ai-*` are the categories with several stacks; every other plugin is its own category. Claude Code handles fetching and updates, no cloning or syncing required.

**Shared layers install themselves.** Anything used by more than one category lives in exactly one plugin, and the others declare it as a `dependency`:

| Plugin | Pulls in |
|---|---|
| `qa-*` · `be-*` · `devops` · `product` | `engineering` |
| `ai-*` | `engineering` + `tooling` |
| `fe-*` · `mobile-*` · `desktop-*` | `engineering` + `design` |
| `data` · `tooling` · `training-data` · `penetration-testing` · `security-governance` | nothing |

`engineering` is the technical workflow (debugging, verification, audits, changing untested code); `product` is planning, documentation, requirements and business analysis, enabled per project; `design` is the visual/UX craft layer with the `ui-ux-pro-max` design corpus. Installing a plugin installs its dependencies too; enabling them per project is covered below. **A stack plugin brings `engineering` (and `design` for `fe-*`, `mobile-*` and `desktop-*`), not `product`.** Enable `product` in a project that plans, documents or writes requirements; without it, a stack agent that hands off to `/product:plan-system`, `/product:plan-feature` or `solution-planner` says so and stops, while the files it loads by path (such as the plan format) still resolve.

```shell
/plugin marketplace add akotrulev/SkillsLibrary
/plugin install engineering@skills-library         # technical workflow: debugging, verification, audits, untested code
/plugin install product@skills-library             # planning, documentation, requirements, business analysis: refine, feature, plan, document
/plugin install design@skills-library              # visual/UX craft layer + ui-ux-pro-max corpus + design audit
/plugin install qa-dotnet@skills-library           # complete .NET 10 / C# QA toolkit (8/9 supported)
/plugin install fe-react@skills-library            # complete React 19 frontend toolkit (Next.js 16 / Vite; React 18 on Vite)
/plugin install mobile-react-native@skills-library # React Native + Expo (SDK 57) mobile toolkit
/plugin install mobile-ios@skills-library          # Swift / SwiftUI iOS toolkit
/plugin install mobile-android@skills-library      # Kotlin / Jetpack Compose Android toolkit (+ Kotlin Multiplatform)
/plugin install desktop-macos@skills-library        # Swift / SwiftUI macOS toolkit (+ AppKit lane)
/plugin install desktop-windows@skills-library      # WinUI / C# Windows 11 toolkit (+ WPF, WinForms, C++/WinRT)
/plugin install be-dotnet@skills-library           # .NET 10 backend toolkit: APIs, EF Core, caching, performance, background work, money, auth, unit tests, rules, audit
/plugin install be-go@skills-library               # Go 1.27 backend toolkit: chi + pgx + sqlc services, concurrency, money, unit tests, rules, audit, OTel + slog
/plugin install ai-typescript@skills-library       # TypeScript agent loops and AI libraries: Anthropic SDK, Claude Agent SDK, Vercel AI SDK, scripted-model tests
/plugin install ai-python@skills-library           # Python agent loops and AI libraries: Anthropic SDK, Claude Agent SDK, pytest with a scripted model
/plugin install devops@skills-library              # platform / delivery lane: docker, kubernetes, IaC, cloud deploy, CI hosts + infra security
/plugin install data@skills-library                # complete database-engineering toolkit (8 engines)
/plugin install penetration-testing@skills-library # offensive kill-chain + purple-team detection validation
/plugin install security-governance@skills-library # defensive/blue-team + CISO-altitude posture toolkit
/plugin install training-data@skills-library       # LLM/VLM training-data engineering toolkit
/plugin install tooling@skills-library             # turn a project into an agent-drivable MCP server / CLI
```

### Configure per project, not globally

Install at user scope, keep every `skills-library` plugin `false` in `~/.claude/settings.json`, and enable the project's set in the project's `.claude/settings.json` — the higher scope wins per plugin:

```json
{ "enabledPlugins": { "be-dotnet@skills-library": true, "fe-react@skills-library": true, "qa-dotnet@skills-library": true,
                      "engineering@skills-library": true, "product@skills-library": true, "design@skills-library": true } }
```

**List `engineering` (and `product` where the project plans or documents, `design` for `fe-*` / `mobile-*`) explicitly.** A dependency is installed with its dependent, but an explicit `false` at user scope still wins: with the global `false` above, `claude plugin list` run inside the project shows `engineering` and `design` disabled unless the project enables them itself (verified 2026-10-11). Check a project with `claude plugin list --json` from its root.

**Enabling is not installing.** `enabledPlugins` only switches a plugin on. A session loads it at start only when the plugin is installed at user scope or for that project. A plugin installed for other projects only is enabled here and still missing: its commands are unknown, `/reload-plugins` loads it into the running session, and the next session starts without it again. Install it once from the project root with `claude plugin install <plugin>@skills-library --scope project` (`--scope local` where the project keeps its Claude settings untracked). A git worktree of the project uses the project's install (verified 2026-11-24, Claude Code 2.1.331).

### Install the rules, once per project

A plugin's coding and document standards are **Claude Code rules**: files with `paths:` frontmatter that load on their own once a session (or a subagent) reads or edits a matching file, so a session pays only for the standards its files need. Plugins cannot ship rules, so each plugin that has them carries an install command that copies them into `.claude/rules/<plugin>/`. Run it once per enabled plugin and commit the folder; re-run it after a plugin update to compare (it never overwrites a copy the team edited without asking).

A model can run them too: asked to "set up this project", it reads `enabledPlugins` in `.claude/settings.json`, installs each enabled plugin that has no install for the project (a plugin installed this way loads after `/reload-plugins` or a restart) and runs `<plugin>:rules` for each enabled plugin in the table. One argument answers the edited-copy question in advance (`replace`, `keep`, or `beside` to write the plugin's copy as `<name>.plugin`); with no argument and nobody to ask, it takes `beside`, changes no paths and reports what is waiting for you.

| Command | Loads when a session touches |
|---|---|
| `/be-dotnet:rules` · `/be-go:rules` | the stack's source, persistence, test and config files |
| `/ai-typescript:rules` · `/ai-python:rules` | the lane's source, test and config files |
| `/fe-react:rules` | components, hooks and stores, data code, Server Actions and `proxy.ts`, forms, styles, tests, config |
| `/mobile-ios:rules` · `/mobile-android:rules` · `/mobile-react-native:rules` | the app's source, UI, persistence, tests, localisation |
| `/desktop-macos:rules` · `/desktop-windows:rules` | the app's source, UI, persistence, tests, localisation |
| `/qa-dotnet:rules` | test suites, page objects, API clients, test CI jobs |
| `/data:rules` | SQL, schema and migration files (engine files only for the engines the project uses) |
| `/devops:rules` | Dockerfiles, compose, Kubernetes/Helm, Terraform/Bicep, build and deploy pipelines, env/config files |
| `/engineering:rules` | `docs/audits/` rounds |
| `/product:rules` | `docs/plans/*.md` (implementation plans, and system plans `*-system.md`), `docs/features/` documents, `docs/business-model/**`, and a story backlog's `stories.md` |
| `/design:rules` | design-token files and UI message catalogs |
| `/security-governance:rules` | `docs/security/**`, detection rules, WAF/CRS config |
| `/training-data:rules` | dataset `*.jsonl` and manifests, dataset cards and audits |
| `/tooling:rules` | `docs/specs/*-tool-contract.md` |

Each install also finds where the project really keeps those files and proposes wider globs, and lists any line of the project's `CLAUDE.md` that disagrees; the project wins. In the `be-*`, `fe-*`, `mobile-*`, `desktop-*` and `qa-*` plugins the rules also name the lint rule or compiler setting that enforces each house rule it can, in an `Enforced by the build` table (a rule file of its own, or a section of the stack's config rules); `<plugin>:rules` reports any house rule the table cannot enforce as `Not enforced by the build`. `penetration-testing` has no rules: its engagement records are gated by its agents. A rule shows in `/memory` once the session has read a matching file.

### Switching from `dev` and `business-analysis`

The `dev` and `business-analysis` plugins are gone, with no alias. `dev` became two plugins, and `business-analysis` joined one of them:

| Was | Is now |
|---|---|
| `dev` (debugging, verify, audits, quality-constraints, source-grounding, writing-for-agents) | `engineering` |
| `dev` (feature interview, planning, documentation) and `business-analysis` | `product` |
| the rules skills of `dev` and `business-analysis` | `engineering:rules`, `product:rules` |
| the project folders `.claude/rules/dev` and `.claude/rules/business-analysis` | `.claude/rules/engineering` (audits), `.claude/rules/product` (everything else) |

Per project:

1. In `.claude/settings.json` `enabledPlugins`, replace `dev@skills-library` with `engineering@skills-library`. Add `product@skills-library` where the project plans or documents. Replace `business-analysis@skills-library` with `product@skills-library`. Where the plugins are installed per project, install the new ones from the project root (see "Configure per project").
2. Restart the session, then run `engineering:rules` and `product:rules`. They install the new folders and then retire the old rules files. A copy is deleted only when it is identical to the plugin's, and **every old copy now differs** (the plugin's files name the new plugin and paths), so each one is asked about: replace it, keep it, or write the plugin's copy beside it as `<name>.plugin`. Pass `replace` to take the plugin's copies without being asked.
3. Commit `.claude/rules/` where the project commits its settings.

Skill and command names do not change, only the plugin prefix: a skill or command that was typed with the `dev` or `business-analysis` prefix is now typed with `engineering` or `product`, by what it does (technical workflow and audits to `engineering`; the interview, planning, documentation, requirements and business analysis to `product`). The `be-` prefix is gone from the two documenter agents: they are `documenter` and `feature-documenter`.

### Typing names

Skills and commands are `/<plugin>:<name>`. A bare `/<name>` works while only one enabled plugin has that name; when two do (for example `forms` in `fe-react` and `mobile-react-native`), type the plugin-qualified form. A plugin's front-door command is the plugin's own name (`/fe-react`, `/be-dotnet`, `/data`, `/devops`), so a bare `/fe-react` keeps working. Skill names are the topic only — the plugin namespace already carries the domain and the stack.

**One self-contained QA plugin, `qa-dotnet`** (the frozen `qa-java` and `qa-typescript` keep the same shape; see Frozen lanes). It is a complete QA toolkit for .NET: it bundles every discipline (API / UI / mobile / performance / LLM authoring and review, BDD living documentation, deep verification, contracts, chaos, feature flags) **plus** the shared, cross-cutting capabilities that used to be separate peer plugins:

- **Manual QA** — the language-agnostic `qa/manual` process skills and the `qa-test-case-designer`, `qa-test-planner`, `qa-feature-spec-writer`, `qa-explorer` and `qa-manual-tester` agents (test-basis analysis, business-first test design — end-to-end journeys, rules and calculations before field validation — cross-feature test design, hands-on exploration of a running web or mobile app, executable runbooks that carry a suite out across API, UI and DB, test-case / test-plan / bug-report / charter writing).
- **Test audit** — `test-audit`, a read-only sweep that ranks tests by upkeep against protection and saves findings to `docs/audits/`.
- **Security** — the cross-stack, OWASP-mapped `qa/_shared` scanner gates (ZAP, SAST, secrets, container/IaC, API fuzzing, Nuclei, TLS), the agent-driven `source-audit` (the bundled `security-audit` workflow), the stack-native security skills (BOLA/IDOR/BFLA access-control matrix, ZAP baseline, SCA), and the `qa-security` orchestrator agent.
- **CI/CD** — the stack's `ci-pipelines` skill (GitHub Actions / Azure Pipelines / GitLab CI), the language-agnostic `ci-conventions`, and the `qa-cicd-<stack>` agent.
- **Reporting** — Allure results wiring + flaky-test detection/quarantine and the `qa-reporting-<stack>` agent.

So installing a single plugin gives you the stack's authoring/verification skills, its api/ui/mobile/performance/llm/bdd agents, and the manual / security / cicd / reporting skills and agents — no peer plugins to add. (Each stack ships `mobile-project-setup`, which stands up a runnable Appium 3 test project from zero; .NET additionally ships `*-project-setup` skills for a complete runnable .NET 10 test solution (8/9 supported).)

**The other plugins:**

- **`fe-react`** — the React + TypeScript frontend **development** stack: Next.js 16 App Router on React 19 first, a Vite SPA on React 19 or 18 with React Router 8 or 7 second, shadcn/ui + Tailwind by default. It holds 25 `fe-react` skills with their references, eight rule files (`/fe-react:rules`), the step-by-step `fe-react` agent, `auth/auth0-react`, `product-analytics` (`/fe-react:product-analytics`) and the bundled React performance, composition and view-transitions rule sets. The `design` craft skills arrive through the `design` dependency. `/fe-react:audit` is a read-only conformance sweep of an existing codebase against every convention the plugin defines, saved as a re-runnable findings report in `docs/audits/`. An eval suite in `frontend/react/evals/` compares Claude's React code with and without the plugin (CONTRIBUTING.md, "Evals"). Both `fe-*` plugins get the **`design-auditor`** agent (`/design:audit`) through `design` — the one-call, read-only sweep of the whole UI across every design altitude at once (visual identity, tokens, IA, Nielsen heuristics, flow friction, responsiveness, UI-code guidelines, copy voice, charts, icons, brand fidelity, **design-time accessibility**, **ethical patterns**, **AI-feature UX**, **motion**, **landing structure**), every section judged against the `ui-ux-pro-max` design corpus, with its own screenshot capture per user task (Playwright MCP by default, Claude in Chrome as the backup), cross-altitude deduplication, and re-runnable rounds in `docs/audits/`.
- **`be-dotnet`** — the .NET (10 LTS primary / 11 STS supported; 8 and 9 are out of support) backend stack: `api` (a whole service host, endpoints, validation, one error shape, limits, secure coding) / `patterns` (Strategy, Repository, plain handlers, and the decision guides: cache or index, queue or broker, EF or SQL …) / `patterns-apply` (their recipes, with Decorator, Factory, Specification, Options, pipelines and module boundaries) / `persistence` (EF Core on PostgreSQL and SQL Server: an index for every query, keyset paging, concurrency tokens, transactions, bulk load, migrations, tenants, an audit trail) / `caching` (`HybridCache`, output caching, `ETag`) / `performance` (a number before and after, pools and timeouts, containers) / `concurrency` (background work, outbox, idempotent consumers, resilience) / `money-and-time` (minor units, rounding, splitting, business days) / `unit-testing` (NUnit 4 + NSubstitute + `FakeTimeProvider`) / `auth0` and `cognito` (JWT validation, policies, Client Credentials) / `rules` (nine path-scoped rule files, one of them an analyzer table) / `conventions-review` / `standards-audit` (`/be-dotnet:audit`), the .NET `opentelemetry` and `structured-logging` (Serilog) skills with the shared Grafana-stack skills, the stack-agnostic `pattern-catalog` and `architecture-review`, and three agents: the step-by-step `be-dotnet`, the read-only `be-dotnet-reviewer` that it starts for a risky change, and `observability-engineer-dotnet`. Every C# sample is an excerpt of code that compiles (`tools/dotnet-samples`, checked by `tools/dotnet-sample-check.py`). Planning and reverse-documentation (`/product:plan-system`, `/product:document-system`) come from `product`, which a project enables itself.
- **`be-go`** — the Go (1.27 primary / 1.26 supported) backend stack for chi + pgx + sqlc services, written for Go rather than translated from .NET: `patterns` (the design decisions Go turns on: interfaces declared by the consumer, error values, zero-value safety, domain types, pitfalls) / `patterns-apply` (a contract-first service skeleton: oapi-codegen strict server, one RFC 9457 error mapper, Auth0 JWT validation, an outbound client, module boundaries) / `persistence` (pgx pool, sqlc, goose, one transaction helper, row-level security, outbox, and the Go-internal real-database tests behind `//go:build integration`) / `unit-testing` (`testing` + testify, table tests as the only loop, `testing/synctest`, `rapid`, fuzzing, an 80% statement floor) / `concurrency` (goroutine ownership, `context`, background jobs, ordered shutdown) / `performance` (benchmarks, pprof, `GOMEMLIMIT`, PGO) / `money` (`int64` minor units and `shopspring/decimal`, never a float) / `rules` (nine path-scoped rule files and a `.golangci.yml`) / `conventions-review` / `standards-audit` (`/be-go:audit`), the Go `opentelemetry` and `structured-logging` (`log/slog`) skills with the shared Grafana-stack skills, and the step-by-step `be-go` and `observability-engineer-go` agents. There is no `qa-go`: API and end-to-end tests of a Go service are written in C# by `qa-dotnet` against the running service. Planning and reverse-documentation come from `product`, which a project enables itself.
- **`ai-typescript`** — the TypeScript (Node 24 primary / 22 supported) **AI-engineering** stack for agent loops and AI libraries on the Anthropic TypeScript SDK, the Claude Agent SDK or the Vercel AI SDK: `agent-design` (the stack-neutral rules: one loop per agent, typed tools with one result envelope, tool-error repair, per-principal isolation, turn/cost/time budgets with a kill switch, stable prompt prefixes, human approval on consequential tools, what is logged), `agent-runtime` (SDK syntax read from the vendors' pages), `unit-testing` (Vitest with a scripted model, a fake clock and a no-spend guard, 80% branch floor), `conventions-review`, the `rules` installer and the step-by-step `ai-typescript` orchestrator agent. Depends on `engineering` and `tooling`; MCP servers go through `tooling:mcp-builder`, real-model evals through `qa-dotnet`, on-screen AI behaviour through `design:ai-experience`. In the manifest its `category` is `development`; the surface check's `ai` stack category comes from the name prefix.
- **`ai-python`** — the Python (3.13 primary / 3.12 and 3.14 supported) twin of `ai-typescript` on the Anthropic Python SDK and the Claude Agent SDK: the same `agent-design`, plus `agent-runtime`, `unit-testing` (pytest with a scripted model, an injected clock and a no-spend guard), `conventions-review`, `rules` (uv, ruff, `mypy --strict`, pydantic at every tool and model boundary) and the `ai-python` agent. MCP servers go through `tooling:mcp-builder`'s Python lane. The sandboxed upload worker stays with the frozen `be-python`.
- **`devops`** — the platform / delivery lane, the path from a built service to a running one: 9 cloud/CI-keyed skills (docker, kubernetes, infrastructure-as-code, aws-deployment, azure-deployment, github-actions, gitlab-ci, azure-pipelines, environment-config) and two stack-agnostic agents — **`devops-engineer`** builds, **`devops-auditor`** audits read-only. Unlike the stack-first plugins these skills are keyed to *tools* rather than languages, so picking which to load **is** the design decision: both agents inspect the repo, derive what the workload requires, and **confirm the tool stack (or the audit scope) with you before loading a single skill**. `/devops:audit` is the read-only conformance sweep of an existing setup — image, IaC, k8s, deploy target, pipeline, identity, secrets — saved as a re-runnable findings report in `docs/audits/`. OIDC / Workload Identity Federation throughout; no static cloud credentials anywhere.
- **`penetration-testing`** — the **offensive** half of the `security/` domain, language-agnostic throughout (every tool is a Docker/CLI binary). Seven kill-chain skills — recon-enumeration, initial-access, privilege-escalation, lateral-movement, credential-attacks, post-exploitation, penetration-testing:reporting — plus the two purple-team skills (`atomic-simulation` detonates known ATT&CK techniques, `detection-validation` then asserts the SIEM/alert actually fired). Three agents: **`penetration-tester`** runs the full chain to prove an attacker could chain findings into impact, **`security-test-planner`** sequences an assessment across every lane before it starts, and **`purple-team-engineer`** re-runs technique sets on a cadence to catch detection drift. **The safety model is load-bearing and non-optional:** every run refuses to start without a committed engagement scope file (`docs/security/engagement-<NNN>.md` — in-scope hosts, hard exclusions, blast-radius cap, window, named authorizer), re-reads it before every step, treats authorization as expiring rather than cached, requires per-act opt-in for anything irreversible, **never** does DoS, redacts all recovered loot out of the report, logs every action, verifies cleanup, and halts mid-run rather than quietly narrowing scope. Spines are MITRE ATT&CK Enterprise + CVSS. It finds and retests; it never remediates.
- **`security-governance`** — the **defensive / blue-team** half, at CISO altitude. Four governance skills: `detection-engineering` (vendor-neutral Sigma rules as code, unit-tested against a true-AND-benign log sample before deploy, each mapped to a pinned ATT&CK technique), `security-hardening` (nonce + `strict-dynamic` CSP, the OWASP Secure Headers baseline, OWASP CRS on Coraza/ModSecurity rolled out detection-only → tuned → blocking), `secrets-hardening` (rotate-first-purge-second, the two-slot rotation runbook, Vault/ESO/SOPS wiring, dynamic over static-and-rotated), and `compliance-evidence-mapping` (the library's own controls and tests mapped to SOC 2 / PCI DSS 4.0.1 / ISO 27001:2022 / GDPR — it **maps, never certifies**). The **`security-architect`** agent is the roll-up: it consumes findings from *every* lane, normalizes offensive CVSS against the library severity table onto one risk band, and produces one posture picture — risk register, ATT&CK coverage map, evidence register with gaps, leverage-ordered roadmap. `/security-governance:audit` is its read-only conformance sweep (14 sections, 127 checks). It authors governance artifacts and prescribes; it never runs a scan and never edits application code.
- **`data`** — the database-engineering stack: 8 version-aware per-engine skills (PostgreSQL, SQL Server / Azure SQL, MySQL, MongoDB, Redis / Valkey, DynamoDB, Cosmos DB, Elasticsearch / OpenSearch), 4 cross-engine `_shared` skills (schema-design, migrations, caching-patterns, slow-query-fixes), and the step-by-step `data-architect` agent.
- **`training-data`** — the **LLM/VLM training-data engineering** domain: building the datasets a *small* model trains on, as distinct from `ai-development/` (apps built *on top of* a hosted model) and from QA's `ai-feature-testing` (which *tests* a model). Eight skills cover all four training stages (pretraining corpus, instruction/SFT, preference/DPO, evaluation sets) across both modalities (text and image-text), by curation and/or teacher-model synthesis as equal-weight lanes, over three shared foundations: the on-disk contract (`training-data:dataset-formats`), the quality gate (`training-data:data-quality`), and the synthesis engine (`training-data:synthetic-generation`). Two agents — the step-by-step **`dataset-engineer`** builder and the read-only **`dataset-auditor`**. Two invariants hold everywhere: **decontamination runs last and always** (no eval number is trustworthy until the train split has been checked against its eval targets — the teacher model is itself a prime contamination source), and **synthetic data is a flagged draft, never verified truth**. Out of scope: training the model and the training harness itself.
- **`tooling`** — the agent-drivable-surface lane: turn a project, or a chosen set of its functionalities, into something an agent (or a script, or a CI step) can drive **correctly on the first call**. Its one rule is *contract first, code second* — `tooling:capability-contract` reads the codebase's entry points and writes one reviewable contract document (capability table with a `file:line` source per row, typed inputs carrying their examples, an error table whose last column is *what the caller does next*, the multi-step flows, and the dependency + trust boundary), and `tooling:mcp-builder` / `tooling:cli-builder` then render **that** document mechanically into an MCP server and/or a subcommand CLI sharing one response envelope, one closed error vocabulary, clamped paging, and a gate on every destructive capability. MCP defaults to the TypeScript SDK (in-process for Node projects, a sidecar for anything reachable over HTTP, stack-native .NET / Spring AI only when the capabilities are in-process and unreachable otherwise), with a Python lane on the `mcp` SDK's `MCPServer` for Python services; the CLI matches the project's stack (commander · System.CommandLine · picocli, and `argparse` under uv for Python). One agent, `tooling-engineer`. Distinct from `ai-development/mcp-builder`, which wraps a **third-party API with no local codebase**.
- **`product`** — planning, documentation and business analysis, in one plugin (25 skills, 4 agents, 4 commands; depends on `engineering`). **Two planning front doors:** `/product:plan-system` (the `solution-planner` agent) turns a vision for a whole system into one system plan — vision and scope, a thin skeleton, epics, and a flat list of features, each with a paste-ready `/product:plan-feature` prompt — and `/product:plan-feature` takes one feature through the interview, an approved spec with its acceptance criteria and the implementation plan Plan Queue runs, then writes the result back into the system plan. The twelve skills that are only steps inside them are hidden. The **reasoning** lane (`product:knowledge-base`, `product:process-flow`, `product:state-grid`, `product:decision-table`, `product:dependency-map`, the 11-class `product:conflict-check` + the `business-analyst` agent) keeps a persistent per-project business model, detects conflicts between features, and audits a backlog written elsewhere.

### Frozen lanes

Seven plugins are **frozen**: `be-java`, `be-node`, `be-rust`, `qa-java`, `qa-typescript` and `fe-blazor` (2026-12-15), and `be-python` (2026-12-17). The library's defaults are .NET or Go for backends, .NET for QA, React for front ends, and TypeScript and Python for AI work.

- **Still registered and installable.** The manifest entry, folder, skills, agents and rules skill stay, so a project that enables one keeps working.
- **Marked.** Each manifest `description` starts `Frozen (<date>): no new projects.`, the date above.
- **Not maintained.** No new skill and no version bump; a change goes in only to keep the plugin loading.
- **Not offered.** No kept skill, agent, command or default names a frozen plugin for new work, and none is in the install block above.
- **Removed later**, one plugin at a time, once no project enables it.

| Frozen plugin | Move to |
|---|---|
| `be-java` · `be-node` · `be-rust` | `be-dotnet` or `be-go` (agent loops: `ai-typescript` or `ai-python`) |
| `be-python` | `be-dotnet` or `be-go` (the sandboxed upload worker keeps its plugin until its owner moves it) |
| `qa-java` · `qa-typescript` | `qa-dotnet` |
| `fe-blazor` | `fe-react` |

A project still on one keeps using `/<plugin>`, `/<plugin>:rules` and its agents unchanged. **Moving a project off a frozen lane:**

1. In `.claude/settings.json` `enabledPlugins`, set the frozen plugin to `false` (or remove it) and enable the replacement.
2. Install the replacement from the project root (`claude plugin install <plugin>@skills-library --scope project`) and reload the session.
3. Run the replacement's rules skill (`/be-dotnet:rules`, `/be-go:rules`, `/qa-dotnet:rules`, `/fe-react:rules`, `/ai-typescript:rules` or `/ai-python:rules`).
4. Delete the old `.claude/rules/<frozen-plugin>/` folder and commit `.claude/rules/` with the settings.

### The `engineering` and `product` plugins and the always-on internals

`engineering` registers 10 skills (`debugging`, `verify`, the audits `audit-spec`, `audit-feature` and `audit-architecture` — code against a spec, one feature traced without a spec, and a codebase's structure (shallow modules, forwarding layers, duplicated logic, tests tied to internals, drift from the glossary) — the working-discipline skills `quality-constraints` and `source-grounding`, `untested-code` — pin today's behaviour with tests before changing code that has none — `writing-for-agents` — the house standard for anything an agent reads — and `rules`), the `code-auditor` agent, which runs the three audit lanes, and `/engineering:audit`.

`product` registers 25 skills, 4 agents and 4 commands: the front-door skill `/product:plan-feature`; the twelve hidden steps the two front doors read by path (`scoping`, `epics`, `plan-blueprint` and `plan-epic-map` write the system plan's §2–§5; `plan-data-model`, `plan-experience`, `plan-api-surface` and `plan-integrations` write sections of a feature spec; `writing-plans` and `plan-session-budget` write the implementation plan; `stories` and `story-review` are read by `business-analyst`); the six reasoning skills; the three documentation skills (`doc-codebase-survey`, `doc-feature-trace`, `doc-business-model`); `notebooklm`; `domain-modeling` (the project glossary and ADRs, loaded by `/product:plan-feature` and `solution-planner`); `rules`; and the agents `solution-planner`, `documenter`, `feature-documenter` and `business-analyst`.

Three skills are **unregistered and loaded by path only** — they never appear in `/`, and every agent that needs one loads it from the installed repo checkout:

- **`engineering/standards-audit-engine`** — the shared engine behind the per-stack conformance audits. Where a stack's own audit is not authored yet it simply sits inert. Authored so far: `/qa-dotnet:audit`, `/be-dotnet:audit`, `/be-go:audit`, `/fe-react:audit`, `/mobile-<stack>:audit`, `/security-governance:audit` and `/devops:audit` (whose agent supplies its own rule sections, since devops is outside [`docs/plans/CONFORMANCE-AUDIT-PLAN.md`](docs/plans/CONFORMANCE-AUDIT-PLAN.md)'s scope); the rest roll out per that plan.
- **`engineering/agent-orientation-cache`** — the protocol every agent uses to persist its orientation pass to `docs/agent-context/<agent-name>.md` in your project and reuse it next run, re-deriving only what a git delta proves changed. It makes repeat invocations cheap without letting a stale map be mistaken for evidence.
- **`engineering/code-comments`** — the comment discipline every code-writing and code-reviewing skill applies: **no inline comments**, a short doc comment only where the name genuinely cannot carry the meaning *and* the flow is complex, nothing at all on trivia, and a stale comment deleted rather than updated. Test code adds one rule: the test name and the Arrange-Act-Assert shape *are* the explanation.

`auth/_shared/{auth0-concepts,oidc-concepts}` are reached the same way, through the stack `auth0` skills that load them. Pull updates later with `/plugin marketplace update skills-library`.

### Slash commands

**Commands are kept to the entry points that matter: every front-door agent, the `product` and `engineering` workflows, and the read-only audits.** A command is typed by a person: every command file carries `disable-model-invocation: true`, so it is not listed to the model, and a session reaches the same workflow on its own by delegating to the agent. Agents are normally picked up by description match, which is probabilistic; the command is the deterministic entry point for when you would rather *name* the workflow than hope for it. Each command loads its agent definition and runs that agent's step-by-step workflow. Called bare with no argument, it runs the agent's orientation pass against the current repo and asks what you need.

**Every skill is already slash-invocable as `/<plugin>:<name>`** — `/design:tokens`, `/product:decision-table`, `/qa-<stack>:bug-report-writer`, `/engineering:audit-feature` — except the twelve hidden `product` steps, which set `user-invocable: false` and are read by path by the front door that runs them; the commands below are the agent entry points. **Only front doors are listed to the model**: each plugin's `rules` skill, the `product` and `engineering` workflow skills (`plan-feature`, `notebooklm`, `debugging`, `verify`, `writing-for-agents` and six more), `design:prototype` and two QA skills no agent loads. Every other skill carries `disable-model-invocation: true`, so it costs a session nothing until its agent or command reads it or you type its name; a session will not load it on a description match (CONTRIBUTING.md, "Front doors"). Prefer the agent for anything that touches code: an agent's first act is version detection (TFM / React major / engine version / Node major) plus reading existing files for conventions, and a skill invoked directly skips all of it — the exact way a .NET 8 repo ends up with a .NET 10 recipe.

**Naming scheme.** A plugin's front-door command is the plugin's name; every read-only conformance audit is `:audit`; every other command is a short role or topic. 83 command files, 95 registrations.

**`qa-dotnet`** — 17 commands (the frozen `qa-java` and `qa-typescript` have 15 each, no `:audit` or `:e2e-backlog`); substitute your stack for `<stack>`:

| Command | Argument | Runs |
|---|---|---|
| `/qa-<stack>:api` | endpoints or suite to cover | scaffold, author, and review API test coverage |
| `/qa-<stack>:ui` | flow, URL, or suite | scaffold, author, and review web UI coverage (or build a POM from a URL) |
| `/qa-<stack>:mobile` | app flow or suite | scaffold, author, and review native/hybrid mobile coverage |
| `/qa-<stack>:desktop` | app window or suite | scaffold, author, and review native macOS and Windows desktop coverage |
| `/qa-<stack>:performance` | service or workload | design, author, review, and CI-gate a load-test suite |
| `/qa-<stack>:llm` | LLM feature | build an eval dataset, assert properties/rubrics/grounding, red-team |
| `/qa-<stack>:bdd` | test-case suite or features | test cases → feature files → step definitions bound to page objects |
| `/qa-<stack>:cicd` | pipeline to build or harden | shard matrix, gates, OIDC secrets, result publishing |
| `/qa-<stack>:reporting` | what to wire, tag, or quarantine | wire Allure, tag tests by finding, detect and quarantine flakes |
| `/qa-<stack>:test-cases` | story (`US<n>`) or test plan, doc, contract, or URL | a story (or other documentation, or a live page) → a systematically-derived test-case suite, one per story |
| `/qa-<stack>:manual-runbook` | a feature's spec, suite or explanation, with the API and UI code paths if any; or `queue <runbook>` / `run <runbook>` with the environment | one flow: the test-case suite when none exists, then an executable runbook that carries every case out. Each operation is driven through the API and through each screen that offers it (Playwright and Appium MCP), checked on the other actors and in the database after every action; data the API cannot produce is made by guarded DB statements. With it comes a **run plan** in `docs/plans/` for the Plan Queue: one task per part of the runbook, a progress table, pause and resume between tasks. On request, a direct run on a non-production environment with a result and kept evidence per test |
| `/qa-<stack>:explore` | URL or app, the environment and account, any docs that say how it should behave | a running web or mobile app → an exploration report: broken links, layout, misleading copy, wrong calculations, state bugs, each reproduced with evidence (look-only on production) |
| `/qa-<stack>:test-plan` | a feature spec or its implementation plan, an epic, feature, doc, URL, or repo area | a feature spec's acceptance criteria (or an epic and its stories, or a feature documented or not) → a saved test plan: versions under test, scope, harness looked up from the repo, artifacts, gap-analyzed scenarios, Definition of Ready and Done |
| `/qa-dotnet:e2e-backlog` *(qa-dotnet only)* | the app or repos to cover, where its runbooks, sitemaps and feature docs live, a URL if a build is running | a whole app → `docs/test-plans/e2e-backlog.md`: its journeys ranked by impact, reach and exposure against cost, each row with its level, suite tier (smoke, critical, regression), existing coverage and blockers, and one ordered build queue with journey cards. `/qa-dotnet:ui` and `:api` then build from the top of the queue |
| `/qa-<stack>:feature-spec` | feature sentence + entry points, or an inventory row | one trace of the code → a feature document and an e2e test-case suite (surface, seam and automating agent per case) |
| `/qa-<stack>:security` | app, API, or layer | OWASP-mapped SAST, secrets, SCA, access-control, DAST, fuzzing, container/IaC, TLS gates |
| `/qa-dotnet:audit` *(qa-dotnet only so far)* | *(none — or a path/section limiter)* | read-only sweep of the **test suite** against the `qa-dotnet` conventions → findings report in `docs/audits/` |

The manual-QA writers (`qa-<stack>:test-case-writer`, `qa-<stack>:test-plan-writer`, `qa-<stack>:requirements-breakdown`, `qa-<stack>:bug-report-writer`, `qa-<stack>:exploratory-charter-writer`, `qa-<stack>:app-exploration`, `qa-<stack>:test-strategy`) are skills, invoked by name.

**`fe-react`** — 2 commands (the frozen `fe-blazor` has 1, `/fe-blazor`):

| Command | Argument | Runs |
|---|---|---|
| `/fe-blazor` *(frozen)* | what to build, fix, or extend | the step-by-step Blazor Web App UI workflow |
| `/fe-react` | what to build, fix, or extend | the step-by-step React / Next.js UI workflow |
| `/fe-react:audit` *(fe-react only)* | *(none — or a path/section limiter)* | read-only sweep of the repo against the `fe-react` conventions → findings report in `docs/audits/` |

The 18 `design` craft skills (`/design:prototype` — 2–5 variants of a screen in the project's design language, as one HTML file — `/design:corpus` — **the source of truth for design facts** — `/design:visual-identity`, `/design:tokens`, `/design:app-structure`, `/design:ux-review`, `/design:html-video`, …) arrive through the `design` dependency and are skills, invoked by name; `/design:audit` runs them all as one audit.

**`mobile-react-native` · `mobile-ios` · `mobile-android`** — 2 commands each:

| Command | Argument | Runs |
|---|---|---|
| `/mobile-<stack>` | what to build, fix, or extend | the step-by-step mobile app workflow for that stack |
| `/mobile-<stack>:audit` | *(none — or a path/section limiter)* | read-only sweep of the app against the plugin's conventions → findings report in `docs/audits/` |

**`desktop-macos` · `desktop-windows`** — 2 commands each:

| Command | Argument | Runs |
|---|---|---|
| `/desktop-<os>` | what to build, fix, or extend | the step-by-step desktop app workflow for that platform |
| `/desktop-<os>:audit` | *(none — or a path/section limiter)* | read-only sweep of the app against the plugin's conventions → findings report in `docs/audits/` |

**`be-dotnet` · `be-go` · `ai-typescript` · `ai-python`** (and the frozen `be-java`, `be-node`, `be-python` and `be-rust`) — `be-dotnet` and `be-go` 3 commands, the frozen `be-java`, `be-node` and `be-rust` 2, the frozen `be-python`, `ai-typescript` and `ai-python` 1 (no `:observability`). Note the backend stacks are `dotnet` / `go` and the frozen `java` / **`node`** / `python` / `rust`, not the QA triplet:

| Command | Argument | Runs |
|---|---|---|
| `/be-dotnet` | what to build, fix, or extend | build, fix, extend or speed up a .NET service — ASP.NET Core APIs, EF Core, caching, background work and messaging, money and time, Auth0/Cognito, patterns, unit tests |
| `/be-java` *(frozen)* · `/be-node` *(frozen)* | what to build, fix, or extend | apply a design pattern, the persistence layer, or service-side auth |
| `/be-go` | what to build, fix, or extend | build, fix, extend, review or speed up a Go service — chi + pgx + sqlc, errors and zero values, concurrency and shutdown, money, `go test`, profiling and benchmarks |
| `/be-python` *(frozen)* | what to build, fix, or extend | build, fix, extend or review the sandboxed Python upload worker — validation, SVG sanitising, EXIF strip, rembg, VTracer, DPI, colours, resize, hardened container, pytest |
| `/be-rust` *(frozen)* | what to build, fix, or extend | build, fix, extend, review or speed up a Rust service or crate — axum + tokio, typed errors, sqlx, async correctness and shutdown, unit tests, profiling and benchmarks |
| `/ai-typescript` · `/ai-python` | what to build, fix, or extend | build, fix, extend or review an agent loop or AI library on the Anthropic SDK, the Claude Agent SDK (and the Vercel AI SDK in TypeScript) — typed tools, budgets, scripted-model tests |
| `/be-<stack>:observability` *(dotnet · go · java · node · rust)* | what to instrument, query, or dashboard | OTel, structured logging, Grafana backends, dashboards |
| `/be-dotnet:audit` · `/be-go:audit` *(dotnet and go only so far)* | *(none — or a project/section limiter)* | read-only sweep of the service against the plugin's conventions (incl. the observability invariants) → findings report in `docs/audits/` |

**`devops`** — 3 commands:

| Command | Argument | Runs |
|---|---|---|
| `/devops` | what to containerize, provision, deploy, or wire | discover → **confirm the tool stack with you** → containerize → provision → deploy → pipeline → review |
| `/devops:audit` | *(none — or a service/path/section limiter)* | discover → **confirm the audit scope with you** → read-only sweep of the existing image, IaC, k8s, deploy target, pipeline, identity and secrets against the `devops` conventions → findings report in `docs/audits/` |
| `/devops:infra-security` | *(none — or a cluster, cloud account, path, or area limiter)* | assess existing infrastructure's security posture — IaC/image misconfig, K8s CIS, container runtime, cloud CSPM/IAM, supply chain — authorization-gated for live probes, never fixes, report in `docs/security/` |

The 9 delivery skills (docker, IaC, kubernetes, the three CI hosts, the two cloud deployments, environment-config) are reached through the two agents — and because devops skills are keyed to *tools* rather than stacks, both agents inspect the repo and **confirm the tool stack with you before loading a single skill**, then load only what that answer selects.

**`penetration-testing`** — 3 commands:

| Command | Argument | Runs |
|---|---|---|
| `/penetration-testing:engagement` | repo, running system, cloud account, or a loose description | discover the attack surface, block for scope + authorization, emit an ordered task list binding each step to its lane agent |
| `/penetration-testing:pentest` | engagement id / scope-file path, or the owned-lab target | scope gate → recon → exploitation → priv-esc → lateral movement → post-exploitation (capped at proof) → report + cleanup verification |
| `/penetration-testing:purple-team` | engagement id, target, or the ATT&CK technique set | detonate each technique and assert the alert fired — scored detected/not-detected, with the drift delta against the last round |

**`security-governance`** — 2 commands:

| Command | Argument | Runs |
|---|---|---|
| `/security-governance:architect` | the system to build a posture picture for, or a round to consolidate | roll every lane's findings into one risk register, ATT&CK coverage map, evidence register, and remediation roadmap |
| `/security-governance:audit` | *(none — or a path/section limiter)* | read-only sweep of the repo's defensive-security artifacts against the `security-governance` conventions → findings report in `docs/audits/` |

**`data`** — 1 command:

| Command | Argument | Runs |
|---|---|---|
| `/data` | what to model, secure, migrate, or tune | model, secure, implement, and tune a schema across 8 engines |

**`tooling`** — 1 command:

| Command | Argument | Runs |
|---|---|---|
| `/tooling` | what to expose, and whether you want MCP, CLI, or both | derive and confirm the capability contract, then build and smoke-test the MCP server and/or CLI over it |

**`training-data`** — 2 commands:

| Command | Argument | Runs |
|---|---|---|
| `/training-data` | what dataset to build — stage, modality, target model | spec → source/curate → synthesize → quality gate (decontamination last) → format & split → dataset card |
| `/training-data:audit` | dataset path or name, and its eval targets | read-only audit across 8 sections — format, contamination, duplication, PII, license, composition, splits, card |

**`product`** — 4 commands, enabled per project:

| Command | Argument | Runs |
|---|---|---|
| `/product:business-analysis` | feature or change to analyze | model flows, states and decisions, sweep for cross-feature conflicts, persist the KB |
| `/product:plan-system` | the vision in your own words, a brief or spec, or `extend` | plan a whole system, in a new or an existing repo (NEW / EXISTING / EXTEND): an interview in rounds, then **one approval** of the vision and scope, the thin skeleton every feature binds to (stack, architecture, areas, auth, shared entities, conventions) and the feature list, then one system plan `docs/plans/<NNN>-<system>-system.md` — what exists and what is missing, the epics, which features can be specced and built side by side, and one task block per feature in the suggested order of implementation, closing with `## Prompts — one per feature`: one prompt per feature that runs `/product:plan-feature`, in the shape Plan Queue reads, so the queue runs one feature's interview at a time, top to bottom; each session asks until no question about the feature is open, then writes its implementation plan. The system plan is committed when written. Writes plans, never code |
| `/product:document-system` | the system or area, or `refresh` | the reverse: read an existing backend, split it into functional areas (you confirm the split), trace each one, and write what it does into `docs/business-model/` — one guide per area for users, analysts and the product owner, organised by who uses it (administrators included) and what each person does: an *In short*, tasks with screen paths and steps, every rule in one table, the calculations, worked examples with real numbers, open questions whose answers the next run folds in, and a few screenshots from a running non-production environment when one is given (otherwise marked pending, never blocking). As a plan's last task it also writes the delivery note. The KB's flowcharts, decision tables and state grids are linked by ID, their rows tiered `#observed` / `#inferred` with `file:line`; never invents intent. A system that needs more than one session gets a runnable plan (`docs/plans/NNN-document-<system>.md`, one task per session) instead of being documented in the survey session. An existing documentation set is updated in place into the reader-first shape, never regenerated; `scripts/render-html.py` turns a guide into one shareable HTML page. Read-only on code |
| `/product:document-feature` | the feature, in your own words (e.g. "the refund flow") | document **one** feature of an existing codebase: locate the implementation, trace it end to end, and write one guide from one trace — `docs/features/<NNN>-<slug>.md`: an *In short*, who uses it (administrators included), each person's tasks, every rule and calculation, worked examples, open questions with their answers, and a few screenshots from a running non-production environment when one is given. As a plan's last task it also writes the delivery note. No KB writes; read-only on code |

The six reasoning skills (`/product:process-flow`, `/product:state-grid`, `/product:decision-table`, `/product:conflict-check`, `/product:dependency-map`, `/product:knowledge-base`) are skills, invoked by name; the `business-analyst` agent sequences them, and its BACKLOG AUDIT mode reviews a backlog written elsewhere.

**`engineering`** — 1 command, shared by every plugin that depends on it:

| Command | Argument | Runs |
|---|---|---|
| `/engineering:audit` | spec, stories, feature, area, or the whole codebase's structure | read-only audit engagement (the `code-auditor` agent), saved to `docs/audits/` — owns the spec-vs-code, spec-less feature and architecture lanes; `engineering:audit-spec` / `engineering:audit-feature` / `engineering:audit-architecture` remain invocable for a one-off |

`/product:plan-feature` is a **skill** in `product`, typed the same way. Three modes: **SYSTEM** (a system plan's prompt, `F<n> of <system plan>`) and **NEW** (one feature described in words) run an interview in rounds, an approved spec `docs/specs/<NNN>-<feature>-design.md` with its `## Acceptance criteria` (`AC1…ACn`) and the `## Data model` / `## Experience` / `## API surface` / `## Integrations` sections the feature needs, then the implementation plan `docs/plans/<NNN>-<feature>.md` Plan Queue runs; SYSTEM mode then writes the result back into the system plan (`As built`, the feature's prompt deleted) or, when you put the feature on hold, records it there and keeps the prompt. **SHAPED** (a spec or plan with open questions) runs the interview only, each answer written back. A whole system goes to `/product:plan-system`.

**`design`** — 1 command:

| Command | Argument | Runs |
|---|---|---|
| `/design:audit` | *(none — or how to reach the app)* | the **whole** design audit in one run — visual identity, tokens, IA, heuristics, flow, responsiveness, UI code, copy, charts, icons, brand, motion, landing structure — read-only, saved to `docs/audits/` |

### Use the repo directly

1. Clone or submodule this repo into your project.
2. Reference skills from your project's `CLAUDE.md` or `.claude/settings.json`, or symlink the folders you need into your project's `.claude/skills/`.
3. The global rules in [`CLAUDE.md`](CLAUDE.md) apply to every skill in the library.

This supports **one stack per project**: the unprefixed skill names of two stacks collide outside a plugin namespace.

## Layout

```
backend/                # Backend dev stacks: dotnet/go (current) and java/node/python/rust (frozen) pattern reference, generators, reviewers, persistence + be-* agents; _shared cross-stack pattern cards
data/                   # Per-engine skills (Postgres, SQL Server, MySQL, Mongo, Redis, DynamoDB, Cosmos, Elasticsearch) + shared (migrations, caching, query opt, schema design) + data-architect agent
frontend/               # Frontend dev stacks: blazor/ (frozen: fe-blazor skills + agent), react/ (fe-react skills + agent + bundled rule sets + evals), _shared/ (product-analytics, in fe-react)
mobile/                 # Mobile dev stacks: react-native/ (Expo, 23 skills + bundled rule set), ios/ (Swift, 23), android/ (Kotlin + KMP, 24), _shared/ (store compliance, security, release, observability, in-app purchases) + the mobile-* agents
desktop/                # Desktop dev stacks: macos/ (Swift / SwiftUI + AppKit, 25 skills), windows/ (WinUI / C#, WPF, WinForms, C++/WinRT, 25), _shared/ (distribution, security, observability) + the desktop-* agents; desktop E2E is the qa-desktop-* lane in qa/
product/                # Ships as the `product` plugin: planning, documentation, requirements and business analysis — skills, agents and commands
auth/                   # Auth0 setup per stack
devops/                 # Platform lane: docker, kubernetes, IaC (Bicep/Terraform), AWS/Azure deploy, CI pipelines, env config + devops-engineer & devops-auditor agents
observability/          # Grafana, OpenTelemetry, structured logging (bundled into the be-dotnet and be-go plugins, and the frozen be-java, be-node and be-rust)
security/               # Security domain in two lanes: pentest kill chain + purple-team validation (penetration-testing) and defensive/governance (security-governance) + 4 agents
training-data/          # LLM/VLM training-data engineering: skills across 4 stages and 2 modalities + dataset-engineer & dataset-auditor agents
qa/                     # Test authoring (API/UI/perf), DB/email/network verification, CI pipelines, reporting (see QA skills below)
engineering/            # debugging, verification, the authoring standard, audits — ships as the `engineering` plugin
meta/                   # skill-creator (the authoring standard is engineering/writing-for-agents)
design/                 # Ships as the `design` plugin. Visual/UX: visual-identity, design:tokens, charts, brand-import, iconography, ux-review, theme-presets, ux-writing, ui-code-audit,
                        #   accessible-by-design (WCAG 2.2 design-time), ethical-patterns (dark patterns), ai-experience, prototype + design-auditor agent
communication/          # Stakeholder updates, meeting notes, incident postmortems (under construction, not published)
ai-development/         # ai-typescript and ai-python lanes + _shared/agent-design (the ai-* plugins); claude-api and mcp-builder (wraps a third-party API) load by path
tooling/                # Agent-drivable surfaces over your own project: capability-contract -> mcp-builder / cli-builder + tooling-engineer agent
extras/                 # Off-mission, kept available: algorithmic-art, Office document generation (docx, pdf, pptx, xlsx)
```


## Skill layers

Each domain follows a three-layer model where it makes sense:

| Layer     | What it does                          | Example trigger                              |
|-----------|---------------------------------------|----------------------------------------------|
| reference | Explain a concept, show canonical code | "what is the strategy pattern in C#"        |
| generator | Scaffold code into the active repo    | "scaffold a strategy pattern for X"          |
| reviewer  | Critique existing code                | "review this for pattern misuse"             |

DevOps and Auth0 skills are mostly procedural, so they typically have one combined skill rather than three layers.

## QA skills

The `qa/` section is the most fully built-out part of the library. Most code-producing skills ship **three sibling stacks** — `java/`, `dotnet/`, and `typescript/` — each as its own `SKILL.md`. Shared cross-stack rules live in a `_shared/SKILL.md`. Process/non-code skills stay single-folder. Tool-bound skills ship only the stack(s) the tool supports.

### Authoring

| Skill | Stacks | What it does |
|-------|--------|--------------|
| `api-test-author/generator` | java · dotnet · typescript | Scaffold API tests (RestAssured+TestNG / NUnit+RestSharp / Vitest+fetch+Zod) |
| `api-test-author/reviewer` | java · dotnet · typescript | Review API tests for design/correctness |
| `api-client-writer` | java · dotnet · typescript | Scaffold typed API clients |
| `api-models` | java · dotnet · typescript | Generate request/response DTOs |
| `ui-test-author/playwright` | java · dotnet · typescript | Author Playwright UI tests (1.64 on TypeScript, 1.63 on Java and .NET) — locators, assertions, emulation, one failure-evidence base test |
| `ui-test-author/selenium` | java · dotnet · typescript | Author Selenium UI tests |
| `ui-test-author/appium` | java · dotnet · typescript | Author Appium 3 mobile tests (java-client 11 · Appium.WebDriver 9 · WebdriverIO 10) on compilable assets |
| `ui-test-author/maestro` | typescript | Author Maestro mobile flows (`.maestro/` flows, subflows, `config.yaml`) — the alternative to Appium for Expo / React Native projects |
| `ui-test-author/review` | java · dotnet · typescript | Review UI tests |
| `page-object-design` | java · dotnet · typescript | Page-object architecture (intent-revealing) |
| `evidence-capture` | java · dotnet · typescript | Screenshots, video, screencast, trace and HAR for Playwright, and screenshot / page source / device log / recording for Appium — what a failed test keeps and where CI finds it |
| `mobile-project-setup` | java · dotnet · typescript | Stand up a runnable Appium 3 test project from zero (server, drivers, emulator, capabilities from the environment, a first smoke) |
| `webmcp-testing` | _shared | Test pages that register WebMCP tools — `page.webmcp` on Playwright 1.64, an `evaluate` helper on 1.63 |
| `api-contract-testing` | java · dotnet · typescript | Consumer/provider contract tests with Pact |
| `contract-testing-pact` | _shared | Pact rules every stack's `api-contract-testing` references |
| `load-testing` | java · dotnet · typescript | Load tests — Gatling (java) · NBomber (dotnet) · k6 (typescript) |
| `benchmarks` | dotnet, java, typescript | Microbenchmarks and CI speed/allocation gates — BenchmarkDotNet, JMH, `vitest bench` |
| `aspire-testing` | dotnet | Integration tests that start a .NET Aspire AppHost (`DistributedApplicationTestingBuilder`) |
| `distributed-app-testing` | java, typescript | Integration tests that start the whole multi-service system from its compose file with Testcontainers |
| `chaos-experiments` | _shared | Environment-level chaos with SLO steady state and abort conditions (Chaos Mesh · Litmus · AWS FIS · Chaos Studio) |
| `change-coverage-review` | _shared | Is each behaviour change in a PR tested? Covered / Partial / Missing, plus testability smells |
| `performance` | _shared | Workload modelling, SLOs, perf gates |
| `test-first` | _shared | Write acceptance tests against `501 not-implemented` stubs, red for the right reason, before the implementation — cited as `qa-<stack>:test-first` |

### Verification inside tests

| Skill | Stacks | What it does |
|-------|--------|--------------|
| `db-testing/client` | java · dotnet · typescript | Connect, seed, query-assert, clean up |
| `db-testing/testcontainers` | java · dotnet · typescript | Postgres/SQL Server/Mongo/Redis lifecycle |
| `db-testing/verification-queries` | java · dotnet · typescript | Safe, parameterized assertion SQL |
| `email-testing` | java · dotnet · typescript | Capture/assert email — tool picked inside via `references/` (mailpit · mailosaur · gmail-imap · sendgrid-sandbox) |
| `messaging-testing` | java · dotnet · typescript | Produce/consume/assert against brokers — broker picked inside via `references/` (kafka · sqs · rabbitmq · service-bus) |
| `time-and-concurrency-testing` | java · dotnet · typescript | Run a scheduled job on demand, control the clock at a time boundary, fire concurrent requests, deliver a message or webhook twice |
| `file-storage-testing` | java · dotnet · typescript | Object-storage assertions — store picked inside via `references/` (s3/LocalStack · azure-blob/Azurite) |
| `network-mocking` | java · dotnet · typescript | Intercept/mock/throttle browser traffic — layer picked inside via `references/` (playwright-routes · cdp · proxy) |
| `realtime-stream-testing` | java · dotnet · typescript | Real-time WebSocket + SSE assertions |
| `analytics-testing` | java · dotnet · typescript | Analytics beacons, `dataLayer` and consent gating (Consent Mode v2, GPC) |
| `payment-testing` | java · dotnet · typescript | Payment flows against a provider sandbox (Stripe): test cards, 3DS, webhooks, idempotency |

### Grids & access

| Skill | Stacks | What it does |
|-------|--------|--------------|
| `browser-cloud-setup` | java · dotnet · typescript | BrowserStack / Sauce / LambdaTest / Device Farm wiring |
| `test-login-tokens` | java · dotnet · typescript | M2M / ROPG / device-code tokens for test users |

### Reporting & CI/CD (`qa/reporting/`, `qa/cicd/` — own folders, own agents)

| Skill | Stacks | What it does |
|-------|--------|--------------|
| `reporting/<stack>/skills/test-reports` | java · dotnet · typescript | Allure results integration — loaded by `qa-reporting-<stack>` |
| `reporting/<stack>/skills/flaky-test-quarantine` | java · dotnet · typescript | Detect/quarantine flaky tests, tag tests by finding — loaded by `qa-reporting-<stack>` |
| `cicd/<stack>/skills/ci-pipelines` | java · dotnet · typescript | Shard matrix, Allure-publish step, perf gate, OIDC — CI host picked inside via `references/` (github-actions · azure-pipelines · gitlab-ci) — loaded by `qa-cicd-<stack>` |
| `cicd/ci-conventions` | language-agnostic | Pipeline conventions every `ci-pipelines` implementation references |

### Visual & test data

| Skill | Stacks | What it does |
|-------|--------|--------------|
| `visual-regression` | java · dotnet · typescript | Pixel-diff / visual review — tool picked inside via `references/` (playwright-snapshots · percy · applitools) |
| `accessibility-testing` | java · dotnet · typescript | A11y scans + budgets — tool picked inside via `references/` (axe-playwright · lighthouse-ci) |
| `test-data-builder` | java · dotnet · typescript | Builders / ObjectMother for test data |

### Process / planning (single-folder)

| Skill | What it does |
|-------|--------------|
| `test-case-writer` | Write business-first test-case suites: end-to-end journeys, rules and calculations with worked numbers, field validation last |
| `app-exploration` | Explore a live web or mobile app for defects: links, layout, copy, calculations, state |
| `test-plan-writer` | Assemble an epic/feature/release test plan (versions, scope, harness, artifacts, scenarios, Definition of Ready and Done) |
| `bug-report-writer` | Write actionable bug reports |
| `exploratory-charter-writer` | Write exploratory testing charters |
| `e2e-backlog-writer` *(qa-dotnet)* | Rank a whole app's journeys into one ordered e2e automation queue, from its runbooks, sitemaps, feature docs and code |
| `suite-tiers` *(qa-dotnet)* | Place every automated test in one tier: smoke on a PR, critical on merge, regression nightly |
| `_shared/test-strategy` | Test strategy guidance |
| `_shared/quality-metrics` | Quality metrics guidance |
| `qa-<stack>:python-web-testing` | UI automation with Python — Playwright web-app testing toolkit (Anthropic-provided import) |

## From an ask to a tested, documented feature

One chain. Every step reads what the step above wrote and names the step below in its report. The same block opens each agent in it, with "you are step N", so a session that loads one agent knows where it is and what comes next.

```
   /product:plan-system  solution-planner    → interview ██ approval of vision + skeleton + feature list
                                               → docs/plans/<NNN>-<system>-system.md (queued): one /product:plan-feature prompt per feature,
                                                 in the suggested order of implementation
   Plan Queue runs one feature prompt at a time, or describe one feature on its own:
1  /product:plan-feature                     → interview until no question is open → approved spec docs/specs/<NNN>-<feature>-design.md, with ## Acceptance criteria AC1..ACn
2    writing-plans (hidden step)             → the implementation plan docs/plans/<NNN>-<feature>.md, queued; written back into the system plan
   Plan Queue (or a person) then runs its prompts in order, one session each:
3    TD   qa-test-planner                   → docs/test-plans/<NNN>-<feature>-test-plan.md, one per feature:
                                              versions · what is tested · harness · scenarios TP-### citing AC<k> · Ready · Done
4    TD   qa-test-case-designer             → docs/test-cases/<NNN>-<feature>.md, one suite per feature: TC-… citing <spec> AC<k>, TP-###
5    Q    qa-api / qa-ui / qa-mobile        → acceptance tests tagged SPEC<NNN>-AC<k>, one Q task per code task, built and listed, automating the TP rows bound to them
6    B F  be-* / fe-* / mobile-*            → the code, each task after its own Q task and beside the next one; it turns its Q tests green
7    gate (the last code task)              → the whole set green, the coverage floor; the test plan's Definition of Done checked
8    DOC  documenter | feature-documenter → the documentation updated from the code that landed, the delivery note `docs/deliveries/<NNN>-<plan-slug>.md`; the plan filed
Without an implementation plan, 3 and 4 run on their own: /qa-<stack>:test-plan <spec>, then /qa-<stack>:test-cases <spec or test plan>.
```

- **Two front doors start everything.** `/product:plan-system` writes the system plan and its feature prompts, which Plan Queue runs one at a time; `/product:plan-feature` turns one feature into a spec and an implementation plan whose prompts Plan Queue runs. Steps 3 to 8 are tasks in that plan.
- **Nothing is retyped downstream.** The spec's acceptance criteria (`<spec> AC<k>`, tagged `SPEC<NNN>-AC<k>` in tests) are what scenarios, cases and acceptance tests trace to; its `## Experience` journeys are the suite's journeys.
- **A criterion is checked before it is tested from.** The test plan's Definition of Ready lists any `[TBD]` criterion.
- **A story backlog still works.** A plan built from stories keys the same tasks to `US<n> AC<k>`: one test plan per epic, one suite per story; `business-analyst` (BACKLOG AUDIT) reviews a backlog written elsewhere.
- **Two tasks close a plan.** The gate task runs the whole set and checks the test plan's Definition of Done; the documentation task, run by the documenter agent, is last.
- Test design and the documentation task are left out only on the user's answer, recorded in the plan header.

## How a feature is built

Test-first, with the tests one task ahead of the code (`Q1`, then `B1` beside `Q2`), is the default for any plan that delivers an API surface or a journey. No task checks its work by hand: the tests are the check.

| # | Step | Who | Produces | Tests |
|---|---|---|---|---|
| 1 | Define the system | `solution-planner` (`/product:plan-system`) | the system plan: vision, thin skeleton, epics, one feature prompt per feature | — |
| 2 | Design the feature | `/product:plan-feature` | the spec: `## Acceptance criteria` as met-or-not bullets, `## Data model`, `## Experience`, `## API surface`, `## Integrations`; then the implementation plan | — |
| 3 | Contract tasks `C` | `be-*`, `fe-*`, `observability-engineer-*` | schema, module folders, every endpoint answering `501 not-implemented`, telemetry base | nothing to run |
| 4 | Test-design tasks `TD` | `qa-test-planner`, then `qa-test-case-designer` | the feature's test plan (versions, scope, harness, scenarios, Definition of Ready and Done), then its test-case suite, keyed to the spec's acceptance criteria | documents; nothing to run |
| 5 | Acceptance tasks `Q`, one per code task, each beside the code task before its own | `qa-api-*`, `qa-ui-*` / `qa-mobile-*` | API and journey tests from the contract | built and listed, not run |
| 6 | Implementation `B`, `F`, each after its own `Q` task | `be-*`, `fe-*` / `mobile-*`, each bound to the contract | the logic, unit-tested branch by branch, instrumented | its own tests, and its acceptance tests turn **green**, read-only |
| 7 | The gate | the last code task | build, whole suite, lint, the 80% branch floor, each test plan's Definition of Done | all green |
| 8 | Documentation `DOC1` | `documenter` / `feature-documenter` | the documentation updated from the code that landed, the delivery note `docs/deliveries/<NNN>-<plan-slug>.md`; the plan filed | doc lint |

- **The tests come from a different agent, from the contract, before the code they test exists.**
- **The implementer cannot change them** — passing a test by editing it is how test-first fails with LLMs.

One repo per product: `contracts/` (OpenAPI/AsyncAPI) · `services/<name>/{src/Modules,tests}` · `web/` · `mobile/` · `e2e/` · `deploy/local/` (Grafana stack) · `docs/plans/`.

- **Built to be split later:** a module owns its schema, exposes one public surface, and an architecture test fails the build on a reach-in.
- **Observable from the first task:** OpenTelemetry and the local Grafana stack land in the foundation; every task instruments what it builds.
- **Parallel tasks:** every prompt block opens with `Depends on:`, so tasks that wait for nothing in common run together.

## How an existing system is documented

For a system nobody wrote requirements or user docs for: `/product:document-system` for a whole system, `/product:document-feature` for one feature. Both are read-only on the code. A running non-production environment and a test login per role (administrators included) are asked for once, for the screenshots; without them the guide is written in full and marked pending until a capture pass.

| # | Step | Who | Produces |
|---|---|---|---|
| 1 | Survey | `documenter` | the functional-area split with a token estimate per area — **you confirm it** |
| 2 | Plan, when the split needs more than one session | `documenter` | `docs/plans/NNN-document-<system>.md` in the library's plan format; the survey session stops here |
| 3 | Area tasks `A1…An`, one session each, in the reading order | `documenter` | per area: its guide and screenshots, with its flows, state grids and decision tables |
| 4 | Consolidation `K1` | `documenter` | the system overview, the consolidated KB, the lint over all of `docs/business-model/` |

Every area, and every single feature, is written once, as a guide (`<name>.md`) for the people who use the product, the business analysts and the product owner: an *In short*, who uses it — administrators included — then each person's tasks in plain language and numbered steps, every rule in one table, the calculations, a worked example with real numbers, and a few screenshots of the running product (at most one per task, never one per step).

- **A plan you run, not one long session.** Commit the plan, then run its prompts through Plan Queue. A system that fits one session (about 2,000 traced lines) skips the plan and is documented straight away.
- **Area tasks run in sequence, never beside each other:** they write the same KB files, and later areas reuse the actors and terms earlier ones set.
- **Nothing is invented.** Every statement comes from code the documenter read that session; a purpose the code does not show is an open question, taken only from an answer, the plan's stories or a confirmed KB entry. `doc-lint.py` checks each guide and its screenshots before it is handed over.
- **The estimate is stated up front:** 85k fixed per session, plus traced source lines × 12 and 25k per area (the guide and its screenshots), capped at 135k.

## Adding a new skill

See [`CONTRIBUTING.md`](CONTRIBUTING.md) and the templates in [`.skill-template/`](.skill-template/).

## Status

| Section               | State |
|-----------------------|-------|
| backend               | authored + shipped — `backend/_shared/` (the 2 pattern-card skills, registered in each `be-*` plugin; the planning and documentation skills and agents now live in `product/`) + `backend/dotnet/` (14 skills: patterns/patterns-apply/api/persistence/caching/performance/concurrency/money-and-time/unit-testing/auth0/cognito/rules/conventions-review/standards-audit + the `be-dotnet` and read-only `be-dotnet-reviewer` agents; with the .NET `opentelemetry` and `structured-logging` skills and `observability-engineer-dotnet`; `be-dotnet` plugin) + `backend/{java,node}/` (4 skills each: reference/generator/reviewer/persistence) + `backend/go/` (10 skills: patterns/patterns-apply/persistence/unit-testing/concurrency/performance/money/rules/conventions-review/standards-audit + the `be-go` agent; with the Go `opentelemetry` and `structured-logging` skills and `observability-engineer-go`; `be-go` plugin) + `backend/python/` (6 skills: reference/generator/media-processing/sandboxed-worker/unit-testing/reviewer + the `be-python` agent; `be-python` plugin, frozen) + `backend/rust/` (7 skills: reference/generator/async-concurrency/persistence/unit-testing/performance/reviewer + the `be-rust` agent; `be-rust` plugin) + a step-by-step `be-*` agent per stack; `be-dotnet` and `be-go` additionally ship the `standards-audit` self-audit skill + `/be-<stack>:audit`; `be-java`, `be-node`, `be-python` and `be-rust` are frozen |
| data                  | authored + shipped — 8 version-aware per-engine skills (postgresql, sqlserver, mysql, mongodb, redis, dynamodb, cosmosdb, elasticsearch) + 4 cross-engine `_shared` skills + the `data-architect` agent; `data` plugin |
| frontend              | authored + shipped — `frontend/blazor/` (22 skills + `fe-blazor` agent; `fe-blazor` plugin, frozen) and `frontend/react/` (25 skills incl. the `standards-audit` self-audit + eight rule files + `fe-react` agent + bundled rule sets + eval suite, with `frontend/_shared/product-analytics`; `fe-react` plugin); React Native lives in `mobile/` |
| mobile                | authored + shipped — `mobile/react-native/` (23 skills + `mobile-react-native` agent), `mobile/ios/` (23 + `mobile-ios`), `mobile/android/` (24 incl. Kotlin Multiplatform + `mobile-android`), each with a `standards-audit` self-audit + `/mobile-<stack>:audit`; 5 `mobile/_shared/` skills bundled within the category into all three; `auth/auth0-{react-native,ios,android}`; `mobile-react-native` · `mobile-ios` · `mobile-android` plugins. Unverified: no agent has been run against a real app |
| desktop               | authored — `desktop/macos/` (25 skills + `desktop-macos` agent), `desktop/windows/` (25 + `desktop-windows`), each with a `standards-audit` self-audit + 3 `_shared` skills + `auth/auth0-{macos,windows}`; `desktop-macos` and `desktop-windows` plugins, with the `qa-desktop-<lang>` E2E lane in the QA plugins. Unverified: no agent has been run against a real Mac or Windows app and no desktop E2E has run on a runner (facts as of 2026-11-15) |
| product               | authored + shipped — the two planning front doors (`/product:plan-system` with the `solution-planner` agent, `/product:plan-feature`) and their twelve hidden steps, the documentation skills, the six reasoning skills, `domain-modeling` and `notebooklm`, and the `solution-planner`, `documenter`, `feature-documenter` and `business-analyst` agents; `product` plugin. Unverified: no session has run either front door yet |
| auth                  | scaffolding |
| devops                | authored + shipped — 9 cloud/CI-keyed skills (docker, kubernetes, infrastructure-as-code, aws-deployment, azure-deployment, github-actions, gitlab-ci, azure-pipelines, environment-config) + the `devops-engineer` (build) and `devops-auditor` (read-only conformance audit, `/devops:audit`) agents, both gated on a tool-stack confirmation before any skill loads; `devops` plugin |
| observability         | authored + shipped — 6 skills (per-stack `opentelemetry-*` / `structured-logging-*` + stack-agnostic loki-tempo, prometheus-mimir, queries, dashboards) + `observability-engineer-{dotnet,java,node,rust}` agents; bundled within the category into the `be-*` plugins |
| qa                    | authored — 35 code-producing nodes (mostly ×3 stacks; Playwright 1.64 on TypeScript and 1.63 on Java / .NET / Python, Appium 3, plus a TypeScript-only Maestro lane) + 13 process skills (incl. `cross-feature-test-design`, and `e2e-backlog-writer` and `suite-tiers` in `qa-dotnet` only). Unverified: the e2e backlog flow has not been run on a real repo, and the tiered CI templates have not run on any host. Unverified: no `time-and-concurrency-testing` sample (any stack) has been compiled or run; no Appium or Maestro flow has run on a device or emulator, and no WebMCP test has run against a site that registers tools. `qa-dotnet` additionally ships the `standards-audit` self-audit skill + `/qa-dotnet:audit` |
| engineering           | authored + shipped — `debugging`, `verify`, the audits, `untested-code`, `quality-constraints`, `source-grounding` and `writing-for-agents`, registered in the `engineering` plugin (3 internals and the bundled tree are loaded by path only) |
| meta                  | authored (skill-creator); `writing-skills` retired by plan 014 (D12) for `engineering:writing-for-agents` |
| documents             | authored + shipped |
| design                | authored + shipped, plus `html-video` routing to HyperFrames — the `design` plugin, a dependency of `fe-*` and `mobile-*` |
| communication         | authored (business-analysis, user-story-writer, stakeholder-updates) |
| security              | authored + shipped — 13 language-agnostic skills in two lanes: 7 pentest + 2 purple-team (`penetration-testing` plugin) and 4 governance + the `security-governance:standards-audit` self-audit (`security-governance` plugin) + the `penetration-tester`, `security-test-planner`, `purple-team-engineer`, and `security-architect` agents |
| training-data         | authored + shipped — 8 skills (3 `_shared` foundations + 5 stage lanes) + the `dataset-engineer` and `dataset-auditor` agents; `training-data` plugin |
| ai-development        | authored + shipped — `claude-api` models table "cached: 2026-06-24"; `ai-development/_shared/agent-design` + `typescript/` and `python/` (4 skills, an agent and a command each; `ai-typescript` and `ai-python` plugins). Unverified: no session has loaded the two plugins |
| tooling               | authored + shipped — 3 skills (`capability-contract` + the `mcp-builder` / `cli-builder` renderers) + the `tooling-engineer` agent; `tooling` plugin |
