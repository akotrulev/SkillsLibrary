# 005 — be-dotnet against a production .NET backend's own rules (2026-12-10)

**Compared:** the `be-dotnet` plugin (rule files, agent, `code-review`, `standards-audit`, `unit-testing`, `database-code`) against the rule files and skills of a production .NET microservices backend (44 rule files, 18 skills, about 1 MB).
**Goal:** adopt what is transferable to any .NET backend. Nothing project-, domain- or vendor-specific was carried over.
**Method:** three read-only comparisons, one each for architecture and API, data, jobs and tests, and review and workflow. Each item was marked COVERED, WEAKER or MISSING. The raw per-file analyses stay outside this repo because they quote the source project.

## Adopted in this change

| Where | What |
|---|---|
| `rules/dotnet.md` (v2) | Fix discipline: remove the cause, one failure mode per change, reuse the file's idiom, and a deliberate workaround is labelled, owned, measured and has a removal condition. Every added member has a consumer. The token reaches the outermost I/O call. Shutdown `OperationCanceledException` is rethrown. Singleton state is synchronised, and a cache is never the source of truth. Correctness inputs are required, and unknown is not zero. Money is never `double`/`float`, uses one rounding helper with an explicit midpoint, and parts sum to the whole. Calendar days are computed in code with a time zone. Outbox or publish-after-commit. Silent skips are counted, correlation is by trace id, and `Meter` comes from `IMeterFactory`. A comment never claims an unenforced invariant. Kept ≤ 6,000 chars by tightening the existing wording. |
| `rules/dotnet-jobs.md` (new) | Background jobs and consumers: one job base, a loop body fully inside error handling, a cluster lease for state-changing jobs, the lease is not a mutex, idempotent items, a scope per item, no memory between runs, bounded classified retries, clamped knobs, run records and attention-as-metric, best-effort side effects never roll back state, and tests call the run method. |
| `rules/dotnet-contracts.md` (new) | Contract evolution: add, migrate, remove across releases, with a definition of breaking. Events are additive only and consumers tolerate unknown values. String enums. `PUT` is a full replacement. Typed values. Hidden members are hidden from filter and sort. The schema change ships with a shape-pinning test. |
| `rules/dotnet-api.md` (v2) | Deny by default (fallback policy or group `RequireAuthorization`). Row ownership is enforced in the source query, with 404 or an empty page and a second-caller test. Unique sort keys and indexed filter allow-lists. Export ceilings, truncation flag and CSV injection guard. Input normalisation and bounds. `ProblemDetails` carries an error code and trace id, with one status code per meaning. Liveness and readiness are separate. Test-only endpoints are off in production. |
| `rules/dotnet-persistence.md` (v2) | Unique violations are mapped by constraint name. Unique tiebreaker on paged sorts. Aggregates run in SQL. Migrations are compatible with the previous release's code. |
| `rules/dotnet-tests.md` (v3) | Every new test is seen red, and a fix ships its regression test. 90% branch floor for money, auth and deletion code, and unreachable branches are deleted. No culture-dependent formatting and no unseeded random data. |
| `rules/dotnet-config.md` (v2) | Options are validated for shape, with every invalid key reported at once. Public URLs come from config, not `Host`. Loop and limit knobs are clamped. A tracked `.example` sits beside each gitignored override. Environment prerequisites are listed per change. |
| `rules/SKILL.md` | Path discovery for the two new files. |
| `code-review` | Fix the diff base and read large diffs per commit. Verify each finding before reporting it. `Verified:` / `Not verified:` lines. Severity effects (only a blocker stops the change). Group findings above eight. |
| `agents/be-dotnet.md` | Fix mode adds the regression test and the separability check (the fix holds once everything non-essential is deleted). Mechanical moves land as their own commit. The report gains an `Environment prerequisites:` line. |
| `standards-audit` checklist | New rows D11–D14, E9–E11, G19–G22, H10–H13, I13–I15, J11, K8, L17, M10 (appended, no renumbering), plus a contents line (R9). |
| `unit-testing` | Prove a test written after the code by breaking the guarded line. Fix tests fail before the fix. The 90% bar and the dead-branch rule. |
| `database-code`, `observability/opentelemetry-dotnet` | The money convention now allows `decimal` with explicit precision. The custom-metrics sample uses `IMeterFactory`, with the static meter kept for down-level projects. |

