---
name: project-setup
description: Use when standing up a new React app from zero (Next.js App Router or Vite SPA, rendering strategy, strict TS). Triggers "create a new React project". Not for an existing app (component-writer).
disable-model-invocation: true
---

# React — Project Scaffold

Stands up a **Next.js 16 App Router** app (primary) or a **Vite SPA** (fallback lane) from zero: the framework choice, the **rendering strategy decided per route**, the feature-folder layout and the `'use client'` boundary, one composed proxy, the security headers, server telemetry, and the quality gates every project ships with.

## Versions

A new app takes the first column. In an existing app, read `package.json` and the lockfile first and follow them.

| Package | New app | Also supported | Report it |
|---|---|---|---|
| Next.js | 16, at least 16.5.2 | none | 15 and older: [`migration`](../migration/SKILL.md) |
| React | 19.3, at least 19.3.1 | Vite only: 19.2 (at least 19.2.9) and 18 | |
| React Router (Vite) | 8, package `react-router` | 7, where `react-router-dom` stays valid; React 18 needs it | 6 |
| Node | 24 | 26 | 20 and older; React Router 8 needs 22.22 |
| TypeScript | the template's; `~6.0` on Vite | | 7, until typescript-eslint supports it |
| Zod | 4 | 3 | |

**Security floor: at least 16.5.2 as of 2026-12-26.** Read the newest security post on [nextjs.org/blog](https://nextjs.org/blog) before you pin a version, and take what it names if that is newer.

## Inputs needed

0. **Framework + versions** — Next.js App Router (default) or Vite SPA; the versions above
1. **Route shapes** — the routes/features and their data shape (content · API-consuming · live/push · offline) — this drives per-route rendering, not one global choice
2. **Backend** — is there an API to consume, a database the server touches directly, or both?
3. **Auth** — needed at scaffold time? (pairs with `auth/auth0-react`)
4. **Component library** — shadcn/ui + Tailwind (default) or another (pairs with [`component-library`](../component-library/SKILL.md))

## Create the app

### Next.js App Router (primary)

```bash
pnpm create next-app@latest my-app --ts --app --eslint --tailwind --react-compiler --cache-components --src-dir --import-alias "@/*" --use-pnpm --yes
# then, per house style: shadcn/ui init on Tailwind v4 (see component-library/styling)
```

| Prompt | Choice | Why |
|---|---|---|
| TypeScript | **yes** | strict mode is a house rule |
| App Router | **yes** | RSC is the primary target |
| `src/` directory | **yes** | keeps `app/` and code out of the repo root |
| Import alias | **`@/*`** | stable absolute imports |
| Tailwind | **yes** (default lib is shadcn/ui) | one styling authority, and shadcn requires it; **"no"** only if the chosen library is MUI/Mantine/Chakra — [`styling`](../styling/SKILL.md) |
| React Compiler | **yes** | off by default in Next; the house turns it on in a new app, so nothing is memoized by hand. Builds get a little slower |
| Cache Components | **yes**, recorded | on by default in a new app; the choice is below |

Turbopack is the default bundler for `dev` and `build`. Set `@types/node` to the Node major you run: the template pins an older one.

**Record the Cache Components choice** with the rendering decisions, because it changes how every route caches ([`basics`](../basics/SKILL.md) has the two models side by side). Keep it on, with `partialPrefetching: true`, unless one of these holds:

- **The security policy demands a nonce CSP.** No page then keeps a static shell, so only `'use cache'` on data is left of it.
- **Several instances run and nobody will operate a shared cache.** `'use cache'` keeps its entries in each instance's memory, and a tag is invalidated on one instance only, until `cacheHandlers` are configured.

### Vite SPA (fallback lane)

```bash
pnpm create vite@latest my-app --template react-ts
pnpm add react-router @tanstack/react-query
pnpm add -D typescript@~6.0 @rolldown/plugin-babel @babel/core babel-plugin-react-compiler
pnpm remove oxlint
```

```ts
// vite.config.ts
import babel from '@rolldown/plugin-babel';
import react, { reactCompilerPreset } from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

export default defineConfig({
  plugins: [react(), babel({ presets: [reactCompilerPreset()] })],
  resolve: { tsconfigPaths: true },
});
```

The template's `tsconfig.app.json` has no `strict` and no `paths`: add both. ESLint replaces oxlint, because the house rules are ESLint rules.

No server runtime, no RSC — every component is a client component, data comes from hooks against your API, routing is React Router's route objects ([`routing`](../routing/SKILL.md)). Choose this only when there is genuinely no server-render need (an internal tool behind auth, an embedded widget). Everything below that says "RSC" or "Server Component" collapses to "there's only the client" in this lane.

## Rendering strategy — per route, not per app

**Server Components are the default; client interactivity is opt-in per island.** The mode of each route comes from the plan's `rendering_plan` (the feature spec's `### Rendering plan`). With no plan, classify each route with the decision procedure in [`rendering-strategy.md`](../../../../product/skills/experience-plan/references/rendering-strategy.md): discoverability, audience, freshness, personalisation, interactivity and session length decide it, in that file's order. Then express the mode with Next's own mechanism:

