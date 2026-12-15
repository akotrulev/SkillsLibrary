# 019 — Freeze the Java, Node, Rust, TypeScript-QA and Blazor lanes, and add the AI lanes — plan (2026-12-15)

**Goal:** Narrow the library's default stacks to .NET for backends and QA, React for front ends, and
TypeScript and Python for AI work.
- **Frozen:** `be-java`, `qa-java`, `be-node`, `qa-typescript`, `be-rust` and `fe-blazor`. They stay
  registered and installable for the projects that still enable them, but no new project is pointed at
  them. Each one is removed by a later plan once no project enables it.
- **Rerouted:** the plugins that stay route new work to the current stacks. End-to-end tests go to the
  `qa-*-dotnet` peers.
- **New:** two AI plugins, `ai-typescript` and `ai-python`, in `ai-development/`. `tooling` gains a
  Python lane.

**Status:** F1 and R1 landed (six plugins frozen in the manifest, `ai` category in the surface check, skill-lint baseline `0 findings`; kept plugins route to peers by role, `.NET` by default; `be-dotnet` is the reference agent). Next: T1. M1 still clears the routing hits in `README.md` and `docs/skills-catalog.md`. Unverified: no session has loaded a frozen plugin from the edited manifest.

**Test design:** none. The plan serves no stories. It changes skill text, the manifest and one check
script. The checks are `tools/plugin-surface-check.py`, `tools/skill-lint.py`, `tools/token-audit.py`,
`tools/test_skill_lint.py` and `tools/qa-version-check.py`, which already exist, plus the greps in §8.

**Documentation task:** none. This is the skills library, and the skill text is the documentation. M1
updates the catalog, `README.md`, `CONTRIBUTING.md` and `CLAUDE.md` from the changed tree. No product
behaviour changes for a documenter to trace.

**Telemetry smoke:** none. No service is built.

---

## 1. What already exists, and what is missing

| Need | Today | Gap |
|---|---|---|
| New projects default to .NET backends, .NET QA and React front ends | `CLAUDE.md:13-21` lists Java, Node and Rust backends and Blazor as defaults. `README.md:26-40` lists every lane as an equal install. `CLAUDE.md:313-319` maps `qa/`, `frontend/` and `backend/` to all their plugins | Frozen lanes marked in the manifest (F1). Stack defaults, repo map and README describe current and frozen lanes separately (M1) |
| Projects on a frozen lane keep working | Seven local projects enable a lane this plan freezes (§3) | Frozen plugins keep loading unchanged (D1, D9) |
| Kept plugins hand new work to current stacks | `frontend/react/skills/component-testing/SKILL.md:41` and `CLAUDE.md:193` send journeys to `qa-ui-typescript`. `backend/python/agents/be-python.md:36,42,58` routes CI to `qa-cicd-typescript`, container tests to `qa-api-typescript` and the contract to `be-node`. `product/skills/solution-blueprint/SKILL.md:112-114`, `product/skills/writing-plans/SKILL.md:137`, `product/skills/writing-plans/references/plan-format.md:138` and `product/skills/experience-plan/SKILL.md:125` offer every lane as an agent. `CONTRIBUTING.md:42` and `engineering/writing-for-agents/references/skill-mechanics.md:76` name `be-java` as the reference agent | Every routing reference in a kept plugin names the peer by role, with the .NET peer as the default (R1, §4) |
| A Python lane in `tooling` | `tooling/skills/mcp-builder/SKILL.md:22-23` and `tooling/skills/cli-builder/SKILL.md:21-25` know TypeScript, .NET and Java. Python projects get a TypeScript sidecar | `references/python.md` in both builders, and a Python row in both lane tables (T1, §5) |
| A home for AI work (agent loops, model SDKs, scripted-model tests) | `ai-development/` holds `claude-api` and `mcp-builder`, neither registered in any plugin (`docs/skills-catalog.md:24`). Anvil uses `be-node` and `qa-typescript` | `ai-typescript` and `ai-python` plugins, category `ai` (A1, A2, §6) |
| The check script knows the new category | `tools/plugin-surface-check.py:42` lists `STACK_CATEGORIES = ("qa", "fe", "be", "mobile", "desktop")`. Check 5 fails a skill registered by two categories | `"ai"` added (F1) |
| The library's own docs describe the new layout | The catalog, `README.md`, `CONTRIBUTING.md` and `CLAUDE.md` describe 24 equal plugins | M1, including a "Frozen lanes" section with the switch steps for a project |

## 2. The target lineup

| Plugin | State after 019 | Folder |
|---|---|---|
| `be-dotnet` | current | `backend/dotnet/` |
| `be-python` | current, unchanged in scope: the sandboxed upload worker | `backend/python/` |
| `fe-react` | current, the main front end | `frontend/react/` |
| `qa-dotnet` | current, the QA stack for every project | `qa/dotnet/` |
| `tooling` | current, plus a Python lane | `tooling/` |
| **`ai-typescript`** | **new** | `ai-development/typescript/` + `ai-development/_shared/` |
| **`ai-python`** | **new** | `ai-development/python/` + `ai-development/_shared/` |
| `be-java`, `be-node`, `be-rust` | **frozen** | unchanged |
| `qa-java`, `qa-typescript` | **frozen** | unchanged |
| `fe-blazor` | **frozen** | unchanged |
| Every other plugin | unchanged, except routing text (R1) | — |

The marketplace goes from 24 plugins to 26.

## 3. What "frozen" means

- **Still registered and installable.** The manifest entry, the folder, the skills, the agents and the
  rules skill stay. A project that enables the plugin keeps working.
- **Marked.** The manifest `description` starts with `Frozen (2026-12-15): no new projects. Kept until
  no project enables it; see README "Frozen lanes". ` followed by the old description.
- **Not maintained.** No new skill and no version bump. A change goes in only when it keeps the plugin
  loading, for example a rename that another plan forces on every plugin.
- **Not offered.** No kept skill, agent, command or default offers a frozen plugin for new work (R1).
  The README lists frozen plugins in their own section, not in the install block.
- **Removed later, one plugin at a time.** When no project enables a frozen plugin, a later plan deletes
  its folder and its manifest entry, together with the references §4 left pointing at it.

**Projects that enable a lane this plan freezes** (found 2026-12-15 by reading each
`.claude/settings.json` under `~/RiderProjects`). The owner migrates them one at a time after 019 lands:

