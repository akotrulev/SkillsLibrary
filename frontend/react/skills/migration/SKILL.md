---
name: migration
description: Use when upgrading React or Next.js across a major (React 18 to 19, Next 14 to 15 to 16, Pages to App Router) via codemods. Triggers "upgrade us to Next 16". Not for a fresh project (project-setup).
disable-model-invocation: true
---

# React — Version Migration

Owns getting an **existing** codebase from one major to the next: what breaks, what the codemod handles, what it silently doesn't, and the order to do it in. **Next.js 16 is the only version the other skills target**, so an app on 14 or 15 comes here first.

**The seam with siblings.** Every other skill in this stack is *version-aware* — it applies the guidance keyed to what's already there. This skill is the only one that **changes** which version lane the project is in. Run it deliberately, as its own change, never bundled into a feature fix (per the agent's brownfield rule: a fix does not smuggle in a version upgrade).

**Order of operations:** React 18→19 → Next 14→15 → Next 15→16 → (each optional, each its own change) Pages→App Router, the React Compiler, Cache Components. The App Router needs React 19 from Next 15 on. One major per PR, shipped before the next starts: when something breaks after two, you won't know which caused it.

**Where to land.** 16 at **least 16.5.2 as of 2026-12-26**; a stop on 15 at least 15.5.31. Read the newest security post on [nextjs.org/blog](https://nextjs.org/blog) before you pin, and take what it names if that is newer. Next 14 gets no security fixes, and 15 gets its last on 2027-01-31.

## Before you start — the gate

1. **Clean tree, green build.** `tsc --noEmit` 0 errors, lint 0 warnings, tests green *before* you touch a version. You cannot attribute a new failure otherwise.
2. **Its own change, its own PR.** One major per PR. Work in the checkout you are given — never create a branch or worktree.
3. **Inventory the blast radius** — grep for the removed APIs below and count. That number is the real size of the job; the version bump itself is one line.
4. **Check the floor.** Next 16 needs Node 20.9 and TypeScript 5.1, but Node 20 is out of support, so move to Node 24 first, as its own change. Browsers: Chrome, Edge and Firefox 111, Safari 16.4.

## React 18 → 19

```bash
npx codemod@latest react/19/migration-recipe     # runs the official recipe
npm i react@19 react-dom@19 && npm i -D @types/react@19 @types/react-dom@19
```

**Removed — the codemod catches most, but grep to confirm:**

| Removed | Replacement | Grep |
|---|---|---|
| `propTypes` on function components | TypeScript props | `propTypes` |
| `defaultProps` on function components | ES default parameters | `defaultProps` |
| String refs (`ref="x"`) | Callback refs / `useRef` | `ref="` |
| `ReactDOM.render` / `hydrate` | `createRoot` / `hydrateRoot` | `ReactDOM.render`, `ReactDOM.hydrate` |
| `ReactDOM.findDOMNode` | A real ref | `findDOMNode` |
| `useFormState` | `useActionState` (from `react`) | `useFormState` |
| Legacy Context (`childContextTypes`) | `createContext` | `childContextTypes` |

**Changed, not removed — the ones that bite silently:**

- **`forwardRef` is no longer needed.** `ref` is a normal prop on function components. Existing `forwardRef` still works — don't churn the whole codebase; drop it as you touch files.
- **Ref callbacks may return a cleanup function.** A callback ref that used to *implicitly* return something (an arrow body like `ref={el => (map[id] = el)}`) is now interpreted as returning a cleanup. Give those arrows a block body: `ref={el => { map[id] = el; }}`.
- **`useReducer` / `useState` init typing tightened** — some previously-inferred generics now need annotating.
- **Errors are no longer re-thrown to `window.onerror` by default** — hook `onUncaughtError` / `onCaughtError` on `createRoot` if you report client errors ([`error-handling`](../error-handling/SKILL.md)).
- **Hydration mismatch messages changed shape.** Existing log-scraping or error-grouping rules will miss them.

**New capability you can now adopt** (incrementally — the upgrade doesn't require it): `use()`, Actions + `useActionState` + `useOptimistic` ([`forms`](../forms/SKILL.md)), `<title>`/`<meta>` hoisting ([`seo`](../seo/SKILL.md)), and the **React Compiler** for auto-memoization.

> **React Compiler is a separate decision, not part of the upgrade.** Turn it on only after React 19 has shipped and is stable in production, and only on a codebase that follows the Rules of React — it is a build-time optimizer, and a component that mutates props or reads refs during render will behave differently under it. Enable it, run the full suite, and check [`performance`](../performance/SKILL.md) before assuming a win.

## Next 14 → 15

```bash
npx @next/codemod@latest upgrade 15      # not `latest`: from 14 that skips a major
```

**Breaking change 1 — request APIs are async.** This is the one that touches the most files:

```tsx
// Next 14
export default function Page({ params, searchParams }: { params: { slug: string } }) {
  const theme = cookies().get('theme')?.value;
  return <X slug={params.slug} theme={theme} />;
}

// Next 15 — params, searchParams, cookies(), headers(), draftMode() all return Promises
export default async function Page({
  params,
  searchParams,
}: {
  params: Promise<{ slug: string }>;
  searchParams: Promise<{ q?: string }>;
}) {
  const { slug } = await params;
  const theme = (await cookies()).get('theme')?.value;
  return <X slug={slug} theme={theme} />;
}
```

15 still allows the synchronous form with a warning; **16 does not**, so finish this here. In a **Client Component**, unwrap with `use()` instead of `await`: `const { slug } = use(params);`. See [`routing`](../routing/SKILL.md) for the full segment/param model.

**Breaking change 2 — caching defaults flipped.** Next 14 cached aggressively by default; Next 15 does not. Nothing errors — your app just does more work than it used to, or shows fresher data than you designed for:

| | Next 14 default | Next 15 default |
|---|---|---|
| `fetch()` | cached (`force-cache`) | **not cached** (`no-store`) |
| `GET` Route Handlers | cached | **not cached** |
| Client Router Cache (page segments) | 30s reuse | **0 — refetched on nav** |

Re-opt in explicitly where you relied on it: `fetch(url, { cache: 'force-cache' })`, `export const dynamic = 'force-static'`, or `experimental.staleTimes` for the router cache. Audit this deliberately — a silent 3× jump in origin requests is the usual symptom of skipping it.

**Also changed:** `next/font` is built in (drop `@next/font`); the App Router requires **React 19** (the Pages Router still accepts 18).

## Next 15 → 16

```bash
npx @next/codemod@latest upgrade 16
npx @next/codemod@latest next-async-request-api .   # only if a synchronous `params` or `cookies()` is left
```

**The codemod does:** the `turbopack` config key, `next lint` → the ESLint CLI, the `middleware` file and function → `proxy`, the `unstable_` prefix of stable APIs, `experimental_ppr`. **It leaves these to you:**

| Changed in 16 | Do | Find it |
|---|---|---|
| `revalidateTag(tag)` is a type error | `updateTag(tag)` in a Server Action whose user must see the write; otherwise `revalidateTag(tag, 'max')`. A Route Handler can only call `revalidateTag` | `revalidateTag(` |
| `middleware.ts` → `proxy.ts` | runs on Node only, and a `runtime` in its `config` is an error: drop it. Code that needs the edge runtime stays in `middleware` for now. Compose locale, session and redirect in the one file ([`routing`](../routing/SKILL.md)) | `middleware`, `skipMiddleware` |
| Synchronous request APIs removed | `await` in dynamic call sites the codemod marked or missed, in `opengraph-image` / `icon` (`params`, `id`) and in `sitemap` (`id`) | `@next-codemod`, `UnsafeUnwrapped` |
| Turbopack is the default for `build` | a `webpack` config now **fails the build**, also one that a plugin adds: port it to `turbopack`, or run `next build --webpack` and record why. Sass imports drop the `~` | `webpack`, `~` in `.scss` |
| `next build` does not lint | CI needs its own lint step, or nothing lints | `next lint`, `eslint:` in the config |
| `eslint-plugin-react-hooks` 7 | `set-state-in-effect` and others are errors now: fix the code; a rule set to `warn` is a tracked exception | the lint output |
| Parallel slots need `default.tsx` | add one that returns `null` | folders named `@…` |
| `next/image` | `qualities` allows only 75; a local `src` with a query string needs `images.localPatterns`; cache time is 4 hours; `priority` is deprecated; `images.domains` → `remotePatterns` | `quality=`, `?` in `src`, `priority`, `domains:` |
| Removed | `serverRuntimeConfig` / `publicRuntimeConfig` (use env), AMP, `experimental.ppr` / `dynamicIO` / `useCache` | those names |
| Smooth scrolling | Next no longer turns it off during navigation; `data-scroll-behavior="smooth"` on `<html>` restores that | `scroll-behavior` |
| First Load JS is gone from the build output | a budget that read it needs another source ([`performance`](../performance/SKILL.md)) | CI scripts |

### Cache Components — afterwards, as its own change

The upgrade does not turn it on, and it is not a rename. With `cacheComponents: true` a route that still exports `dynamic`, `revalidate`, `fetchCache`, `dynamicParams` or `runtime` fails the build.

| Remove | Write |
|---|---|
| `revalidate = 3600` | `'use cache'` + `cacheLife('hours')` around the data or the page |
| `dynamic = 'force-static'` | `'use cache'` + `cacheLife('max')`; request APIs now return real values, so remove them |
| `dynamic = 'force-dynamic'`, `revalidate = 0` | nothing: uncached data runs per request, inside `<Suspense>` |
| `fetchCache`, `next: { revalidate, tags }` | `'use cache'` + `cacheLife` + `cacheTag` in the function that fetches |
| `dynamicParams` | nothing; `generateStaticParams` must return at least one path |
| `runtime` | nothing: Node only |

1. Set `cacheComponents` and `partialPrefetching` to `true`, and replace the exports with the table.
2. `npx @next/codemod@canary cache-components-instant-false ./src/app` lets every route block as before. A wrong path reports `0 ok` instead of failing: check the count.
3. Fix what still fails: `new Date()`, `Math.random()` and `crypto` while prerendering.
4. Remove `instant = false` route by route, moving request reads into `<Suspense>`.

`fetch` entries outlived a deploy; `'use cache'` entries live in one instance's memory until a cache handler is configured. [`basics`](../basics/SKILL.md) compares the two models.

## Pages Router → App Router

**Both routers run in the same app.** This is an incremental migration, not a rewrite — `app/` takes precedence for a matching path, everything else keeps falling through to `pages/`. Migrate route by route, lowest-traffic first, shipping each.

| Pages Router | App Router |
|---|---|
| `pages/about.tsx` | `app/about/page.tsx` |
| `pages/_app.tsx` + `pages/_document.tsx` | `app/layout.tsx` (one root layout with `<html>`/`<body>`) |
| `getServerSideProps` | `async` Server Component that awaits its data directly |
| `getStaticProps` + `getStaticPaths` | `generateStaticParams` + a cached `fetch` |
| `getInitialProps` | — (no equivalent; restructure) |
| `pages/api/x.ts` | `app/api/x/route.ts` exporting `GET`/`POST` |
| `next/router` (`useRouter().query`) | `next/navigation` (`useParams`, `useSearchParams`, `usePathname`) |
| `next/head` | the Metadata API ([`seo`](../seo/SKILL.md)) |

**The migration order that works:**

1. Add `app/layout.tsx` (root layout) — required before any `app/` route renders.
2. Move **leaf, low-traffic, static** routes first. Verify each in production.
3. Convert `getServerSideProps`/`getStaticProps` to direct `await` in the Server Component. The data logic usually survives unchanged; the *plumbing* around it disappears.
4. Move API routes to route handlers **last** — the Pages Router versions keep working, and nothing forces the move.
5. Delete `pages/` only when it is empty.

**The trap:** the reflex port is to paste `'use client'` at the top of every migrated page so the old hooks and event handlers keep working. That produces an App Router app with none of its benefits — one giant client bundle, no RSC. Port the page as a **Server Component**, then push `'use client'` down to the leaves that genuinely need interactivity ([`basics`](../basics/SKILL.md), [`performance`](../performance/SKILL.md)).

## Verification (every migration, non-negotiable)

Per [`engineering:verify`](../../../../engineering/verify-before-done/SKILL.md) — an upgrade you haven't run is not done.

1. `<pm> build` clean · `tsc --noEmit` 0 errors · lint 0 warnings, run as its own command
2. `<pm> test` green (Vitest) — plus the E2E suite of the `qa-ui-<stack>` peer (`qa-ui-dotnet` by default) if one exists; a major upgrade is exactly when E2E earns its cost
3. **Start the app once**: the home route and one route of each kind (static, per-request, a Route Handler) answer without an error in the log. This is the only start; no test covers an upgraded app starting.
4. **Compare the build's route table with the one from before the upgrade.** A route that went from `○` to `ƒ` lost its caching. For the 14→15 change of the `fetch` default, list every `fetch` with no cache option and state its choice: the table does not show it.
5. Report what changed, what the codemod did, what you fixed by hand, and what is **unverified**: hydration and client navigation, unless a journey test covers them.

## Anti-patterns

| Anti-pattern | Why it's wrong | Do instead |
|---|---|---|
| Two majors in one PR | A break can't be attributed | One major per PR, verified and shipped |
| Upgrade bundled into a feature/bugfix | Review becomes impossible; a revert takes the feature with it | Separate change, separate PR |
| Trusting the codemod's exit code | Codemods handle syntax, not semantics — the caching flip and async params in dynamic call sites are missed | Search for every row of the tables yourself |
| `'use client'` on every migrated page | App Router with none of its benefits | Server Component by default, client at the leaves |
| Big-bang `pages/` → `app/` rewrite | Both routers coexist; a rewrite is all risk, no need | Route by route, ship each |
| React Compiler or Cache Components in the same PR as the upgrade | Two variables, one experiment | Ship the upgrade, then each on its own |
| Leaving `params` un-awaited because "it still renders" | It's a Promise: 15 shims it, 16 gives you `undefined` | `await params` (or `use(params)` client-side) |