| Mode | With `cacheComponents` | Without | Best for |
|---|---|---|---|
| **`ssg` (default)** | reads no request data; data in `'use cache'` with `cacheLife('max')`; `generateStaticParams` | static Server Component; `generateStaticParams` | content, marketing, docs |
| **`isr`** | `'use cache'` + `cacheLife('hours')` + `cacheTag(…)` | `export const revalidate = <s>`, or tags | catalogue, prices on a known cadence |
| **`ssr`** | request data read inside `<Suspense>`; the rest is a static shell | `cookies()` / `headers()` / `searchParams`, or `dynamic = 'force-dynamic'` | public per-request pages; signed-in pages that are not long-session tools |
| **`ssr-streaming`** | the same, one boundary per slow section | `<Suspense>` or `loading.tsx` | one or two slow or personalised sections |
| **`csr`** | a `'use client'` route in its own route group | the same | signed-in, long-session tools: editors, dashboards |
| **island** | a `'use client'` leaf in a server route | the same | one interactive widget |

Each `<Suspense>` boundary needs a fallback of the final size, and a redirect or a 404 is decided before the first byte.

**Don't make the whole route a Client Component** to get one interactive button: that drags the entire subtree into the bundle. Keep the route server, island the button (the boundary rule from [`basics`](../basics/SKILL.md)). **Set the hydration signal once:** a client component in the root layout (in a Vite SPA, the root component) sets `document.body.dataset.hydrated = 'true'` in an effect, and an island inside a streamed `<Suspense>` boundary sets `data-hydrated` on its own root. The journey tests wait on it. Record the per-route modes in the Step-1 decision record, like the Blazor render-mode map.

## Project layout — feature folders + the app router tree

`app/` is the **routing** tree. Your **code** lives in feature folders, imported by the thin route files:

```
src/
  proxy.ts                     # the one proxy: locale, session, redirect
  instrumentation.ts           # OpenTelemetry, server errors
  app/                         # routing only: thin files that import from features/
    layout.tsx                 # root layout (<html>, fonts, app-wide providers)
    orders/
      page.tsx                 # "/orders": a Server Component that fetches + composes
      loading.tsx  error.tsx
      [id]/page.tsx            # "/orders/:id"
    api/                       # route handlers, if this app owns endpoints
  features/
    orders/
      index.ts                 # what other features and app/ may import
      server.ts                # the same for `server-only` reads
      OrderTable.tsx  OrderRow.tsx
      useOrders.ts             # client data hook; it stays in its feature
      orders.actions.ts        # 'use server' Server Actions
      orders.schema.ts         # Zod schemas / types
  components/                  # shared atoms + generic molecules
    ui/                        # shadcn components: your code, edit freely
  hooks/                       # hooks with a second consumer, nothing else
  lib/                         # env, api client, security headers, return path
  theme/                       # CSS-variable tokens / library theme (see styling)
```

**A feature has two doors.** Another feature, or `app/`, imports `@/features/orders`, or `@/features/orders/server` for a `server-only` read. They are two files because a Client Component that imports an `index.ts` re-exporting a `server-only` module fails the build. Shared code (`components/`, `hooks/`, `lib/`) never imports a feature, and nothing imports in a cycle. The lint zones in [`references/eslint-config.md`](references/eslint-config.md) enforce this between features and shared code.

**Feature folders over type folders.** Group by capability, not by artifact type. A feature is deletable and reviewable as one unit. Keep `app/` files **thin** — routing, layout, and composition; the real logic lives in `features/`.

### Component layering — reuse levels inside feature folders

The reuse level decides where a file lives; it is not a second folder tree.

| Level | What it is | Reuse scope → where it lives | Server/Client |
|---|---|---|---|
| **Atom** | one indivisible control — `Button`, `CurrencyInput`, `Badge`, `Spinner` | app-wide → shared `components/` | agnostic; client only if it has an event handler |
| **Molecule** | a few atoms doing one small job — `SearchBox`, `LabeledField`, `Pagination` | app-wide if generic, else the feature folder | client if interactive |
| **Organism** | a domain-aware section — `OrderTable`, `CustomerCard` | feature folder (`features/orders/OrderTable.tsx`) | either; data via props or a client hook |
| **Template** | a layout arrangement with slots, no real data — `AppShell`, `TwoPaneLayout` | `components/` or `app/*/layout.tsx` | Server Component |
| **Page / route** | a routable `page.tsx` that fetches + composes organisms | `app/<segment>/page.tsx`, logic in `features/` | Server Component that decides where islands sit |