| Project | Frozen lanes it enables | Moves to |
|---|---|---|
| `tcms` | `be-java`, `qa-java` (+ `tooling` Java lane) | `be-dotnet`, `qa-dotnet` |
| `ERP` | `be-java` (+ `tooling` Java lane) | `be-dotnet` |
| `Template` | `qa-java` | `qa-dotnet` |
| `spring-petclinic` | `be-java` | `be-dotnet`, or retired |
| `photo-viewer` | `be-rust`, `qa-java` | `be-dotnet`, `qa-dotnet` |
| `mission-control` | `be-node` | `be-dotnet` |
| `agentic-shop` | `be-node`, `qa-typescript` (+ `be-python`, `tooling`) | `be-dotnet`, `qa-dotnet` |
| `anvil` | `be-node`, `qa-typescript` (+ `be-python`, `tooling`) | `ai-typescript` (stays on Node, O5) |

## 4. Routing references in kept plugins

**The rule.** A kept file that hands work to a peer names the peer by its role, then the default:
"the `qa-ui-<stack>` peer (`qa-ui-dotnet` by default)". A kept file never names a frozen plugin as the
only choice, and never offers one in a list of agents for new work.

**Found 2026-12-15** (R1 re-runs the grep in §8 and fixes every hit, not only these):

| File | Today | After R1 |
|---|---|---|
| `CLAUDE.md:193` | E2E belongs to "the `qa-ui-typescript` peer" | the `qa-ui-<stack>` peer, `qa-ui-dotnet` by default |
| `frontend/react/skills/component-testing/SKILL.md:41` | "Belongs to `qa-ui-typescript`" | same rewrite. The other `frontend/react/` hits follow the same rule |
| `mobile/react-native/skills/rules/SKILL.md:11` | TypeScript "is shared with fe-react, be-node and qa-typescript" | stays: it describes file globs, not routing. A frozen lane's files may still be present |
| `backend/python/agents/be-python.md:36,42,58` | CI → `qa-cicd-typescript`, container contract → `qa-api-typescript`, contract change → `be-node` | the host's `qa-cicd-<stack>`, `qa-api-<stack>` and `be-<stack>` peers, `.NET` by default |
| `product/skills/solution-blueprint/SKILL.md:112-114` | Backend: `be-dotnet` · `be-java` · `be-node` · `be-python` · `be-rust`. Frontend: `fe-blazor` · `fe-react` | Backend: `be-dotnet` · `be-python` (upload worker only). AI: `ai-typescript` · `ai-python`. Frontend: `fe-react`. One line naming the frozen lanes as "only where the project already uses one" |
| `product/skills/writing-plans/SKILL.md:137`, `product/skills/writing-plans/references/plan-format.md:138` | catalog agent lists name every lane | current agents first (`be-dotnet`, `be-python`, `ai-typescript`, `ai-python`, `fe-react`, …), frozen ones after "and, on a project that still uses one," |
| `product/skills/writing-plans/references/plan-format.md:116,399-402` | worked examples use `be-node` and `qa-api-typescript` | stay. They are examples of the format, and rewriting them changes no routing |
| `product/skills/experience-plan/SKILL.md:125` | `fe-react` \| `fe-blazor` | `fe-react` (`fe-blazor` only where the project already uses it) |
| `desktop/windows/skills/test-ids/SKILL.md:3` | "Not for writing desktop tests (qa-desktop-typescript)" | `qa-desktop-<stack>` |
| `CONTRIBUTING.md:42`, `engineering/writing-for-agents/references/skill-mechanics.md:76` | reference agent `backend/java/agents/be-java.md` | `backend/dotnet/agents/be-dotnet.md`, if it meets the skeleton that line describes; R1 checks it first |
| `design/rules/SKILL.md:38`, `security/security-hardening/SKILL.md:43`, `desktop/windows/skills/test-ids/SKILL.md:19` | list `fe-blazor` beside `fe-react` | stay. They list rule folders or middleware a project may have, not routing |

**Never rewritten:**
- The frozen plugins' own folders: `backend/{java,node,rust}/`, `qa/{java,typescript}/`,
  `qa/{cicd,reporting}/{java,typescript}/`, `frontend/blazor/`, `auth/{auth0,cognito}-blazor/`,
  `observability/{opentelemetry,structured-logging}-{java,node,rust}/` (D9).
- `qa/dotnet/` text that mentions how the Java or TypeScript lane does something. It stays true while
  those lanes are frozen.
- `docs/plans/implemented/`, `docs/audits/`, `tools/fixtures/`, this plan.

## 5. Tooling: the Python lane

Both builders get a Python row and a `references/python.md`. The Java rows stay, because `tcms` and
`ERP` use them; each gets a "frozen with `be-java`" note (D5).

| Builder | Python lane | Applies when |
|---|---|---|
| `mcp-builder` | The official MCP Python SDK (`mcp` on PyPI, with its FastMCP server API), stdio and Streamable HTTP | The capabilities are in-process Python (an `ai-python` project) and not reachable over HTTP. A Python service with an HTTP API keeps the TypeScript sidecar, as today |
| `cli-builder` | `argparse` from the standard library, packaged as a `uv` tool entry point (`[project.scripts]`) | The project's stack is Python (D6) |

