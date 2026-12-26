# 006 — fe-react: gaps in code, decisions, performance and prompting (2026-12-26)

**Scope:** the `fe-react` plugin: agent, commands, rule files, 26 skills, `auth/auth0-react`, plus
`product/skills/experience-plan/references/rendering-strategy.md`, which it uses to choose how a route renders.
**Compared with:** the plugin's own rules, the current Next.js / React / library documentation, `engineering/writing-for-agents`,
and Anthropic's guidance on skills, subagents, prompting and memory (Sources).
**Method:** read-only, by reading. No sample was compiled or run, and no agent run was observed.
**Fix plan:** `docs/plans/implemented/021-fe-react-overhaul.md`. The last column names the task or decision that closes each finding.

**Result: 77 findings — 1 blocker, 50 major, 26 minor.**

`R/` stands for `frontend/react/skills/`. Line numbers are those of commit `08f641ae`.

**Not read:** the MUI, Mantine, Chakra and no-library references in `R/component-library/references/`, most of
`frontend/react/bundled/reference/rules/`. Searched only: `bundled/composition-patterns`, `bundled/view-transitions`. Part-read: `R/test-ids`.

**Corrected since the findings were first reported in chat:**
- **F4:** the current minimum versions are 16.5.2 and 15.5.31 (security release of 2026-12-15). The remote-code-execution bug needs
  Cache Components and a cached function returning several typed arrays; it does not affect every Next 16 app.
- **F9:** `/fe-react:rules` already offers to widen the globs for fetch, form and test files. It does nothing when nobody is there to
  answer, and never offers it for hooks, stores or `proxy.ts`.
- **F57:** every lint rule file in the library exceeds the limit, so this is a library-wide exception and drops to minor.

## Data issues

The guidance is out of date, or the plugin's configuration is wrong.

| # | Severity | Finding | Evidence | Closed by |
|---|---|---|---|---|
| F1 | major | Next 15 is treated as primary while setup installs 16. Still taught: one-argument `revalidateTag` (a type error in 16) and `middleware.ts` (now `proxy.ts`). No 15→16 upgrade path; Next 14 is called supported though upstream dropped it. | `R/project-setup/SKILL.md:26`, `R/data-fetching/SKILL.md:99`, `R/forms/SKILL.md:148`, `R/routing/SKILL.md:155` | N1, N2, R1 |
| F2 | major | Cache Components (`use cache`, `cacheLife`, `updateTag`) are never mentioned. Rendering modes rely on the `revalidate` and `dynamic` exports, which that mode does not support. | `rendering-strategy.md:74-75`, `R/project-setup/SKILL.md` (rendering table) | N1, N2 |
| F3 | major | The React Compiler is called "default in new Next 15 apps". It is opt-in. | `R/performance/SKILL.md:13`, `R/basics/SKILL.md:115` | N1, P1 |
| F4 | major | No minimum patched version and no check of security advisories. The audit checks end-of-life only. | `R/standards-audit/references/conformance-checklist.md:53` | N1, A1 |
| F5 | minor | Stale majors: `react-router-dom` (removed in v8), shadcn described on Radix only (new projects default to Base UI), MUI before v9, `<ViewTransition>` called experimental (stable since React 19.3), Node 26 LTS missing. | `R/project-setup/SKILL.md:43`, `R/component-library/SKILL.md:11,43`, `R/animation/SKILL.md:32,45,157` | N1, N2, C1, C2 |
| F6 | minor | Tailwind v4 taught in v3 terms: `tailwind.config`, `theme.screens`, no `@theme`. | `R/component-library/references/shadcn.md:14`, `R/responsive-design/SKILL.md:36` | C1 |
| F7 | minor | The Zod major is never detected; samples use `.string().email()`, `.flatten()` and `.merge()`, believed deprecated in Zod 4 (to be confirmed by the task). | `R/forms/SKILL.md:34,143,205` | N2 |
| F8 | minor | A Lighthouse PWA audit is an exit check. Lighthouse 12 removed it. | `R/installable-offline-app/SKILL.md:152` | C2 |
| F9 | major | Rule globs miss files the plugin itself prescribes: `features/*/data.ts`, `use*.ts` hooks, `.ts` stores, `*.schema.ts`, `proxy.ts`. | `R/rules/react.md:2-4`, `react-data.md:2-7`, `react-forms.md:2-4`; installer step 5 in `R/rules/SKILL.md` | R1 |
| F10 | minor | `frontend/_shared/product-analytics` is in no plugin; the observability skill the performance skill names is not bundled; `bundled/reference/SKILL.md:147` points at a missing `AGENTS.md`. | `.claude-plugin/marketplace.json`, `R/performance/SKILL.md` (Diagnostics) | A1, T1, D11 |