- **Cross-feature atoms/molecules → shared `components/`.** Feature-specific organisms + route composition → the feature folder / `app/`.
- **Promote on the second reuse, not the first.**
- **Atoms and molecules stay domain-free** — no data hooks, no domain types; that starts at the organism. This is what keeps them reusable across features. (The conceptual treatment lives in [`basics`](../basics/SKILL.md).)

## Quality gates (every project)

**Strict TypeScript** — `tsconfig.json` extends the Next base and turns on the full strict surface:

```jsonc
{
  "compilerOptions": {
    "strict": true,
    "noUncheckedIndexedAccess": true,
    "noImplicitOverride": true,
    "verbatimModuleSyntax": true,
    "paths": { "@/*": ["./src/*"] }
  }
}
```

- **ESLint (flat config)** — its own `lint` script and CI step, because `next build` no longer lints: `next/core-web-vitals` + `@typescript-eslint` (type-checked rules) + `eslint-plugin-react-hooks` (the exhaustive-deps + rules-of-hooks gate). **Prettier** for formatting (or Biome for both). Style drift fails CI, not review.
- **Lint rules** — write the ESLint config from the `## Enforced by the build` table in `react-lint.md`, after the framework preset: the plugins, the severities, the test-file block and the `ignores` for generated code. Read the project's copy in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them. The table is the list; [`references/eslint-config.md`](references/eslint-config.md) is the config that turns every row on, for Next.js and for Vite, with the rows that depend on the project.
- **Locked package manager** — commit the lockfile; pin the manager with `"packageManager": "pnpm@x.y.z"` in `package.json` (or Corepack). pnpm is the house default (strict, fast); npm/yarn are fine if the repo already uses them — match, don't convert.
- **Absolute imports** via the `@/*` alias — no `../../../` climbs.

## Security and telemetry (Next.js)

Both land in the first commit: adding them later means touching every route.

- **Before you write `next.config.ts` or `proxy.ts`, read [`references/security.md`](references/security.md)**: the two CSP forms and what each costs, the other headers, sanitising, links from data. **A nonce makes every page render per request**, so this choice comes before the rendering table.
- **`proxy.ts`** is one file, composed as [`routing`](../routing/SKILL.md) states.
- **Write `instrumentation.ts` from [`references/telemetry.md`](references/telemetry.md)** and list your API's URL in it, or the trace stops at this server.
- **Set `NEXT_DEPLOYMENT_ID` to the commit id in the CI build**, so a tab on an old build reloads instead of mixing versions.

## Config hygiene (env)

- **No hardcoded URLs or `localhost` fallbacks in components.** Base addresses come from env, read through a **typed, validated** config module (`src/lib/env.ts`, Zod-parsed, read first by `instrumentation.ts`) — a missing variable stops the start.
- **`NEXT_PUBLIC_` is a client-exposure boundary.** Only vars that are safe in the browser bundle get that prefix. **Secrets (API keys, DB URLs, tokens) are server-only** — no `NEXT_PUBLIC_`, never imported into a Client Component. A leaked secret is a scaffold-time bug.
- **`.env.local` is git-ignored** for local, non-secret overrides; real secrets live in the platform's secret store (global rule).
- External-system links (consoles, vendor dashboards) are config keys, not string literals.

## Rules

The standards this skill's output must meet are the fe-react rule files `react.md`, `react-data.md`, `react-server.md` and `react-lint.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

Beyond the rule files, this skill's own rules:

- **Rendering is per route** (`ssg` / `isr` / `ssr` / `ssr-streaming` / `csr` + islands), taken from the plan's `rendering_plan` or derived with `rendering-strategy.md`, and recorded; never one mode for the whole app, never one hardcoded inside a reusable component. A Vite SPA only when every route is `csr`.
- **`not-found.tsx` per app** and a typed, validated env.
- **Feature folders, not type folders**; `app/` files stay thin; no global `atoms/`/`molecules/`/`organisms/` tree, no domain types inside an atom.
- **No `../../../` imports** when the alias exists; no `localhost` fallbacks.

## Validation (exit gate)

- `build`, the type check and `lint` pass, run with the package manager `packageManager` names. `next build` does not lint.
- **Start the app once** with the `dev` script: the home route answers and the log has no error. This is the only start; no test covers a new app starting.
- **The build's route table shows the recorded modes**: `○` for `ssg` and `isr` (with its `Revalidate` value), `◐` for a static shell with streamed parts, `ƒ` for per-request. With a nonce CSP no page is `○`.
- `.next/server/app/<route>.html` holds the text of each `ssg` and `isr` route, and `.next/routes-manifest.json` lists every security header.
- The tests of `proxy.ts`, `safeReturnPath` and `safeHref` pass.
- Lockfile committed; every row of the `react-lint.md` table configured.
- **Report as unverified**: hydration (`data-hydrated`), CSP violations in the browser, and spans arriving in the backend. A journey test covers the first two.