T1 reads the current SDK version and its documentation before writing a line (CLAUDE.md "The SDKs
move"; `engineering:source-grounding`). The Python files keep `tooling`'s one response envelope, one
closed error vocabulary, clamped paging and the gate on destructive capabilities, exactly as
`references/typescript.md` does. The `tooling-engineer` agent's SDK list
(`tooling/agents/tooling-engineer.md:18`) gains the Python SDK.

## 6. The AI lanes

**Plugins.** `ai-typescript` and `ai-python`, category `ai`. Each depends on `engineering` and
`tooling`. Each has one orchestrator agent and a front-door command with the plugin's name, like the
`be-*` plugins.

**Layout.**

```
ai-development/
  claude-api/            # unchanged, unregistered, loaded by path (D10)
  mcp-builder/           # unchanged, unregistered (wraps a third-party API)
  _shared/
    agent-design/        # SKILL.md: the stack-neutral agent rules (registered by both plugins)
  typescript/
    agents/ai-typescript.md
    commands/ai-typescript.md
    skills/{rules,agent-runtime,unit-testing,conventions-review}/
  python/
    agents/ai-python.md
    commands/ai-python.md
    skills/{rules,agent-runtime,unit-testing,conventions-review}/
```

**What each skill owns:**

| Skill | Owns | Does not own |
|---|---|---|
| `_shared/agent-design` | One loop per agent, tools with typed inputs and a result envelope, tool-error repair, per-principal isolation, budgets and a kill switch, prompt-cache-stable prefixes, human approval on consequential tools, what is logged and never logged | Model-specific API detail (`claude-api`), MCP server rendering (`tooling`), on-screen AI behaviour (`design:ai-experience`) |
| `<lane>/agent-runtime` | The lane's SDKs: the Anthropic SDK, the Claude Agent SDK (both lanes have one), the Vercel AI SDK (TypeScript) as the multi-provider option; streaming, retries, structured output, where the loop runs. Loads `ai-development/claude-api` by path for API facts | Building an MCP server (`tooling:mcp-builder`) |
| `<lane>/unit-testing` | Dev-side tests with a scripted model: Vitest (TypeScript) or pytest (Python), a fake clock, and a no-spend guard that fails any test reaching a model vendor. ≥ 80% branch floor (CLAUDE.md "Test code rules") | Real-model evals and red-teaming: `qa-dotnet`'s `ai-feature-testing` and `ai-answer-quality-testing` (D7) |
| `<lane>/conventions-review` | Reviewing the lane's code against its rules and `agent-design` | — |
| `<lane>/rules` | Installs the lane's rule files to `.claude/rules/ai-<lane>/` | — |

**Rule files.**
- **TypeScript:** `ai-typescript.md` (strict mode, Zod at every tool and model boundary, `Result` over
  throwing for expected failures), `ai-typescript-tests.md`, `ai-typescript-config.md`.
- **Python:** `ai-python.md` (uv, ruff, `mypy --strict`, pydantic at every tool and model boundary),
  `ai-python-tests.md`, `ai-python-config.md`.

Each rules skill copies the shape of `backend/python/skills/rules/SKILL.md`: the `paths:` defaults, the
step that fits them to the project, and the `replace | keep | beside` argument.

**Loaded by path, not registered** (D4): `ai-development/claude-api` (both lanes), and
`observability/opentelemetry-node` and `observability/structured-logging-node` (TypeScript lane).
Registering them would fail check 5 of `tools/plugin-surface-check.py`, because `be-node` (category
`be`) registers the observability skills. Every installed plugin's cache holds the whole repo
(`"source": "./"`), so a path load works. When `be-node` is removed, its observability skills move to
`ai-typescript`'s registration. Python has no observability skill yet (O6).

**Written from public documentation only.** Anvil is licensed PolyForm Noncommercial and this library
is MIT. A lane skill may describe the patterns Anvil uses, but its text comes from the vendors' and
standards' documentation, never from Anvil's code or docs.

## 7. How the work is done

R1 finds references with the grep in §8, then edits each hit by hand. The sentence around each one
changes, so a script cannot do the rewrite. F1 and A1/A2 edit `.claude-plugin/marketplace.json` with
a scratchpad Python script that loads and dumps the JSON. The script never sits in the repo.

## 8. What G1 sweeps

```bash
python3 tools/plugin-surface-check.py                   # OK
python3 tools/skill-lint.py | tail -1                   # findings ≤ the baseline in F1's As built note
python3 tools/token-audit.py --violations-only | tail -2  # 1 total: be-java's unit-testing/SKILL.md, the known baseline (D11)
python3 -m pytest tools/test_skill_lint.py -q           # green
python3 tools/qa-version-check.py                       # OK
K='--exclude-dir=.git --exclude-dir=implemented --exclude-dir=audits --exclude-dir=fixtures'
F='^\./(backend/(java|node|rust)|qa/(java|typescript)|qa/(cicd|reporting)/(java|typescript)|frontend/blazor|auth/(auth0|cognito)-blazor|observability/(opentelemetry|structured-logging)-(java|node|rust)|qa/dotnet)/|^\./(qa/(cicd|reporting)/agents/qa-(cicd|reporting)-(java|typescript)|observability/agents/observability-engineer-(java|node))\.md|^\./\.claude-plugin/marketplace\.json|^\./docs/(plans|research)/'
grep -rnE $K 'qa-(ui|api|mobile|cicd|desktop|llm|reporting)-typescript|qa-(ui|api|mobile|cicd|desktop|llm|reporting)-java' . | grep -vE "$F" | grep -vE '<stack>|by default|still uses|frozen|\| Q1 \|'   # prints nothing
grep -rnE $K 'agents/be-java\.md' . | grep -vE "$F"                                                    # prints nothing
python3 - <<'PY'
import json
d = json.load(open('.claude-plugin/marketplace.json'))
p = {x['name']: x for x in d['plugins']}
frozen = ['be-java', 'qa-java', 'be-node', 'qa-typescript', 'be-rust', 'fe-blazor']
assert all(p[n]['description'].startswith('Frozen (2026-12-15)') for n in frozen)
assert all(not x['description'].startswith('Frozen') for n, x in p.items() if n not in frozen)
for n in ('ai-typescript', 'ai-python'):
    assert set(p[n].get('dependencies', [])) == {'engineering', 'tooling'}, n
assert len(p) == 26
print('OK')
PY
```

What none of these can show is whether Claude Code loads the two new plugins and whether a frozen
plugin still loads unchanged. The user checks that after a restart (Status).

**What a halfway stop leaves:**
- After F1: frozen plugins are marked and still load. Kept text still routes to them.
- After R1: routing is current, but `tooling` has no Python lane and the AI plugins do not exist.
- After T1: `tooling` has the Python lane. No AI plugin.
- After A1 or A2: one or both AI plugins load, but the README, catalog and `CLAUDE.md` do not describe
  them.

## 9. Decisions

**D1 — The six lanes are frozen, not deleted.** Owner's answer, 2026-12-15: "draft the plan, we will
implement it and then i will migrate them one by one to dotnet". Projects move one at a time after
019, so each lane has to keep loading until its last project has moved.

| Option | Verdict | Why |
|---|---|---|
| Freeze now, remove each lane in a later plan when no project enables it | **chosen** | No project breaks, and each removal is small and checkable |
| Delete in 019, as 016 did with `dev` | rejected | Seven projects (§3) would lose their lanes at their next plugin update, before the owner has migrated them |

Cost: the frozen folders, about 500 files, stay in the repo and in every plugin cache until removed.

**D2 — AI work is its own category, `ai-*`, not a `be-*` lane.** An agent runtime or an AI library
such as Anvil is not a service backend. `be-node`'s patterns (NestJS or Express, Prisma or Drizzle,
repository, CQRS) do not fit it, and the AI-specific knowledge has no plugin today. Cost: a sixth
stack category in `tools/plugin-surface-check.py`.

**D3 — The AI lanes live in `ai-development/`.** The folder already owns "apps built on top of a hosted
model" (`README.md:132`). Cost: none; `claude-api` and `mcp-builder` stay where they are.

**D4 — The AI lanes load `claude-api` and the Node observability skills by path.** Check 5 forbids
two categories registering one skill, and `claude-api` is a reserved built-in name
(`tools/plugin-surface-check.py:30`). Cost: the TypeScript agent names the paths in its `Load` table.

**D5 — `tooling` keeps its Java lane while `be-java` is frozen.** `tcms` and `ERP` enable `tooling`
with Java backends. The Java rows are removed in the same later plan that removes `be-java`. Cost:
`tooling` describes a lane that `README.md` lists as frozen.