## Code issues

### Performance and lazy loading

| # | Severity | Finding | Evidence | Closed by |
|---|---|---|---|---|
| F11 | major | No performance rule file. One always-loaded line, which defines neither "long" nor "heavy". | `R/rules/react.md:43` | R1 |
| F12 | major | Lazy loading has no decision table (route, visibility, interaction, idle), nothing on what not to lazy-load, preloading on hover or focus, sized fallbacks, a chunk that fails, or importing a library on demand. | `R/performance/SKILL.md:119-130` | P1 |
| F13 | major | The `ssr: false` sample does not say it is an error in a Server Component. | `R/performance/SKILL.md:125` | P1 |
| F14 | major | The Vite lane has no route splitting, lazy route objects, vendor chunks, analyzer or preload. | `R/routing/SKILL.md` ("The Vite / React Router lane") | P1, N1 |
| F15 | major | No image guidance: `sizes`, priority of the largest image, formats, dimensions. Other skills hand it to `performance`, which has none. | `R/responsive-design/SKILL.md:104` | P1 |
| F16 | major | Performance loads in step 3, after the code is written, so splitting and fetch decisions are not made at design time. | `frontend/react/agents/fe-react.md:37` | A1 |
| F17 | major | Budgets cannot be enforced: INP has no lab measurement, Next 16 no longer prints First Load JS, there is no CI recipe, and nothing covers TTFB, TBT, images, fonts, CSS or third-party scripts. | `R/performance/SKILL.md:188-199` | P1 |
| F18 | major | Missing or barely covered: RSC payload size, prefetch cost, CDN and `Cache-Control`, translation catalog size, `content-visibility`, `<Activity>`, web workers, provider weight, store selector stability, query cache limits. | text search over the plugin | P1 |
| F19 | minor | Checklist section K has no check for route splitting, budgets, Web Vitals, prefetch, fonts, third-party scripts or RSC payload. | `conformance-checklist.md:239-254` | A1 |

### Samples that are buggy or break the plugin's own rules