## Contradictions, settled

| Topic | Source project | be-dotnet | Kept |
|---|---|---|---|
| `CancellationToken` | Not on controllers and services | On every async method | Ours: a request abort then cancels the work |
| EF Core in unit tests | In-memory provider | Banned | Ours: in-memory enforces no unique index and no transaction semantics |
| Migrations at startup | Auto-migrate on boot | Pipeline only | Ours: races between replicas, and schema/app skew |
| Coverage | Changed lines, 80/90 | 80% of written branches | Ours, plus their 90% bar for costly code |
| Money storage | `decimal` with role-based scale | Integer minor units | Both allowed, plus their rounding invariants |
| Meters | `IMeterFactory` behind DI | `static readonly Meter` | Theirs: the .NET 8+ idiom, testable with `MetricCollector<T>` |

## Not adopted here — candidates for other plugins

- **engineering (declined, 2026-12-10: no workflow additions):** a PR-review skill (reading prior reviews, re-review ownership, stopping after three rounds). A review-feedback skill (reply with SHA and test, batch replies, escalate conflicting asks). A per-change handoff template. A PR-description "For the reviewer" section. The separability test in `engineering:debugging`. An opt-in push gate (a `PreToolUse` hook that refuses `git push` without a verification marker keyed to the HEAD SHA).
- **qa-dotnet:** integration-harness patterns (DB reset between tests, hosts built without background loops), and simulator and fake modes for external systems.
- **be-dotnet, later:** a precedence-resolver pattern (scope, then group, then default, returning provenance rather than a silent default) and a functional-core calculation pattern in `pattern-guide`/`pattern-writer`. Critical-path escalation in `code-review`. Self-review lanes chosen by diff content.
## Ported to the other backend plugins (same day)

The same changes, in each stack's own idiom, were made in `be-java`, `be-node`, `be-python` and `be-rust`:

- **Core rule files**: fix discipline, money, required inputs, time zones, cancellation and shutdown, outbox, and silent skips counted.
- **Tests**: seen red, 90% floor for costly code.
- **Config**: shape validation.
- **Skills and agents**: `code-review` verification, the agent's fix mode and `Environment prerequisites:` report line, and the `unit-testing` additions.

New rule files:

| Plugin | New rule files | Notes |
|---|---|---|
| be-java | `java-jobs.md`, `java-contracts.md`, `java-api.md` | `java-api.md` holds the HTTP-edge rules (`SecurityFilterChain` deny-by-default, Actuator liveness/readiness, `ProblemDetail`) |
| be-node | `node-jobs.md`, `node-contracts.md`, `node-api.md` | Route rules moved out of `node.md` and `node-config.md`, which never loads for a route file |
| be-rust | `rust-jobs.md`, `rust-contracts.md`, `rust-api.md` | Router layers, deny-by-default and health stay in `rust.md` (it loads for every `.rs`); row ownership moved to `rust-api.md`, which restores "one persistence crate per service" in `rust-persistence.md` |
| be-python | `python-jobs.md`, `python-contracts.md` | A worker, not an HTTP service: API, persistence, auth, outbox and money rules do not apply |

None of the four has a `standards-audit` skill, so the checklist rows stay `.NET`-only.

## Globs proven (2026-12-10)

Each plugin's rule files were installed into a scratch project with an `InstructionsLoaded` hook. Then one `claude -p` session per sample file read that file, and the loaded rule files were compared with the expected set. The samples cover controllers or handlers, jobs, consumers, DTOs, events, services, repositories, tests, config and a non-matching file.

| Plugin | Samples | Result |
|---|---|---|
| be-dotnet | 12 | 12 passed |
| be-java | 12 | 12 passed |
| be-node | 12 | 12 passed |
| be-rust | 12 | 12 passed |
| be-python | 10 | 10 passed. Every file under a `worker/` package also loads `python-jobs.md`, by design |

Two notes for the next run:

- The scratch project must sit under the home directory. Under `/tmp`, a nested `claude -p` loads no project instructions at all, which looks like a glob failure.
- The `api/` folder was taken out of the Java and Rust contracts globs, so a controller there loads the API rules, not the contract rules.