**D6 — The Python CLI uses `argparse`.** CLAUDE.md "Prefer the platform": the standard library parses
typed options with `type=` and needs no dependency.

| Option | Verdict | Why |
|---|---|---|
| `argparse` | **chosen** | No dependency; typed via `type=` |
| Typer | rejected | A dependency for type-hint sugar |
| Click | rejected | A dependency; decorators hide the parser |

Cost: subcommand help needs a little more code than Typer.

**D7 — Real-model evals stay with QA.** The owner's rule (2026-12-15) is that every end-to-end test
belongs to the QA stack. `qa-dotnet` already ships `ai-feature-testing` and `ai-answer-quality-testing`
and tests an AI service over its API. The lanes test with a scripted model only. Cost: evals for an AI
library with no HTTP surface, such as Anvil, need an HTTP host before `qa-dotnet` can drive them.

**D8 — Routing names a peer by role, with .NET as the default.** "The `qa-ui-<stack>` peer
(`qa-ui-dotnet` by default)" stays correct for a frozen project and points new projects at .NET. A
hard switch to `qa-ui-dotnet` would misroute `agentic-shop` and `anvil` until they migrate.

**D9 — Frozen plugins are not edited.** Their text keeps naming their own peers. Editing them would
spend effort on lanes that are going away.

**D10 — `claude-api` stays unregistered.** Its name is a Claude Code built-in
(`tools/plugin-surface-check.py:30`, plan 004 D2).

**D11 — The token-audit baseline has one known violation, and it stays.** On 2026-12-15, before any
019 change, `python3 tools/token-audit.py --violations-only` exits 1 with one violation:
`backend/java/skills/unit-testing/SKILL.md` is 16,035 characters, over the file budget. It is in a
frozen plugin, which 019 does not edit (D9). Every 019 gate accepts that one violation and no other.
Cost: the audit stays red until `be-java` is removed.

**D12 — R1 widened §8's routing-grep exclusions, because the original ones listed hits no kept plugin owns (2026-12-15).**
The grep's folder filter missed frozen files that sit in shared folders: `qa/cicd/agents/qa-{cicd,reporting}-{java,typescript}.md`
and `observability/agents/observability-engineer-{java,node}.md` (D9: frozen plugins are not edited), the registry paths in
`.claude-plugin/marketplace.json`, and other plans and research under `docs/plans/` and `docs/research/`. The filter now excludes
them, and the last `grep -vE` also keeps `plan-format.md`'s worked example row (`| Q1 |`), which §4 says stays. Original reading:
the grep prints nothing with the old filter. Cost: `README.md` and `docs/skills-catalog.md` stay in the sweep, so M1 clears them.

## Answered questions (2026-12-15)

- **O1 — Delete the six lanes, or freeze them?** "draft the plan, we will implement it and then i will
  migrate them one by one to dotnet". Read as freeze (D1).
- **O2 — Where does the plan live?** In SkillsLibrary, `docs/plans/`, so Plan Queue can run it.
- **O3 — Who writes end-to-end tests?** The QA stack. The front-end team writes unit tests and perhaps
  integration tests.
- **O4 — React or Blazor?** React is the only front end. Blazor is frozen, because AI writes the code
  and Blazor's shared C# models save little.
- **O5 — Does Anvil stay on Node?** Yes. It moves to `ai-typescript`, not to .NET.

## Open questions

| # | Question | Options | Blocks | Owner |
|---|---|---|---|---|
| O6 | Does `ai-python` need an `opentelemetry-python` skill? | Write one in a later plan · load the stack-neutral `observability/logs-traces-setup` only | Nothing in 019. A2 says the gap in its agent | owner |
| O7 | Does `ai-typescript` need skills for browser-safe packages and WebMCP, which Anvil uses? | Add them when Anvil switches · keep them in Anvil's own rules | Anvil's switch, not 019 | owner |
| O8 | Anvil's WebMCP UI tests use Playwright's 1.64 `page.webmcp`, taught on the TypeScript lane only. `qa-dotnet` is on Playwright 1.63 (`CLAUDE.md:153`) | Keep `qa-typescript` for Anvil until .NET 1.64 ships · test WebMCP through the page's JavaScript from .NET | Anvil's switch from `qa-typescript`, not 019 | owner |

## 10. Tasks

### F1 — Freeze six plugins in the manifest, and add the `ai` category to the check

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The six frozen plugins' manifest descriptions start with the §3 marker, no other
plugin's does, and `tools/plugin-surface-check.py` knows the `ai` category. `python3
tools/plugin-surface-check.py` prints `OK`.
**Depends on:** none.
**Budget:** ~85k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2, §3, §8 6k.
- The six manifest entries ~15k.
- `tools/plugin-surface-check.py` ~6k.
- The scratchpad script and its output ~5k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 -m pytest tools/test_skill_lint.py -q`

- **Baseline.** Record `python3 tools/skill-lint.py | tail -1` before any change, in As built. G1
  compares against it.
- **Manifest.** A scratchpad script prepends §3's marker to the `description` of `be-java`, `qa-java`,
  `be-node`, `qa-typescript`, `be-rust` and `fe-blazor`, and changes nothing else. Keep the key order
  and the file's indentation; diff the file to prove only six lines changed.
- **Check script.** Add `"ai"` to `STACK_CATEGORIES` at `tools/plugin-surface-check.py:42`. Change
  nothing else: `BANNED_SUFFIXES` already bans the lane suffixes the AI skills must avoid.
- **Not in F1:** routing text (R1), the README and `CLAUDE.md` (M1), the new plugins (A1, A2).
- **As built (2026-12-15):** baseline `python3 tools/skill-lint.py | tail -1` printed `0 findings`
  (G1 compares against it). `.claude-plugin/marketplace.json`: six `description` lines changed (be-java,
  qa-java, be-node, qa-typescript, be-rust, fe-blazor), `git diff --stat` 6 insertions, 6 deletions, no
  other line. `tools/plugin-surface-check.py:42` `STACK_CATEGORIES` now ends with `"ai"`. Gate:
  `python3 tools/plugin-surface-check.py` printed `OK`; `python3 -m pytest tools/test_skill_lint.py -q`
  printed `95 passed`. No divergence from the plan. Built but unverified: no session has loaded a frozen
  plugin from the edited manifest.