| # | Severity | Finding | Evidence | Closed by |
|---|---|---|---|---|
| F20 | major | The "Right" example awaits the critical call, then the optional one: a waterfall that also blocks the page on the optional call. | `R/data-fetching/SKILL.md:145-147` | N2 |
| F21 | blocker | Server Action samples have no authentication or authorization; the first also skips input validation. No house rule requires either. | `R/data-fetching/SKILL.md:97`, `R/forms/SKILL.md:140` | N2, R1 |
| F22 | major | The Server Action form loses typed input on a validation error (React 19 resets uncontrolled fields), does not focus the first error, and `Object.fromEntries` drops multi-value fields. | `R/forms/SKILL.md:96-152` | N2 |
| F23 | major | The WebSocket reconnect timer is not cleared and `connect()` does not check `closed`, so a pending timer reopens a socket after unmount. No jitter, no resync of missed events. | `R/realtime/SKILL.md:133` | C2 |
| F24 | major | `ref.current` is written during render, and messages are parsed with no schema. | `R/realtime/SKILL.md:79,121` | C2 |
| F25 | minor | The SSE hook reports `closed` while reconnecting and promises a growing backoff `EventSource` does not guarantee. | `R/realtime/SKILL.md` (`useSSE`) | C2 |
| F26 | major | Grid handlers treat TanStack's value-or-updater argument as a value, so sorting, filtering and paging break. | `R/data-grid/references/feature-recipes.md:62-65` | C2 |
| F27 | major | A Server Component passes a function prop, written as invalid JSX. The page sample hard-codes a URL and never checks `res.ok`. | `R/component-writer/SKILL.md:246`, `:40` | C1 |
| F28 | major | Hand-rolled `Tabs` has no arrow keys, against "composite widgets come from Radix, React Aria or the library"; `Tabs.Trigger` cannot be used from a Server Component. | `R/component-writer/SKILL.md:165-217` | C1 |
| F29 | major | Fetch samples skip the required timeout and Zod parse; one drops `signal`. | `R/data-fetching/SKILL.md:47`, `R/state-management/SKILL.md:66`, `auth/auth0-react/SKILL.md:159` | N2, C2 |
| F30 | major | "Try again" calls only `reset()`, which does not refetch a failed server read. | `R/error-handling/SKILL.md:49`, `R/component-writer/SKILL.md` (`error.tsx`) | N2, C1 |
| F31 | major | `QueryClient` has no per-request server instance, hydration recipe or key factory. | `R/data-fetching/SKILL.md:89` | N2 |
| F32 | major | The Zustand sample is the module-level store its own caveat forbids on the App Router, persisted with no hydration guard; the Context hooks use `!` instead of throwing. | `R/state-management/SKILL.md:154,176,192` | N2 |
| F33 | major | States that scroll-driven animations and view transitions stop by themselves under reduced motion. They do not. | `R/animation/SKILL.md:65` | C1 |
| F34 | major | JSON-LD is injected without escaping `<`: XSS from stored data. | `R/seo/SKILL.md:110` | C2 |
| F35 | major | `amountMinor / 100` is wrong for currencies without two decimals (JPY, KWD). | `R/languages/SKILL.md:99` | C2 |
| F36 | major | The matcher also redirects `/api` calls instead of answering 401, and the return path is never validated (open redirect). | `R/routing/SKILL.md:155-176` | N1 |
| F37 | minor | `useOnline` sets state in an effect, which the plugin's own lint rule rejects; it should use `useSyncExternalStore`. | `R/installable-offline-app/SKILL.md:108` | C2 |

### Decisions with no guidance

| # | Severity | Finding | Evidence | Closed by |
|---|---|---|---|---|
| F38 | major | Frontend security: CSP and nonces, HTML sanitising, unsafe URL schemes, Server Action origins, security headers. | text search: no hits | N1, R1 |
| F39 | major | Logout does not clear the query cache, persisted state or service-worker caches; `defaultCache` may keep authenticated responses. | `R/installable-offline-app/SKILL.md:67` | N2, C2 |
| F40 | major | Routing, languages and Auth0 each supply their own middleware file; nothing says how to combine them. | the three skills | N1 |
| F41 | major | API types are hand-written and cast; generating them from OpenAPI is never considered. | `R/data-fetching/SKILL.md` | N2 |
| F42 | major | Nothing defines or enforces feature boundaries: cross-feature imports, cycles, unused code. | text search: no hits | N1, R1 |
| F43 | major | Telemetry is not built in: no `instrumentation.ts`, trace propagation or Web Vitals reporting. | text search: no hits | N1, T1 |
| F44 | minor | Lint gaps: `no-misused-promises`, exhaustive `switch`, the TanStack Query plugin, `no-img-element` as an error, import restrictions. | `R/rules/react-lint.md:17-42` | R1 |

### Agent and prompt design