### R1 — Every routing reference in a kept plugin names the peer by role

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** The two routing greps in §8 print nothing, and the rows of §4's table marked "stay"
are unchanged.
**Depends on:** F1 (same tree; F1's baseline).
**Budget:** ~130k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §4, §8, D8, D9 6k.
- The grep output ~10k.
- About 15 files read around their hits ~40k.
- About 15 files modified 22k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- The two routing greps in §8
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py frontend/react backend/python product engineering desktop/windows | tail -1`

- Run §8's first grep without its last filter to see every hit. Fix each hit by §4's rule, in the
  file's own words. A hit inside a "Never rewritten" path stays.
- `CLAUDE.md:193`: rewrite the E2E clause only. M1 owns the rest of `CLAUDE.md`.
- `backend/python/agents/be-python.md`: the worker's host repo is TypeScript today (`agentic-shop`) and
  becomes .NET. Name the host's peers by role, `.NET` by default.
- Reference agent: read `backend/dotnet/agents/be-dotnet.md` against the skeleton
  `engineering/writing-for-agents/references/skill-mechanics.md` describes. If it meets it, point
  `CONTRIBUTING.md:42` and `skill-mechanics.md:76` at it. If it does not, record a dated `D<n>` and
  leave both lines.
- **Not in R1:** stack defaults and the repo map in `CLAUDE.md`, `README.md`, the catalog (M1); any file
  in a frozen folder (D9).
- **As built (2026-12-15):** 47 files changed. Peers named by role, `.NET` by default, in `CLAUDE.md:193`;
  `frontend/react/` (`fe-react.md`, `component-testing`, `migration`, `standards-audit` and its two references);
  `mobile/` (all four agents, `test-ids`, `accessibility`, `unit-testing`, `standards-audit`, `component-testing`,
  `error-handling`, `native-modules`, `styling`, `rules/react-native-tests.md`, `release/references/eas.md`);
  `desktop/macos` and `desktop/windows` (agents and skills, incl. `test-ids:3`); `qa/_shared/desktop-testing`;
  `backend/python` (`be-python.md:3,36,42,58` and `unit-testing:11`, the worker's host named as "host service");
  `product` (`solution-blueprint` catalog: Backend `be-dotnet` · `be-python`, new AI row, Frontend `fe-react`, a
  frozen-lanes line; `writing-plans/SKILL.md:137` and `plan-format.md:138`; `experience-plan:125`; the example
  skeleton row 66 now `qa-ui-dotnet`); `engineering/agent-orientation-cache` example filename. Reference
  agent: `backend/dotnet/agents/be-dotnet.md` meets the skeleton (role paragraph, every-run steps, steps table
  with conditional `Load`, boundaries, orientation update, `Mode:` report), so `CONTRIBUTING.md:42` and
  `skill-mechanics.md:76` now point at it. `plan-format.md:116,399-404` and `mobile/react-native` rules `:11` untouched.
  Divergence: D12 (the §8 filter). Gate: first grep prints only `README.md:127` and `docs/skills-catalog.md`
  lines (M1's, via the old-filter-plus-D12 filter), second grep prints nothing; `plugin-surface-check` `OK`;
  `skill-lint` over the named folders `0 findings` (whole repo `0 findings`); `token-audit --violations-only`
  `1 total`, `be-java` only (one edit pushed `component-testing/SKILL.md` to 16,001 chars and was shortened).
  Built but unverified: nothing runs these skills.

### T1 — `tooling` has a Python lane in both builders

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `tooling/skills/mcp-builder/references/python.md` and
`tooling/skills/cli-builder/references/python.md` exist. Both builders' lane tables have a Python row
pointing at them, the Java rows carry the "frozen with `be-java`" note, and
`tooling/agents/tooling-engineer.md:18` names the Python SDK.
**Depends on:** R1 (same tree).
**Budget:** ~120k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §5, D5, D6 4k.
- Both builders' `SKILL.md` and `references/typescript.md` as the pattern ~25k.
- `tooling/_shared/capability-contract/references/output-contract.md` ~6k.
- The MCP Python SDK docs and `argparse` docs, read for this session ~15k.
- 2 files created, 3 modified ~9k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py tooling | tail -1`
- `python3 tools/token-audit.py --violations-only | tail -2` (only the known be-java violation, D11)

- Read the installed MCP Python SDK's current version from PyPI and its documentation before writing
  (`engineering:source-grounding`). Cite the page and the date in the reference, as
  `references/typescript.md` does.
- Each `references/python.md` mirrors its TypeScript sibling section by section: the envelope, the
  closed error vocabulary, clamped paging, the destructive gate, the smoke test per capability.
- `mcp-builder/SKILL.md:22-23`: a Python service with an HTTP API keeps the TypeScript sidecar. The
  Python row applies only to in-process capabilities (§5).
- **Not in T1:** removing the Java lane (D5); the AI plugins (A1, A2).

### A1 — `ai-typescript` loads, with its shared skill

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `.claude-plugin/marketplace.json` registers `ai-typescript` (dependencies
`engineering` and `tooling`; skills `ai-development/_shared/agent-design` and the four in
`ai-development/typescript/skills/`; agent `ai-typescript`; command `/ai-typescript`), and every path
§6 lists for it exists. `python3 tools/plugin-surface-check.py` prints `OK`.
**Depends on:** T1 (same tree; `agent-runtime` hands MCP work to `tooling`).
**Budget:** ~150k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6, D2, D4, D7 5k.
- `backend/python/` rules skill, agent and command as the shape ~15k.
- `.skill-template/` and `engineering/writing-for-agents/SKILL.md` ~10k.
- The Anthropic TypeScript SDK, Claude Agent SDK and Vercel AI SDK docs, read for this session ~20k.
- 9 files created, manifest modified ~22k.
- Gate read-back 10k.
- Churn ×1.2.

Split point if it overruns: `_shared/agent-design` alone, then the TypeScript lane.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py ai-development | tail -1`
- `python3 tools/token-audit.py --violations-only | tail -2` (only the known be-java violation, D11)
- `python3 -m pytest tools/test_skill_lint.py -q`

- Copy the shapes from `.skill-template/` and `backend/python/`: frontmatter, `Load` table, `Mode:`
  line, rules skill steps. Descriptions follow R1 of `engineering/writing-for-agents/SKILL.md`.
- The agent's `Load` table names `ai-development/claude-api/SKILL.md`,
  `observability/opentelemetry-node/SKILL.md` and `observability/structured-logging-node/SKILL.md` by
  path (D4).
- Fences, each one sentence in the skill that owns it: MCP servers → `tooling:mcp-builder`; real-model
  evals → `qa-dotnet` (D7); on-screen AI behaviour → `design:ai-experience`.
- Every SDK fact cites the vendor's page and the date read. No text from Anvil (§6).
- **Not in A1:** `ai-python` (A2); README, catalog and `CLAUDE.md` (M1).

### A2 — `ai-python` loads

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `.claude-plugin/marketplace.json` registers `ai-python` (dependencies `engineering`
and `tooling`; skills `ai-development/_shared/agent-design` and the four in
`ai-development/python/skills/`; agent `ai-python`; command `/ai-python`), and every path §6 lists for
it exists. `python3 tools/plugin-surface-check.py` prints `OK`.
**Depends on:** A1 (same tree; `_shared/agent-design` and the TypeScript lane as the shape).
**Budget:** ~125k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §6, D4, D7 4k.
- `ai-development/typescript/` as A1 left it ~20k.
- `backend/python/skills/rules/` ~10k.
- The Anthropic Python SDK and Claude Agent SDK (Python) docs, read for this session ~15k.
- 8 files created, manifest modified ~18k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/skill-lint.py ai-development | tail -1`
- `python3 tools/token-audit.py --violations-only | tail -2` (only the known be-java violation, D11)

- Mirror A1's lane for Python: uv, ruff, `mypy --strict`, pydantic at tool and model boundaries,
  pytest with a scripted model and the no-spend guard.
- The agent loads `ai-development/claude-api/SKILL.md` by path. It says that no Python observability
  skill exists yet (O6).
- MCP servers in Python go through `tooling:mcp-builder`'s Python lane (T1).
- **Not in A2:** README, catalog and `CLAUDE.md` (M1).

### M1 — The catalog, README, CONTRIBUTING, CLAUDE.md and the "Frozen lanes" section

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** `README.md`, `docs/skills-catalog.md`, `CONTRIBUTING.md` and `CLAUDE.md` describe the
§2 lineup: 26 plugins, the six frozen ones in their own README section with the steps to move a
project off one, `ai-typescript` and `ai-python` in the install block, the dependency table and the
rules table.
**Depends on:** A2 (describes what A1 and A2 built).
**Budget:** ~140k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §2, §3, §6 and the As built notes 10k.
- `README.md` ~20k.
- `docs/skills-catalog.md`, the sections that change ~25k.
- `CONTRIBUTING.md` 4k.
- 4 files modified 6k.
- Gate read-back 10k.
- Churn ×1.2.

**Gate: own tests.**
- `python3 tools/plugin-surface-check.py`
- `python3 tools/token-audit.py --violations-only | tail -2` (only the known be-java violation, D11)
- `grep -nE 'be-java|be-node|be-rust|qa-java|qa-typescript|fe-blazor' README.md CLAUDE.md` (every hit is
  in a frozen-lane line or section)

- `CLAUDE.md`: stack defaults (`:13-21`) list the current stacks first and the frozen ones as
  "frozen: only where a project already uses one". Add the AI lanes. Repo map (`:313-319`): add the
  `ai-development/` row with both plugins; mark frozen plugins. The Blazor rules section stays, headed
  as frozen.
- `README.md`: the install block lists current plugins only; a "Frozen lanes" section lists the six,
  what frozen means (§3) and how a project moves off one: disable it in `.claude/settings.json`, enable
  the replacement, run the replacement's rules skill, delete the old `.claude/rules/<plugin>/` folder.
  The plugin count becomes 26.
- `docs/skills-catalog.md`: entries for the two AI plugins and their skills; a frozen note on the six.
- The routing grep in §8 still prints the lines R1 left for M1: `README.md:127` and `docs/skills-catalog.md`
  (`qa-*-java`, `qa-*-typescript` peers named for new work). Apply §4's rule or a frozen note to each.
- **Not in M1:** any skill text outside these four files.

### G1 — The whole sweep, and filing the plan

**Stack:** `docs` · **Agent:** `general-purpose`
**Deliverable:** Every command in §8 passes on the merged tree, and the plan is filed.
**Depends on:** M1.
**Budget:** ~90k. Drivers:
- Floor and `CLAUDE.md` 25k.
- This plan §8 and the As built notes 10k.
- The sweep output ~25k.
- Fixes ~15k.
- The merge ~5k.
- Churn ×1.2.

**Gate (this is the last runnable task, so it runs the whole set once more across the plan, in
order):** the commands in §8.

- Run §8 once. Fix each failure at the narrowest file, rerun only what failed, then run §8 once more.
- Merge `master` into the plan's branch (close-out step 6). Where a plan merged since F1 routes new work
  to a frozen lane, apply §4's rule to it.
- **Status, when filing.** Name as unverified that no session has loaded `ai-typescript` or
  `ai-python`, and none has confirmed a frozen plugin still loads. The user restarts, types
  `/ai-typescript` and `/ai-python`, and opens one project per frozen lane.
- **Not in G1:** new restructuring. A finding outside §8 goes into Status as a follow-up.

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

- F1, R1, T1, A1, A2, M1 and G1 run one after another. Each one edits files the next one reads or
  builds, so none runs beside another.
- No prompt edits a file inside a frozen plugin's folder, switches a project over, or pushes.

| # | Stack | Agent | Depends on | Runs beside | Budget |
|---|---|---|---|---|---|
| F1 | `docs` | `general-purpose` | none | — | ~85k |
| R1 | `docs` | `general-purpose` | F1 | — | ~130k |
| T1 | `docs` | `general-purpose` | R1 | — | ~120k |
| A1 | `docs` | `general-purpose` | T1 | — | ~150k |
| A2 | `docs` | `general-purpose` | A1 | — | ~125k |
| M1 | `docs` | `general-purpose` | A2 | — | ~140k |
| G1 | `docs` | `general-purpose` | M1 | — | ~90k |
| — | restart, try `/ai-typescript` and `/ai-python`, then migrate projects one at a time (§3) | **the user** | G1 | — | — |

F1 and R1 have landed.

---

### R1 — Every routing reference in a kept plugin names the peer by role (general-purpose, docs)

````
Depends on: F1
Agent: general-purpose · Stack: docs

Task R1 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: make every kept skill, agent and
command route new work to current stacks, naming the peer by role with .NET as the default.

Deliverable: the two routing greps in the plan's §8 print nothing, and the rows of §4's table marked
"stay" are unchanged.

Read, in this order:
1. CLAUDE.md, the "Planning" section and line 193.
2. The plan: §4 (the rule, the table, "Never rewritten"), §8 (the greps), D8, D9, task R1 (and F1's As
   built note), and "Close-out — every task".
3. Each file a grep hits, around the hit only.

Do:
- Run §8's first grep without its last `grep -vE` filter, to see every hit. Fix each by §4's rule in
  the file's own words: "the `qa-ui-<stack>` peer (`qa-ui-dotnet` by default)". Hits inside a "Never
  rewritten" path stay.
- CLAUDE.md:193: rewrite the E2E clause only. M1 owns the rest of CLAUDE.md.
- backend/python/agents/be-python.md lines 36, 42 and 58: the worker's host repo is TypeScript today
  and will be .NET; name the host's qa-cicd-<stack>, qa-api-<stack> and be-<stack> peers, .NET by
  default.
- product/skills/solution-blueprint/SKILL.md:112-114, product/skills/writing-plans/SKILL.md:137,
  product/skills/writing-plans/references/plan-format.md:138, product/skills/experience-plan/SKILL.md:125:
  current agents first (be-dotnet, be-python, ai-typescript, ai-python, fe-react, ...), frozen ones only
  "on a project that still uses one". The worked examples at plan-format.md:116 and :399-402 stay.
- desktop/windows/skills/test-ids/SKILL.md:3: qa-desktop-<stack>.
- Reference agent: read backend/dotnet/agents/be-dotnet.md against the skeleton that
  engineering/writing-for-agents/references/skill-mechanics.md describes. If it fits, point
  CONTRIBUTING.md:42 and skill-mechanics.md:76 at it; if not, leave both and record a dated D<n>.

Traps:
- Never edit a file inside backend/{java,node,rust}/, qa/{java,typescript}/,
  qa/{cicd,reporting}/{java,typescript}/, frontend/blazor/, auth/{auth0,cognito}-blazor/ or the
  java/node/rust observability folders (D9). qa/dotnet/ text that describes the other lanes stays.
- A description edit must keep the R1 shape of engineering/writing-for-agents/SKILL.md and the
  token budget; run token-audit after any description change.
- ai-typescript and ai-python do not exist yet. Naming them in a list of agents is fine; linking to
  their files is not.

Gate:
  the two routing greps in the plan's §8
  python3 tools/plugin-surface-check.py
  python3 tools/skill-lint.py frontend/react backend/python product engineering desktop/windows | tail -1
  python3 tools/token-audit.py --violations-only | tail -2   (only the known be-java violation, D11)

Commit: `docs: route new work to current stacks, peers by role (019 R1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### T1 — tooling has a Python lane in both builders (general-purpose, docs)

````
Depends on: R1
Agent: general-purpose · Stack: docs

Task T1 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: add a Python lane to
tooling:mcp-builder and tooling:cli-builder.

Deliverable: tooling/skills/mcp-builder/references/python.md and
tooling/skills/cli-builder/references/python.md exist; both builders' lane tables have a Python row
pointing at them; the Java rows carry a "frozen with be-java" note; and
tooling/agents/tooling-engineer.md:18 names the MCP Python SDK.

Read, in this order:
1. CLAUDE.md, "Simplicity" and "Version policy".
2. The plan: §5, D5, D6, task T1, and "Close-out — every task".
3. tooling/skills/mcp-builder/SKILL.md and references/typescript.md (the pattern to mirror).
4. tooling/skills/cli-builder/SKILL.md and references/typescript.md.
5. tooling/_shared/capability-contract/references/output-contract.md (the envelope and error
   vocabulary every lane keeps).
6. The MCP Python SDK's current release on PyPI and its documentation, and the Python argparse
   documentation, read this session. Cite each page and the date.

Do:
- references/python.md in each builder mirrors its TypeScript sibling section by section: the one
  response envelope, the closed error vocabulary, clamped paging, the gate on destructive capabilities,
  one smoke test per capability.
- MCP lane: the official `mcp` package and its FastMCP server API, stdio and Streamable HTTP. It applies
  only when the capabilities are in-process Python; a Python service with an HTTP API keeps the
  TypeScript sidecar (mcp-builder/SKILL.md:22-23).
- CLI lane: argparse with typed `type=` converters, packaged through `[project.scripts]` and run with
  `uv tool` (D6). Parse failures exit 2 before any work, as the other lanes do.
- Add the "frozen with be-java; removed with it" note to the Java rows (D5). Remove nothing.

Traps:
- Never write an SDK call from memory: confirm each against the version you read (tooling-engineer.md
  "The SDKs move").
- No new dependency for the CLI (D6).

Gate:
  python3 tools/plugin-surface-check.py
  python3 tools/skill-lint.py tooling | tail -1
  python3 tools/token-audit.py --violations-only | tail -2   (only the known be-java violation, D11)

Commit: `feat(tooling): Python lane for mcp-builder and cli-builder (019 T1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### A1 — ai-typescript loads, with its shared skill (general-purpose, docs)

````
Depends on: T1
Agent: general-purpose · Stack: docs

Task A1 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: create the ai-typescript plugin and
the shared agent-design skill.

Deliverable: .claude-plugin/marketplace.json registers ai-typescript (dependencies engineering and
tooling; skills ai-development/_shared/agent-design and ai-development/typescript/skills/{rules,
agent-runtime,unit-testing,conventions-review}; agent ai-development/typescript/agents/ai-typescript.md;
command ai-development/typescript/commands/ai-typescript.md), every one of those paths exists, and
python3 tools/plugin-surface-check.py prints OK.

Read, in this order:
1. CLAUDE.md, "Planning", "Test code rules", "Backend code rules" and "Repository map".
2. The plan: §6 (layout, what each skill owns, rule files, loaded by path, written from public
   documentation only), D2, D3, D4, D7, D10, task A1, and "Close-out — every task".
3. .skill-template/ (agent.md, generator.SKILL.md, reference.SKILL.md, reviewer.SKILL.md).
4. engineering/writing-for-agents/SKILL.md, the description rule R1 and the agent skeleton.
5. backend/python/skills/rules/SKILL.md, backend/python/agents/be-python.md and
   backend/python/commands/be-python.md: the shapes to copy.
6. The Anthropic TypeScript SDK, Claude Agent SDK (TypeScript) and Vercel AI SDK documentation, read
   this session. Cite each page and the date.

Do:
- _shared/agent-design/SKILL.md: the stack-neutral rules in §6's table.
- typescript/skills: rules (installs ai-typescript.md, ai-typescript-tests.md, ai-typescript-config.md to
  .claude/rules/ai-typescript/, same steps and [replace | keep | beside] argument as be-python's),
  agent-runtime, unit-testing (Vitest, scripted model, fake clock, no-spend guard, >= 80% branch floor),
  conventions-review.
- The agent's Load table names ai-development/claude-api/SKILL.md,
  observability/opentelemetry-node/SKILL.md and observability/structured-logging-node/SKILL.md by path;
  do not register them (D4).
- Manifest entry via a scratchpad script, as F1 did; dependencies ["engineering", "tooling"].
- One fence sentence each: MCP servers -> tooling:mcp-builder; real-model evals -> qa-dotnet's
  ai-feature-testing / ai-answer-quality-testing (D7); on-screen AI behaviour -> design:ai-experience.

Traps:
- No skill name may carry a lane suffix (-typescript, -node): the check bans it.
- Only rules and front doors omit disable-model-invocation; every other skill sets it true.
- No text from Anvil's code or docs: Anvil is PolyForm Noncommercial, this library is MIT (§6).
- If the budget runs out, the split point is: _shared/agent-design alone, then the TypeScript lane.

Gate:
  python3 tools/plugin-surface-check.py
  python3 tools/skill-lint.py ai-development | tail -1
  python3 tools/token-audit.py --violations-only | tail -2   (only the known be-java violation, D11)
  python3 -m pytest tools/test_skill_lint.py -q

Commit: `feat(ai-typescript): agent-design and the TypeScript AI lane (019 A1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### A2 — ai-python loads (general-purpose, docs)

````
Depends on: A1
Agent: general-purpose · Stack: docs

Task A2 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: create the ai-python plugin.

Deliverable: .claude-plugin/marketplace.json registers ai-python (dependencies engineering and
tooling; skills ai-development/_shared/agent-design and ai-development/python/skills/{rules,
agent-runtime,unit-testing,conventions-review}; agent ai-development/python/agents/ai-python.md;
command ai-development/python/commands/ai-python.md), every one of those paths exists, and
python3 tools/plugin-surface-check.py prints OK.

Read, in this order:
1. CLAUDE.md, "Test code rules" and "Version policy" (Python).
2. The plan: §6, D4, D7, O6, task A2 (and A1's As built note), and "Close-out — every task".
3. ai-development/_shared/agent-design/SKILL.md and ai-development/typescript/ as A1 left them: the
   shape to mirror.
4. backend/python/skills/rules/ (rule-file conventions for uv, ruff, mypy --strict, pydantic).
5. The Anthropic Python SDK and Claude Agent SDK (Python) documentation, read this session. Cite each
   page and the date.

Do:
- python/skills: rules (installs ai-python.md, ai-python-tests.md, ai-python-config.md to
  .claude/rules/ai-python/), agent-runtime, unit-testing (pytest, scripted model, no-spend guard,
  >= 80% branch floor), conventions-review.
- The agent loads ai-development/claude-api/SKILL.md by path and states that no Python observability
  skill exists yet (O6).
- MCP servers in Python go through tooling:mcp-builder's Python lane (T1 wrote it).
- Manifest entry via a scratchpad script; dependencies ["engineering", "tooling"].

Traps:
- No skill name may carry a lane suffix (-python): the check bans it.
- be-python stays the upload-worker lane; do not move or rename anything in backend/python/.

Gate:
  python3 tools/plugin-surface-check.py
  python3 tools/skill-lint.py ai-development | tail -1
  python3 tools/token-audit.py --violations-only | tail -2   (only the known be-java violation, D11)

Commit: `feat(ai-python): the Python AI lane (019 A2)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### M1 — The catalog, README, CONTRIBUTING, CLAUDE.md and the Frozen lanes section (general-purpose, docs)

````
Depends on: A2
Agent: general-purpose · Stack: docs

Task M1 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: make the library's own docs describe
the 019 lineup.

Deliverable: README.md, docs/skills-catalog.md, CONTRIBUTING.md and CLAUDE.md describe the plan's §2
lineup: 26 plugins; the six frozen ones in a README "Frozen lanes" section with the steps to move a
project off one; ai-typescript and ai-python in the install block, the dependency table and the rules
table.

Read, in this order:
1. CLAUDE.md, whole (you edit "Stack defaults", "Version policy" where it names a lane, "Frontend code
   rules (Blazor)" heading and "Repository map").
2. The plan: §2, §3, §6, and the As built notes of F1, R1, T1, A1 and A2; "Close-out — every task".
3. README.md: the install block, the dependency table, the rules table and the plugin list.
4. docs/skills-catalog.md: the sections for backend, frontend, qa, tooling and ai-development.
5. CONTRIBUTING.md.

Do:
- CLAUDE.md "Stack defaults" (:13-21): current stacks first; Java, Node, Rust backends and Blazor
  marked "frozen: only where a project already uses one"; add the AI lanes (TypeScript and Python).
  "Repository map" (:313-319): add the ai-development/ row with both plugins and mark the frozen
  plugins. The Blazor rules section stays, with "(frozen)" in its heading.
- README.md: the install block lists current plugins only; a new "Frozen lanes" section lists the six,
  what frozen means (plan §3) and how a project moves off one: disable it in .claude/settings.json,
  enable the replacement, run the replacement's rules skill, delete the old .claude/rules/<plugin>/
  folder. The dependency table gains `ai-*` -> engineering + tooling. The rules table gains
  /ai-typescript:rules and /ai-python:rules. The count becomes 26.
- docs/skills-catalog.md: entries for both AI plugins and their skills; a frozen note on the six.
- The first routing grep in the plan's §8 still prints README.md:127 and the docs/skills-catalog.md
  lines naming qa-*-java or qa-*-typescript peers for new work (R1 left them for M1). Apply §4's rule
  or a frozen note to each, so the grep prints nothing.

Traps:
- Do not list a frozen plugin in the install block.
- Keep every README claim checkable against the manifest (plugin names, dependencies, counts).

Gate:
  python3 tools/plugin-surface-check.py
  python3 tools/token-audit.py --violations-only | tail -2   (only the known be-java violation, D11)
  grep -nE 'be-java|be-node|be-rust|qa-java|qa-typescript|fe-blazor' README.md CLAUDE.md
    (every hit sits in a frozen-lane line or section)

Commit: `docs: README, catalog, CLAUDE.md for the 019 lineup and frozen lanes (019 M1)`.
Close out per the plan's "Close-out — every task" before you stop.
````

### G1 — The whole sweep, and filing the plan (general-purpose, docs)

````
Depends on: M1
Agent: general-purpose · Stack: docs

Task G1 of docs/plans/019-freeze-legacy-lanes-and-ai-lanes.md: run the plan's whole sweep, fix what
it finds, merge master, and file the plan.

Deliverable: every command in the plan's §8 passes on the merged tree, and the plan is filed in
docs/plans/implemented/.

Read, in this order:
1. CLAUDE.md, "Planning".
2. The plan: §4 (the rule), §8, every task's As built note (F1's skill-lint baseline), and
   "Close-out — every task".

Do:
- Run §8 once. Fix each failure at the narrowest file, rerun only what failed, then run §8 once more.
  A failure that moves between runs is fixed in its cause, never retried until green.
- Merge master into the plan's branch (close-out step 6). Where a plan merged since F1 routes new
  work to a frozen lane, apply §4's rule to it.
- Status, when filing: name as unverified that no session has loaded ai-typescript or ai-python and
  none has confirmed a frozen plugin still loads. The user restarts, types /ai-typescript and
  /ai-python, and opens one project per frozen lane.

Traps:
- No new restructuring here. A finding outside §8 goes into Status as a follow-up.
- Never edit a frozen plugin's folder to make a check pass; fix the kept file or record a D<n>.

Gate (this is the last runnable task, so it runs the whole set once more across the plan, in order):
  the commands in the plan's §8

Commit: `chore: 019 sweep green (019 G1)`.
Close out per the plan's "Close-out — every task" before you stop.
````