| # | Severity | Finding | Evidence | Closed by |
|---|---|---|---|---|
| F57 | minor | `react-lint.md` is 10,270 characters against the 2,500 limit (R23). Every lint rule file in the library is over it. | `git ls-files '*rules/*lint*.md' \| xargs wc -c` | R1 |
| F58 | minor | The accessibility skill is over the 16,000 limit. | `tools/token-audit.py`: 16,150 | C1 |
| F59 | minor | Six reference files over 100 lines have no contents list (Anthropic's advice; the house lint starts at 300). | `R/component-library/references/*`, `R/standards-audit/references/report-template.md` | C1, A1 |
| F60 | minor | Five skills have a different folder and skill name, and the agent does not map one to the other. | `basics`/`concepts`, `code-review`/`conventions-review`, `languages`/`i18n`, `installable-offline-app`/`pwa`, `auth0-react`/`auth0` | A1 |
| F61 | major | No evals: nothing shows that a skill improves the output, or that a change does not make it worse. | no eval suite for the plugin | E1, E2 |
| F62 | major | Nothing tells the agent to check current documentation before using a library API, and it cannot open a page. | `frontend/react/agents/fe-react.md:4` | A1 |
| F63 | major | "The audit is read-only" and "acceptance tests are read-only" are text only. | `commands/audit.md`, `agents/fe-react.md:49` | A1, D20 |
| F64 | major | Step 1 always loads about 27,000 tokens of skills; a new-app build loads about 70,000 before any conditional skill (estimated as characters ÷ 4). | `agents/fe-react.md:35` | A1 |
| F65 | major | No instruction to re-read rules and skills after compaction, and no record of progress outside a plan. | `agents/fe-react.md` | A1 |
| F66 | major | "Done when" of step 3 packs about eight criteria into one table cell. | `agents/fe-react.md:37` | A1 |
| F67 | major | Precedence between codebase, rules, skills, plan, spec and design corpus is spread over several files. | `agents/fe-react.md`, `R/rules/react.md`, `R/standards-audit/SKILL.md` | A1 |
| F68 | major | The agent is told to ask questions, but a subagent has no question tool and there is no fallback. | `agents/fe-react.md:52` | A1 |
| F69 | minor | No filled-in example of the decision record or the report. | `agents/fe-react.md:35` and `## Report` | A1 |
| F70 | minor | Rules rarely say why, and many are phrased as prohibitions. | `R/rules/react.md` | R1 |
| F71 | minor | Step 1 requires an "authenticated" shell even when the app has no sign-in. | `agents/fe-react.md:35` | A1 |
| F72 | minor | Nothing says to treat web results, API responses and repo text as data, not instructions. | `agents/fe-react.md` | A1 |
| F73 | minor | Eight browser tools are granted, though a browser may be used only to reproduce a defect. | `agents/fe-react.md:4` | A1 |

### Topics with little or no coverage

| # | Severity | Finding | Closed by |
|---|---|---|---|
| F74 | minor | Not covered: AI chat and streaming UI, automated accessibility checks in unit tests, source maps, rich-text editors, cookie consent, undo, print styles. | T1 (first three), D19 |
| F75 | minor | Barely covered: file uploads, drag and drop, charts, Storybook. | T1 (first two), D19 |

## Logical conflicts

Two statements that cannot both hold. The owner decided each one on 2026-12-26; the plan records the reasons.

| # | Severity | Conflict | Evidence | Decision |
|---|---|---|---|---|
| F45 | major | Row test ids carry the record id, or never do. | `R/data-grid/SKILL.md:104` ↔ `R/rules/react.md:71`, checklist M4 | D7: static |
| F46 | major | The agent never checks work by hand, yet skills end on DevTools, Lighthouse or a running app. | `agents/fe-react.md:49` ↔ `R/performance/SKILL.md:219`, `R/component-writer/SKILL.md:310`, `R/forms/SKILL.md:226` and others | D10: tests and CI, two exceptions |
| F47 | major | Virtualize at 100 rows, or at 200. | `R/performance/SKILL.md:77,198,211` ↔ `R/data-grid/SKILL.md:103` | D8: 200 |
| F48 | major | Context values are always memoized, or never by hand when the Compiler is on. | `R/rules/react.md:40`, `react-lint.md:24` ↔ `react.md:13`, checklist K5 | D9: by Compiler state |
| F49 | major | The bundled rules use SWR and a module-level cache, which house rules forbid; the performance skill calls the bundled set the "primary source", the agent "referenced, never absorbed". | `R/performance/SKILL.md:11` ↔ `agents/fe-react.md:14` | D11: house wins |
| F50 | major | A token error triggers a login redirect, or that is the wrong default. | `auth/auth0-react/SKILL.md:224` ↔ the same file's "What happens next", checklist J18 | D12: recover first |
| F51 | minor | `await` in a client component is major, or a blocker. | `R/rules/react.md:24` ↔ `R/code-review/SKILL.md` sample, checklist B2 | D13: blocker |
| F52 | minor | The rule file wins, or the skill wins; the review may not add checks, yet is told to consult the bundled rules. | `R/standards-audit/SKILL.md:21` ↔ agent; `R/code-review/SKILL.md:18` ↔ `:36` | D14: rule file wins |
| F53 | minor | TanStack Table v8 `useReactTable`, or v9 `useTable`. | `shadcn.md:65` ↔ `R/data-grid` | D15: v9 |
| F54 | minor | Hooks in `src/hooks/`, or in feature folders. | `R/component-writer/SKILL.md:113` ↔ `R/project-setup` | D16: feature folders |
| F55 | minor | `getOrders` throws, or returns a failed status. | `R/data-fetching/SKILL.md:47` ↔ `R/component-testing/SKILL.md:219` | D17: throws |
| F56 | minor | JavaScript budget 130–170 KB per route, or 150 KB. | `R/performance/SKILL.md:197` ↔ `rendering-strategy.md:125` | D18: 150 KB |
| F76 | major | The agent reviews its own work, or a fresh reviewer does (Anthropic's advice). | `agents/fe-react.md:39` ↔ the owner's no-reviewer choice for Plan Queue | D5: self-review, stricter |
| F77 | major | 26 of 27 skills are hidden from the model, while the standard requires trigger phrases on them that no model reads. | `CONTRIBUTING.md:55` (R5) ↔ R3 | D6: stay hidden, sharpen the agent |

## Already good

Specific descriptions, a "Done when" on every step, skills loaded by condition, a fixed report format, clear boundaries with peer
agents, little shouted emphasis, and 0 findings from `tools/skill-lint.py`.

## Seen on the way — the owner's own projects

Lockfiles on 2026-12-26: agentic-shop and anvil resolve `next@16.4.5`, ERP `next@15.5.25`. The security release of 2026-12-15 raises the
minimum to 16.5.2 and 15.5.31. Outside this audit and its plan: those are changes in the projects.

## Sources

- Next.js: [December 2026 security release](https://nextjs.org/blog/december-2026-security-release) ·
  [support policy](https://nextjs.org/support-policy) · [upgrade to 16](https://nextjs.org/docs/app/guides/upgrading/version-16) ·
  [Cache Components migration](https://nextjs.org/docs/app/guides/migrating-to-cache-components) ·
  [lazy loading](https://nextjs.org/docs/app/guides/lazy-loading) · [16.2](https://nextjs.org/blog/next-16-2) ·
  [GHSA-673q-mjm6-r5xr](https://github.com/vercel/next.js/security/advisories/GHSA-673q-mjm6-r5xr)
- React: [19.3](https://react.dev/blog/2026/09/09/react-19-3) · [ViewTransition](https://react.dev/reference/react/ViewTransition) ·
  [form reset](https://github.com/facebook/react/issues/29034) · [GHSA-xqc2-xf4c-x3h3](https://github.com/advisories/GHSA-xqc2-xf4c-x3h3)
- Libraries: [React Router 8](https://remix.run/blog/react-router-v8) · [MUI 9](https://mui.com/blog/introducing-mui-v9/) ·
  [shadcn on Base UI](https://ui.shadcn.com/docs/changelog/2026-07-base-ui-default) ·
  [TanStack Table 9](https://tanstack.com/table/latest/docs/framework/react/guide/migrating) ·
  [Lighthouse 12](https://github.com/GoogleChrome/lighthouse/releases/tag/v12.0.0)
- Prompting: [skill authoring](https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices) ·
  [prompting](https://platform.claude.com/docs/en/build-with-claude/prompt-engineering/claude-prompting-best-practices) ·
  [subagents](https://code.claude.com/docs/en/sub-agents) · [skills](https://code.claude.com/docs/en/skills) ·
  [memory](https://code.claude.com/docs/en/memory) · [plugin evals](https://code.claude.com/docs/en/plugin-evals)

The release, support and advisory pages and the prompting pages were opened. The other library facts come from search summaries; the plan has each task open the page before it writes the fact down.
