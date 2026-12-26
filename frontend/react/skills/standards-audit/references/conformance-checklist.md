# fe-react Conformance Checklist — the 19 sections

**Contents:**

- A — Build health, version lane & migration hygiene
- B — RSC & the 'use client' boundary  [App]
- C — Routing & navigation
- D — State ownership
- E — Data access & realtime transport
- F — Forms & validation
- G — Component library & styling authority
- H — Responsive & motion
- I — Accessibility
- J — Error resilience
- K — Performance
- L — SEO & discoverability  [App]
- M — Testability (data-testid)
- N — UI conventions
- O — Component & pure-logic tests
- P — Localization  (conditional)
- Q — PWA / offline  (conditional)
- R — Auth wiring  (conditional)
- S — Project structure, TS strictness, secrets & comments
- Section index — for the report's applicability matrix

The audit's spine. Section letters and check numbers are **permanent** — a finding is `<letter><n>` (`B3`, `M1`) and keeps that ID across every round, forever. Never renumber; append new checks at the end of a section with the next free number.

**How to read a row.** *Check* = the invariant. *Violation looks like* = what disqualifies it. *Find it with* = a mechanical lead (a grep hit is never a finding — read the code). *Sev* = the default severity, the rule file's tag where a rule file has the rule; adjust for real impact and say why.

**Recipes** use `rg` (ripgrep), which honours `.gitignore` — so `node_modules/`, `.next/`, `dist/`, and `coverage/` are skipped without flags. Without ripgrep, `grep -rn --include='*.tsx' --include='*.ts' --exclude-dir=node_modules --exclude-dir=.next` is equivalent. Set the source roots once:

```bash
SRC=$(ls -d app src pages 2>/dev/null | tr '\n' ' ')   # adjust to the repo layout
rg -n "<pattern>" $SRC                                  # the shape every recipe below uses
```

If the repo gitignores generated *source* you still need to read (a `src/generated/` client), add `--no-ignore` and exclude it explicitly — and say so in the report's coverage line.

**The version lane gates everything.** Before flagging, confirm the check applies to the detected React/Next major, render target, and Compiler state. Rows tagged **[19]**, **[App]**, **[Vite]**, **[Compiler-on]**, **[Compiler-off]** apply only in that lane. Next.js below 16 is itself finding A6; the other rows then read the code against the version it runs, so a `middleware` file or a one-argument `revalidateTag` on 15 is part of A6, not a finding of its own.

**Which source wins.** A rule file wins over a skill, and a skill over this checklist. Report a disagreement as such.

---

## A — Build health, version lane & migration hygiene
*Owning skills: [`project-setup`](../../project-setup/SKILL.md) · [`migration`](../../migration/SKILL.md) · [`basics`](../../basics/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| A1 | The project builds and type-checks clean | Red on arrival — build errors, `tsc --noEmit` errors, lint errors | Opt-in run only; otherwise inspect CI config + recent failures. Report as arrival state | major |
| A2 | One React major, coherently applied | React 19 installed but the codebase is written to 18 idioms throughout (or vice versa) | `package.json` vs `rg "forwardRef\|useActionState\|useOptimistic\|\buse\(" $SRC` | major |
| A3 | No stranded half-migration | Both `app/` and `pages/` carrying live routes with no migration plan; `next/navigation` and `next/router` both imported | `ls app pages src/app src/pages`; `rg "from 'next/router'" $SRC` | major |
| A4 | Version-appropriate APIs only | Up-level API on a down-level project (e.g. `useActionState` on React 18) — a real runtime break, not a style call | `rg "useActionState\|useOptimistic\|useFormStatus" $SRC` + the detected major | blocker |
| A5 | **[19]** `forwardRef` retired | `forwardRef(` in new code on React 19, where `ref` is a plain prop | `rg "forwardRef" $SRC` | minor |
| A6 | Versions supported and patched | Next.js below 16, or below the security floor: **16.5.2 as of 2026-12-26**, or what the newest security post on nextjs.org/blog names if that is newer. React 19.3 below 19.3.1 or 19.2 below 19.2.9; React 18 or older on Next.js, 17 or older anywhere; React Router 6; Node 20 or older in `engines` or CI | the installed versions in the lockfile, not the ranges in `package.json`; the CI workflow's Node version | major; blocker below the security floor |
| A7 | Lockfile matches one package manager | Two lockfiles committed | `ls *lock*` | minor |

---

## B — RSC & the `'use client'` boundary  **[App]**
*Owning skills: [`basics`](../../basics/SKILL.md) · [`component-writer`](../../component-writer/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| B1 | `'use client'` sits on the smallest interactive leaf | Directive at the top of `page.tsx`/`layout.tsx` (or a barrel/index) because one child is interactive — drags the subtree into the bundle | `rg -l "^'use client'" $SRC \| grep -E "(page\|layout)\.tsx$"` | major |
| B2 | No `await` in a Client Component's body | An `async` component, or an `await` in the component body, in a `'use client'` file. An `await` in an event handler, a `queryFn` or an effect's inner function is fine (an effect that fetches is E1) | B1's `-l` list, then `rg "async function [A-Z]\|const [A-Z]\w* = async" <file>` | blocker |
| B3 | No server-only import in a client module | DB client, server SDK, `fs`, private env read, or a secret-bearing util imported into a `'use client'` file | `rg -P "process\.env\.(?!NEXT_PUBLIC_\|NODE_ENV)" $SRC` cross-referenced with client files; check `server-only` package usage | blocker |
| B4 | Boundary props are serializable | A function, class instance, or Map/Set passed from a Server to a Client Component | Read the props at each client-boundary call site | major |
| B5 | Client Components compose server output via `children` | A `'use client'` file `import`ing a Server Component | Imports in client files resolving to non-client modules that do server work | major |
| B6 | No sequential-await waterfall | Independent `await`s serialized in one RSC, or a parent that awaits before it renders a child that reads: critical reads start together, an optional one streams in its own `<Suspense>` | `rg -A6 "await " $SRC` over the server files and read for consecutive awaits | major |
| B7 | Slow sections stream behind `<Suspense>` | A slow fetch blocking the whole route's TTFB, no `loading.tsx`, no boundary | `find $SRC -name 'loading.tsx'`; `rg "<Suspense" $SRC` | major |
| B8 | `'use client'` count is proportionate | Nearly every file client — the app is an SPA wearing App Router clothes | `rg -l "^'use client'" $SRC \| wc -l` vs total component count | major |

---

## C — Routing & navigation
*Owning skill: [`routing`](../../routing/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| C1 | In-app navigation is a real `<Link href>` | `onClick={() => router.push(...)}` on a `<div>`/`<button>` for ordinary navigation | `rg "router\.push" $SRC` | major |
| C2 | **[App]** Every parallel slot has a `default.tsx` | An `@slot` directory with no `default.tsx` — hard-navigation 404s | `find $SRC -type d -name '@*'` then check for `default.tsx` | major |
| C3 | **[App]** Every intercepting route ships its non-intercepted page | `(.)`/`(..)` route with no standalone page for direct URL entry | `find $SRC -type d -name '(.*)'` | major |
| C4 | Route topology is deliberate | Layout used where a template is needed (state persisting across sibling routes that should remount), or a flat route tree bypassing existing groups | `find $SRC -name 'layout.tsx' -o -name 'template.tsx'`; read the tree | minor |
| C5 | **[App]** One `proxy.ts`, narrow and matched | A leftover `middleware` file (minor); no `matcher`, so it runs on every asset request; auth enforced *only* there, with no check in the page, action or handler | `ls {,src/}{proxy,middleware}.ts 2>/dev/null` and read it | major |
| C6 | Route handlers validate input and set status honestly | `route.ts` returning 200 on failure, or parsing the body with no schema | `find $SRC -name 'route.ts'`; `rg "await req.json\(\)" $SRC` | major |
| C7 | Dynamic segments typed and guarded | `params.id` consumed with no existence check → a 500 instead of `notFound()` | `rg "params" $SRC` in dynamic segment folders | minor |
| C8 | **[Vite]** Router config centralized | Routes declared ad hoc across files instead of one route tree | read `main.tsx` / router setup | minor |
| C9 | **[App]** Every Server Action and Route Handler works in order | Any step missing or out of order: authenticate, parse with Zod, authorize this user for this record, write, invalidate, return a typed result. A handler that answers without a session check is a finding, except `/api/client-reports`, which has to accept an error on the sign-in page; a webhook checks its signature instead | `rg -l "'use server'" $SRC`; `find $SRC -name 'route.ts'`; read each export | blocker |
| C10 | **[App]** The proxy composes locale, then session, then redirect | Two files each exporting a proxy; `/api` answered with a redirect instead of a 401 in JSON; a Server Action without a session redirected, which loses the typed values, instead of being passed on to authenticate itself | read `proxy.ts` | major |
| C11 | A return path cannot leave the site | A `returnTo` followed unchecked, or checked by its first characters only: `/<tab>/evil.example` passes that. The path is parsed as a URL and its origin compared | `rg "returnTo\|callbackUrl\|redirect_to\|next=" $SRC` and follow each value to the redirect | blocker |

---

## D — State ownership
*Owning skill: [`state-management`](../../state-management/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| D1 | Server state lives in RSC fetch / TanStack Query — **not** a client store | Fetched API data copied into Zustand/Redux/`useState` and re-synced by hand | `rg "create\(\|createSlice\|useState" $SRC` around fetch call sites | major |
| D2 | No `useEffect` deriving state | `useState` + `useEffect` recomputing a value from props/state instead of computing in render | `rg -B2 -A6 "useEffect\(" $SRC \| rg "setState\|set[A-Z]"` | major |
| D3 | No set-state-from-props effect | `useEffect(() => setX(props.x), [props.x])` — use `key` or restructure ownership | same as D2 | major |
| D4 | **[Compiler-off]** Context value has stable identity | `<Ctx value={{ a, b }}>` or `<Ctx.Provider value={{ a, b }}>` allocated inline every render. With the Compiler on this is correct, and memoizing it by hand is K5 | `rg "value=\{\{" $SRC` | major |
| D5 | Read/write contexts split where write churn is high | One provider carrying everything → whole tree re-renders on any change | Read each provider's value shape and consumer count | major |
| D6 | State lifted only as far as needed | App-level store holding a dropdown's open flag; or shared state owned by one sibling and drilled sideways | Read store slices for ephemeral UI keys | major |
| D7 | URL-as-state for shareable view state | Filters/tabs/pagination in `useState` only — refresh and deep-link lose them | `rg "useSearchParams" $SRC` vs filter/tab components | major |
| D8 | No mutable module-level state on the server | `let cache = []` / `export const store = create(…)` at module scope in a module the server renders: requests share it. A Vite SPA's module store is correct | `rg "^(let\|var) \|^export const \w+ = create" $SRC` | blocker |

---

## E — Data access & realtime transport
*Owning skills: [`data-fetching`](../../data-fetching/SKILL.md) · [`realtime`](../../realtime/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| E1 | One data-fetching lane per surface, per the transport map | RSC fetch, TanStack Query, SWR, and raw `useEffect`+`fetch` all present with no rule about which is used when | `rg "useQuery\|useSWR\|useEffect.*fetch\|await fetch" $SRC` | major |
| E2 | HTTP goes through a typed client / server util | `fetch('http://…' + id)` string literals scattered through components, no error typing | `rg "fetch\(['\"\`]" $SRC` | minor |
| E3 | Server errors are mapped to UI, not swallowed | `catch {}`, `void fetchX()`, or a raw response body rendered | `rg "catch\s*\{\s*\}\|catch\s*\(\w+\)\s*\{\s*\}" $SRC` | major |
| E4 | ProblemDetails / 422 mapped to fields or a real message | Validation failures shown as "Something went wrong" or a JSON blob | Read each mutation's error path | major |
| E5 | No double-fetch across prerender → interactive | The same data fetched in an RSC and re-fetched by a client hook on mount | Compare RSC fetches with client hooks on the same route | major |
| E6 | Mutations invalidate their reads | Data changes but the list doesn't; `updateTag(tag)` missing where the user must see their own write; `revalidateTag` with one argument | `rg "revalidatePath\|revalidateTag\|updateTag\|invalidateQueries" $SRC` vs mutation count | major |
| E7 | Retries only on idempotent requests | Blind retry wrapping a POST/mutation | `rg "retry" $SRC` | major |
| E8 | **[realtime]** Subscriptions clean up | `new WebSocket` / `new EventSource` / `subscribe(` in an effect with no teardown | `rg -A10 "new WebSocket\|new EventSource\|\.subscribe\(" $SRC` | major |
| E9 | **[realtime]** Connection status is visible; snapshot→live handoff is defined | Live region silently stops updating on disconnect; no reconnect path; duplicate or missed events at handoff | Read the realtime hook | major |
| E10 | Responses cannot land out of order | An effect fetch calling `setState` with no `ignore` flag / abort in cleanup, or a query key missing a parameter the request uses (`['orders']` for a search-driven fetch) — a stale answer silently overwrites a newer one | `rg -A8 "useEffect\(" $SRC \| rg "fetch\|\.then\("` and read for a cleanup; read every `queryKey` against its `queryFn` args | major |
| E11 | Optional calls can't fail the page | `Promise.all` spanning a critical read and an enrichment read — one dead nice-to-have service 500s the whole page | `rg "Promise\.all" $SRC` and classify each member; `rg "Promise.allSettled" $SRC` | major |
| E12 | Dependent queries are gated and resolve to a state | A child query firing with an `undefined` parent id, or left rendering a skeleton forever because the parent failed (no `enabled`, no unavailable state) | `rg "enabled:" $SRC` vs queries consuming another query's `data` | major |
| E13 | **[App]** Failable reads are scoped below the segment | Every read throwing straight to the segment's `error.tsx`, so one failed fetch replaces the route incl. its search/filters; or a data function returning `null` or `[]` on failure instead of throwing its typed error | Read RSC pages: is the failable read in its own `<Suspense>` and boundary (`catchError` from `next/error`)? | major |
| E14 | **[App]** Server Actions return typed errors for expected failures | Action `throw`ing on a validation/business failure — reaches the client as a generic error with no field mapping and no correlation id | `rg -A15 "'use server'" $SRC \| rg "throw"` | major |
| E15 | **[App]** Every read states its caching | A `fetch` or DB read with no stated choice: `'use cache'` with `cacheLife` / `cacheTag` under `cacheComponents`, else `revalidate`, `tags` or `no-store`. `'use cache'` around data that depends on the user is a blocker | `rg "use cache\|cacheLife\|cacheTag\|no-store\|revalidate" $SRC` vs the server reads | major |
| E16 | **[App]** The server makes a `QueryClient` per request | `const queryClient = new QueryClient()` at module scope in a file the server renders: one user's data reaches another | `rg "new QueryClient\(" $SRC` | blocker |
| E17 | Response types have one source, checked at the boundary | Hand-written response interfaces beside an OpenAPI document, or a response cast with `as` and never parsed. With an OpenAPI document the types are generated and still parsed; without one, the Zod schema is the type's source | `rg "\.json\(\)\) as \|<\w+>\(await" $SRC`; look for a generated types file | major |

---

## F — Forms & validation
*Owning skill: [`forms`](../../forms/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| F1 | Forms use React Hook Form + Zod (or a Server Action + `useActionState` **[19][App]**) | Hand-rolled `useState` per field with ad-hoc validation | `rg "<form" $SRC` vs `rg "useForm\|zodResolver" $SRC` | major |
| F2 | One schema validates client **and** server | Client-only validation; the Server Action / route handler trusts the payload | Compare the form schema with the handler's parsing | blocker |
| F3 | Field errors are associated with fields | Errors only in a summary; no `aria-invalid` / `aria-describedby` tie-in | `rg "aria-invalid" $SRC` vs input count | major |
| F4 | Server errors map back to fields (`setError`) | 422 swallowed or shown as a raw blob | `rg "setError" $SRC` vs mutation forms | major |
| F5 | Submit is disabled/pending in flight | Double-submit possible; no pending affordance | Read each submit button | major |
| F6 | Controlled/uncontrolled is explicit | `value` without `onChange`; both `value` and `defaultValue` | `rg "value=\{" $SRC` on inputs | major |
| F7 | **[App]** A failed Server Action keeps the user's input | The action returns errors without the submitted values, or the inputs bind no `defaultValue` to them (a `<select>` also needs `key`); multi-value fields read with `formData.get`; focus not moved to the first invalid field | read each `useActionState` form beside its action; `rg "formData\.get" $SRC` | major |

---

## G — Component library & styling authority
*Owning skills: [`component-library`](../../component-library/SKILL.md) · [`styling`](../../styling/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| G1 | **One** styling authority app-wide | Tailwind layered on MUI/Mantine/Chakra; `sx` + Tailwind + CSS Modules fighting on the same elements | `package.json` for `tailwindcss` + a CSS-in-JS library; `rg "className=\"[a-z-]+ (flex\|grid\|p-\d)" $SRC` | minor |
| G2 | One component library, not three | Two libraries installed and both rendering controls | `package.json` for `@mui/*`, `@mantine/*`, `@chakra-ui/*`, `radix-ui` | major |
| G3 | `globals.css` holds only tokens + reset | Component styles dumped in the global stylesheet | `wc -l` + read `globals.css` / `index.css` | minor |
| G4 | Design tokens as CSS custom properties; no literals in modules | Hardcoded hex/px colors in `*.module.css` or `sx` | `rg "#[0-9a-fA-F]{3,8}\b" --glob '*.module.css' --glob '*.tsx' $SRC` | minor |
| G5 | Functional tokens named by purpose | `--color-red` used for danger; brand and functional tokens conflated | Read the token file | minor |
| G6 | One color system — library theme and custom tokens bridged | Two diverging palettes (theme says one thing, CSS vars another) | Compare the theme file with the token file | minor |
| G7 | Dark mode is an authored second palette | `filter: invert()`, negated hex, or contrast never re-checked | `rg "invert\(" $SRC`; read the dark palette | major |
| G8 | No descendant selectors reaching into a child's internals | `.parent .childInternal {}` in a module instead of a `className` prop | `rg "^\.\w+ \." --glob '*.module.css' $SRC` | minor |
| G9 | Fonts via `next/font` (App) — no raw `<link>` Google Fonts | `<link href="fonts.googleapis…">` | `rg "fonts.googleapis" .` | minor |
| G10 | One primitive library under the components | Base UI beside Radix (`asChild` and `render` in one codebase) with no migration under way | `package.json` for `@base-ui/react` with `radix-ui` or `@radix-ui/*` | major |
| G11 | The Tailwind 4 theme lives in `@theme` | A `tailwind.config.*` in an app that started on Tailwind 4, or tokens in both places | `ls tailwind.config.*`; `rg "@theme" --glob '*.css' $SRC` | minor |

---

## H — Responsive & motion
*Owning skills: [`responsive-design`](../../responsive-design/SKILL.md) · [`animation`](../../animation/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| H1 | One breakpoint set app-wide (`@theme` or the library's, plus a TS mirror) | Magic width numbers scattered across modules; a second breakpoint system beside the library's | `rg "@media[^{]*\d+px" $SRC \| sort -u` — more than the documented set is the finding | minor |
| H2 | Mobile-first `min-width` only | `max-width` cascades bolted onto a mobile-first codebase; `min-`+`max-` on one boundary | `rg "max-width:\s*\d+px" $SRC` | minor |
| H3 | Intrinsic CSS before breakpoints | Breakpoint soup where `auto-fit`/`minmax`/flex-wrap would do | Read the heaviest media-query modules | minor |
| H4 | **[SSR]** `useMediaQuery` guarded against hydration mismatch | JS breakpoint hook driving layout on a server-rendered surface with no mount guard / `ssrMatchMedia` | `rg "useMediaQuery\|matchMedia" $SRC` | major |
| H5 | No horizontal overflow; no fixed-dimension content regions | Fixed `width: 1200px` on a content region; images with no `max-width` | `rg "width:\s*\d{3,}px" $SRC` | minor |
| H6 | Visual reorder never breaks focus order | CSS `order`/`grid-area` reshuffling while DOM order stays wrong | `rg "order:\s*-?\d\|grid-area" $SRC` | major |
| H7 | Every animation carries its own reduced-motion guard | Nothing stops by itself under reduced motion: not a scroll-driven animation, not a view transition, not `<ViewTransition>`, not `motion`. A finding is a transition, keyframe or `animation-timeline` outside `@media (prefers-reduced-motion: no-preference)`; `<ViewTransition>` without the `reduce` block for `::view-transition-*`; `@view-transition` outside `no-preference`; `motion` without `<MotionConfig reducedMotion="user">`; script that scrolls or moves without reading `matchMedia` | `rg "prefers-reduced-motion\|reducedMotion" $SRC` vs `rg "transition:\|animation:\|animation-timeline\|ViewTransition\|view-transition\|motion/react\|scrollIntoView" $SRC`, against the guard table in `animation` | major |
| H8 | Motion is CSS-first; JS animation is justified | A JS animation library pulled in for hover/fade effects CSS handles | `package.json` + usage sites | minor |

---

## I — Accessibility
*Owning skill: [`accessibility`](../../accessibility/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| I1 | Interactive elements are real `<button>`/`<a>`/`<input>` | `<div onClick>` / `<span onClick>` — loses keyboard + SR | `rg "<(div\|span\|li)[^>]*onClick" $SRC` | major |
| I2 | Semantic HTML before ARIA | `role="button"` on a div; ARIA compensating for a wrong element | `rg "role=\"" $SRC` | major |
| I3 | Every form field has a label | `<input>` with no `<label htmlFor>` / `aria-label` | `rg "<input" $SRC` cross-checked with labels | major |
| I4 | Composite widgets come from the component library | Tabs, menu, dialog or combobox built by hand, instead of the library's component or its base (Base UI or Radix under shadcn/ui, React Aria where the project has it) | `rg "role=\"(tab\|menu\|dialog\|listbox\|combobox)" $SRC` | major |
| I5 | Focus managed on dialogs and client route changes | Modal opens without moving focus; route change strands focus (no `<main>` focus/announce) | `rg "autoFocus\|focus\(\)\|useRef<HTML" $SRC` around dialogs/route changes | major |
| I6 | Color is not the only state signifier | Errors/status shown only by color | Read status/badge/error components | major |
| I7 | Images have meaningful `alt` (or `alt=""` when decorative) | `<img>` with no `alt`; raw `<img>` instead of `next/image` **[App]** | `rg "<img" $SRC` | major |
| I8 | Landmarks and heading order | No `<main>`; heading levels skipping (h1 → h3) | `rg "<main\|<h[1-6]" $SRC` | minor |
| I9 | Icon-only controls have accessible names | `<IconButton>` / `<button><Icon/></button>` with no `aria-label` | `rg "IconButton\|<button[^>]*>\s*<" $SRC` | major |

---

## J — Error resilience
*Owning skill: [`error-handling`](../../error-handling/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| J1 | Every data region has explicit loading / loaded / **failed** states | Failure collapses into a blank section indistinguishable from "no data" | Read every fetch consumer; `rg "isLoading\|isPending" $SRC` vs `rg "isError\|error" $SRC` — the gap is the finding | major |
| J2 | **[App]** An error boundary wraps failable features | No `error.tsx` anywhere under `app/`; one data error crashes the whole page | `find $SRC -name 'error.tsx' -o -name 'global-error.tsx'` | major |
| J3 | **[Vite]** `react-error-boundary` (or equivalent) around failable trees | No boundary at all — a render throw blanks the app | `rg "ErrorBoundary" $SRC` | major |
| J4 | Never leak `error.message` / response bodies to users | Raw exception text rendered | `rg "\{error\.message\}\|\{err\.message\}" $SRC` | major |
| J5 | No swallowed rejections | `try {…} catch { }`, unhandled `void promise` | `rg "catch\s*\{\s*\}" $SRC` | major |
| J6 | Empty state is distinct from failed state | One "No results" covering both | Read list components | major |
| J7 | Recovery path exists | Failure state with no retry / no navigation out | Read the failed branches | minor |
| J8 | Failure is scoped to the data-dependent subtree | An early `if (isError) return <Error/>` in a container that also renders the search bar / filters / toolbar — one failed call unmounts the whole page section and the user's typed filter state | `rg -n "if \(\w*\.?(isError\|error)\)\s*return" $SRC`, then read each hit: does the same component render chrome below the return? | major |
| J9 | Every surfaced failure raises a **persistent** notification | Error toast with an auto-dismiss timeout, no close button, not top-right, or no notification at all beside the inline state | `rg "autoClose\|duration\|persist\|autoHideDuration" $SRC` around the toast/snackbar calls; `rg "enqueueSnackbar\|toast\.\|notifications\.show\|toaster\." $SRC` | major |
| J10 | One root-mounted notification provider; one raise-point per failure path | Per-feature toast portals; the same failure notified at the call site *and* in a global `QueryCache.onError` (double-fire) | `rg "SnackbarProvider\|<Toaster\|<Notifications" $SRC` (expect one) + read the query/mutation error handlers | minor |
| J11 | An unreadable/drifted response fails, not empties | `safeParse` / `catch` falling through to `[]` or `null`, so a contract break renders as "no records" | `rg "safeParse\|\?\? \[\]\|catch.*=> \[\]" $SRC` | major |
| J12 | Every request carries a timeout budget | No `AbortSignal.timeout` anywhere — any hung call spins forever (browser default ~300s); or a `setTimeout`+`controller.abort()` race hand-rolled where the static fits | `rg "AbortSignal\.timeout\|AbortSignal\.any" $SRC` (absence across the data layer is the finding); `rg "setTimeout.*abort\(\)" $SRC` | major |
| J13 | Timeout budget composes with, not replaces, the cancel signal | `signal: AbortSignal.timeout(ms)` inside a `queryFn` that was handed a `signal` — unmount no longer cancels | Read each `queryFn` that destructures `signal` | major |
| J14 | `AbortError` is not treated as a failure | A user-cancelled/unmounted request rendering a failed state or raising a notification | Read the error categorization helper (`problemError`/`toAppError`) for the `name === 'AbortError'` branch | major |
| J15 | A failed **refetch** keeps the data on screen | `if (isError) return <Error/>` with no `data !== undefined` check — a blipped poll or focus-refetch replaces a working table with an error panel; no stale marker / "as of" time | `rg -n "isError" $SRC` and read each: does it guard on existing data? | major |
| J16 | No skeleton flash on page/filter change | Paginated or filtered lists dropping to `isPending` between keys — no `placeholderData: keepPreviousData` | `rg "keepPreviousData\|placeholderData" $SRC` vs the paginated query count | minor |
| J17 | Actions unsafe on stale data are blocked while stale | Price/balance/availability rendered stale with the write action still working | Read the stale-state branches of value-bearing regions; N9 says how an action is blocked | major |
| J18 | A mid-session 401 recovers before it redirects | Any order but this one: one silent refresh, one replay, then sign-in in place over the page, and a redirect only when that is impossible. `loginWithRedirect()` / `router.push('/login')` called directly from the 401 path unmounts the app and loses unsaved work | `rg "loginWithRedirect\|/login\|/sign-in" $SRC` and read every 401 handler / response interceptor | blocker |
| J19 | Refresh is single-flight | Every failing request refreshing on its own — a rotation stampede that revokes the token family under reuse detection | Read the interceptor: is there one shared in-flight refresh promise the others await? | major |
| J20 | The replay is bounded | A replayed request that can re-enter the refresh path — infinite refresh→401 loop against the IdP | Look for a retry flag/marker on the replayed request | major |
| J21 | 401 and 403 handled differently | A permission denial triggering a refresh or a logout, or rendering as "session expired" | `rg "401\|403\|status ===" $SRC` in the error mapping | major |
| J22 | Only the app's own API can end the session | A third-party host's 401 running the ladder / logging the user out | Read the interceptor's host check | minor |
| J23 | A `fetch` caller gets a 401, not a redirect | `proxy.ts` or a route handler 302-ing `/api` to the IdP — arrives as an opaque/CORS failure or a sign-in page with a 200; a Server Action redirected instead of returning its typed "sign in" result | read `proxy.ts`; `rg "redirect\(" $SRC` in route handlers + actions | major |
| J24 | Deploy version skew is handled | Lazy routes / `next/dynamic` / `React.lazy` in use with no `ChunkLoadError` recovery and no `deploymentId` — every deploy breaks tabs that were already open | `rg "next/dynamic\|React\.lazy\|import\(" $SRC` vs `rg "ChunkLoadError\|Failed to fetch dynamically" $SRC`; check `next.config` for `deploymentId` | major |
| J25 | The skew reload is guarded and once-only | `location.reload()` in a chunk-error path with no `sessionStorage`/flag guard — an infinite reload loop when the new build is genuinely broken | `rg -B3 -A3 "location\.reload" $SRC` | blocker |
| J26 | One "new version available" affordance | A PWA waiting-worker prompt **and** a separate skew prompt, or a forced reload over unsaved work | `rg "new version\|SKIP_WAITING\|useRegisterSW" $SRC` | minor |
| J27 | Submit controls disable while pending | `onClick`/`onSubmit` handler with no `isPending`/`isSubmitting` disable — a second click duplicates the write (a duplicate charge on a payment) | `rg "onSubmit\|mutate\(" $SRC` and read for a `disabled=` tied to pending state | major |
| J28 | Retryable writes carry an idempotency key | A retried POST with no `Idempotency-Key` header (or equivalent) — a timed-out create becomes two records | `rg -i "idempotency" $SRC` vs mutations configured with `retry` | major |
| J29 | Optimistic rollback is announced | `onError` rolling back the cache with no notification — the user saw it work and walks away believing it saved | `rg -A10 "onMutate\|setQueryData" $SRC` → read each `onError` | major |
| J30 | 409/412 conflicts are handed back, not retried | A conflict auto-retried or silently overwriting — the other person's edit is erased | `rg "409\|412\|If-Match\|ETag" $SRC` | major |
| J31 | Bulk writes report per item | A blanket success toast over a partial failure, or a blanket failure hiding what succeeded | Read bulk/batch mutation handlers | major |
| J32 | `Retry-After` honoured; retries bounded | 429/503 retried on the client's own schedule, or auto-retry continuing indefinitely through an outage with no manual-only fallback | `rg -i "retry-after" $SRC`; read the `retry` predicates for an attempt cap | major |
| J33 | Notification volume is capped and rolled up | One toast per failing region per attempt — an outage buries the UI (and its own close buttons) | Read the notification provider for a stack cap / grouping | minor |
| J34 | Third-party failures are contained and correctly silent-or-loud | A widget/embed crash reaching the route boundary; an analytics failure toasted at the user; a flag provider gating first paint or with no default values | `rg "next/script\|<Script\|<iframe\|useFlag\|LaunchDarkly\|OpenFeature" $SRC` and read each for a boundary/timeout/default | major |
| J35 | Storage access is guarded and degrades | Bare `localStorage.getItem/setItem` or `JSON.parse` of storage with no `try/catch` — throws on quota / private mode / blocked context and breaks the render | `rg "localStorage\.\|sessionStorage\.\|indexedDB" $SRC` | major |
| J36 | Sessions are synced across tabs | Sign-out in one tab leaving a sibling rendering as signed-in; no `BroadcastChannel`/`storage` listener on auth transitions | `rg "BroadcastChannel\|addEventListener\('storage'" $SRC` | minor |
| J37 | A missing record reads as "gone", not "broken" | 404 on a detail route rendered as a generic failure with a retry that can never work; deleted row still in the list after the delete | `rg "notFound\(\)\|404" $SRC`; read delete mutations for invalidation | minor |
| J38 | Stale-tab restore revalidates | `refetchOnWindowFocus: false` / `refetchOnReconnect: false` set globally to quiet refetches — a restored tab shows hours-old data as current | `rg "refetchOnWindowFocus\|refetchOnReconnect" $SRC` | major |
| J39 | Client errors reach the server with the release id | No reporter for boundaries, the window's `error` and `unhandledrejection` events (a repaired hydration mismatch arrives there); a report without a release id; personal data in the path or message | `rg "sendBeacon\|unhandledrejection\|instrumentation-client\|captureException" $SRC` | minor |

---

## K — Performance
*Owning skill: [`performance`](../../performance/SKILL.md), which defines "heavy" (30 KB gzipped, or an editor, chart, map, PDF viewer or spreadsheet library) and the budgets. A project that recorded its own numbers is held to those.*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| K1 | Keys are stable domain ids | `key={index}` on a reorderable/filterable list — state and focus corruption | `rg "key=\{(i\|idx\|index)\}" $SRC` | major |
| K2 | No components defined inside components | A child component declared in a parent's body — remounts every render | `rg -B2 "const [A-Z]\w+ = \(" $SRC` inside component bodies | major |
| K3 | Derived data computed in render, not stored | A second `useState` mirroring a filtered/sorted list | see D2 | major |
| K4 | More than 200 rendered rows are virtualized | A list or table that renders over 200 rows, **counted after paging**, with no virtualizer; an unbounded `.map` over a server list with no paging | `rg "\.map\(" $SRC` on unbounded collections; page-size options; `rg "react-virtual\|react-window\|virtuoso" package.json` | major |
| K5 | **[Compiler-on]** Nothing is memoized by hand | `useMemo`/`useCallback`/`React.memo`, a memoized Context value included, where the Compiler already memoizes | `rg "useMemo\|useCallback\|React.memo" $SRC` + compiler flag | major |
| K6 | **[Compiler-off]** Memoization is justified | Memo hooks with no memoized consumer — pure cost; or a hot path with none | same grep, read the consumers | major |
| K7 | A heavy piece loads when it is needed | A heavy widget in the first load: below the fold it mounts near the viewport, a modal, tab or drawer body on open, a handler-only library (export, PDF, zip) by `await import()` in the handler | `rg "dynamic\(\|lazy\(\|await import\(" $SRC` vs heavy deps in `package.json` | major |
| K8 | No barrel-import cost | `import { X } from '@mui/material'` patterns pulling the world (where the library needs deep imports; Next.js already rewrites a built-in list of packages, `@mui/material` among them) | `rg "from '@mui/material'\|from 'lodash'" $SRC` | minor |
| K9 | Images optimized | Raw `<img>` with full-size assets; no `width`, `height` or `sizes`; the largest above-the-fold image lazy, or more than one eager with `fetchPriority="high"`; an image over 200 KB | `rg "<img\|next/image\|fetchPriority" $SRC` | major |
| K10 | No render-time expensive work | Sorting/parsing a large array or `JSON.parse` in a component body every render | Read hot component bodies | major |
| K11 | Lazy `useState` initializer for expensive values | `useState(expensive())` runs every render | `rg "useState\(\w+\(" $SRC` | minor |
| K12 | **[Vite]** Every route except the first one shown is `lazy` | Page components imported at the top of the route table | read the route objects | major |
| K13 | Every lazy piece has a sized fallback, a boundary and a preload | A fallback of another height, or none; no error boundary, so a chunk missing after a deploy blanks the region; one opened by a click with no preload on `pointerenter` and `focus` | read each hit of K7's grep | major |
| K14 | What every visit needs is not lazy | `dynamic` or `lazy` around the largest above-the-fold element, the navigation, or a component under about 10 KB | the same hits | major |
| K15 | **[App]** `ssr: false` sits in a `'use client'` file | `ssr: false` in a Server Component, which is a build error | `rg "ssr:\s*false" $SRC` | blocker |
| K16 | A JavaScript budget exists and CI enforces it | No recorded budget per route (150 KB gzipped is the house start; a Next.js project may record its own), or one that nothing checks; no Lighthouse CI on LCP, CLS and TBT | `rg "bundle-budget\|size-limit\|lhci\|lighthouserc" . --glob '!node_modules'`; the CI workflow | major |
| K17 | INP and TTFB come from the field | No `web-vitals` reporting, or INP claimed from a lab run, which cannot measure it | `rg "web-vitals\|useReportWebVitals" $SRC` | minor |
| K18 | A Client Component receives only the fields it renders | A whole record or list passed as a prop: it is serialized into the page | read the props at each boundary call site (B4's list) | major |
| K19 | Fonts and outside scripts stay small | More than two families, no `woff2` or no subset; a third-party script with no named owner, or one that blocks rendering | `rg "next/font\|@font-face\|<Script\|<script" $SRC` | major |
| K20 | Only the active locale's messages load | All catalogs imported statically | `rg "messages/\|locales/" $SRC` | major |
| K21 | A provider sits with the routes that need it | A map, editor or wizard provider in the root layout | read the root layout | minor |
| K22 | Store and query data stay bounded and stable | A selector returning a new object or array without `useShallow`; an infinite query without `maxPages` | `rg "useInfiniteQuery\|useShallow\|Store\(\(" $SRC` | major |
| K23 | Long link lists do not prefetch everything | Dozens of links to different routes, `partialPrefetching` off, and no `prefetch={false}` | `rg "partialPrefetching" next.config.*`; read the long lists | minor |

---

## L — SEO & discoverability  **[App]**
*Owning skill: [`seo`](../../seo/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| L1 | Public pages are server-rendered | Core content behind a client render, or in a lazy import with `ssr: false` | `rg "ssr:\s*false" $SRC`; B1's client-route list | major |
| L2 | Every route sets a title | `metadata`/`generateMetadata` missing — the tab shows the app default on a content page | `find $SRC -name 'page.tsx'` vs `rg "export const metadata\|generateMetadata" $SRC` | minor |
| L3 | OG / social metadata on shareable routes | No `openGraph` anywhere | `rg "openGraph" $SRC` | minor |
| L4 | A truthful 404 | An unknown record renders an empty page or a generic error; no `not-found.tsx`, no `notFound()` call. A 200 with the framework's `noindex` is correct where the response had already started (a `<Suspense>` or `loading.tsx` above, or `cacheComponents` at request time) | `find $SRC -name 'not-found.tsx'`; `rg "notFound\(\)" $SRC` | major |
| L5 | Canonical, sitemap, robots present | No `sitemap.ts` / `robots.ts` on a public site | `find $SRC -name 'sitemap.*' -o -name 'robots.*'` | minor |
| L6 | Structured data where it earns its place | Product/article pages with no JSON-LD (only where the product needs it) | `rg "application/ld\+json" $SRC` | nit |

---

## M — Testability (`data-testid`)
*Owning skill: [`test-ids`](../../test-ids/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| M1 | Every interactive element carries a `data-testid` | Buttons/inputs/selects/menu items untagged | `rg "<button\|<input\|<select\|<textarea\|Button\|TextField" $SRC \| wc -l` vs `rg "data-testid" $SRC \| wc -l` | minor |
| M2 | Every list/grid container carries one | `<table>` / DataGrid / list root untagged | `rg "<table\|DataGrid\|role=\"grid\"" $SRC` | minor |
| M3 | No locator collisions | The same testid value on two distinct elements. The rows of one list share theirs by design (M4) | `rg -o "data-testid=\"[^\"]+\"" $SRC \| sort \| uniq -d` | major |
| M4 | Row locators are static | Anything but one fixed id for every row, such as `Orders.Grid.Row`, found by the row's text: an array index, domain id, GUID or state value interpolated into a testid | `rg "data-testid=\{" $SRC` | major |
| M5 | Naming is `PageOrComponent.ElementType[.Qualifier]`, PascalCase dot-separated | kebab-case, snake_case, spaces, or free-form values | `rg -o "data-testid=\"[^\"]+\"" $SRC \| rg -v "^[A-Z]"` | nit |
| M6 | Repeated values extracted to a `const` | The same literal string repeated across component and test | duplicate literals from M3's output | nit |
| M7 | No wrapper components introduced just to carry testids | `AppButton` existing only to add a testid | Read thin wrappers | minor |

Findings in this section are the direct input to the `missing-testids.md` handshake with the `qa-ui-<stack>` peer (`qa-ui-dotnet` by default).

---

## N — UI conventions
*Owning skill: [`ui-rules`](../../ui-rules/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| N1 | Destructive actions confirm by naming the object | Generic "Are you sure?"; `window.confirm`; no confirmation at all | `rg "window.confirm\|Are you sure" $SRC`; read delete handlers | major |
| N2 | Grids/lists sort deterministically with a tiebreaker | Order changes between identical refetches | Read sort logic / query ordering | minor |
| N3 | Display values are humanized | Raw enum ints, bare GUIDs, ISO timestamps shown where a name/format exists | `rg "\{.*\.id\}\|toISOString" $SRC` | minor |
| N4 | Links open same-tab by default | `target="_blank"` on an internal route, or without `rel="noopener"` + a cue | `rg "target=\"_blank\"" $SRC` | major |
| N5 | Surface chosen deliberately | A long/multi-step flow trapped in a modal; a blocking modal over data the user must read | Read modal contents | major |
| N6 | Tables/lists have an empty state | A blank region where "no data" should be stated | see J6 | minor |
| N7 | Dates/numbers/currency formatted per locale conventions | Manual `.split('-')` date munging; hardcoded `$` | `rg "toLocaleDate\|Intl\.\|\\$\{" $SRC` | minor |
| N8 | Copy is consistent and active-voice | Three different words for the same object; passive/blaming error text | Read the shared copy surfaces (`design/ux-writing` altitude) | nit |
| N9 | A blocked action stays focusable and says why | A native `disabled` whose reason sits in a `title`, or an action hidden while unavailable: a keyboard user never reaches the reason. `aria-disabled` with `aria-describedby`, blocked in the click handler. A submit that is `disabled` while pending is correct (F5) | `rg "disabled=\|title=" $SRC` on action buttons | major |

---

## O — Component & pure-logic tests
*Owning skill: [`component-testing`](../../component-testing/SKILL.md)*

**Glob note:** component tests are `*.test.tsx`, pure-logic tests are `*.test.ts`. Layer-agnostic checks below sweep **both** (`*.test.{ts,tsx}`) — a repo with zero pure-logic tests must not pass this section clean.

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| O1 | A test runner is configured and green | No Vitest/Jest at all, or a suite nobody runs | `package.json` scripts + `find . -name '*.test.ts*'` | major |
| O2 | Logic-bearing components and custom hooks are covered | Reducers, guards, derived-state components, `use*` hooks with no test | Compare hooks/logic components with test files | major |
| O3 | No markup-only snapshot tests standing in for assertions | `toMatchSnapshot()` as the only assertion | `rg "toMatchSnapshot" $SRC` | minor |
| O4 | Queries prefer role/label over testid | `getByTestId` everywhere in unit tests where `getByRole` fits | `rg "getByTestId" --glob '*.test.tsx' $SRC` | major |
| O5 | Async-RSC logic is extracted and unit-tested | An async Server Component with untestable inline fetching and no extracted function | Read async page components | major |
| O6 | No conditional logic driving assertions | `if`/`for` deciding what a test asserts | `rg "\bif\s*\(" --glob '*.test.{ts,tsx}' $SRC` | major |
| O7 | Tests are independent and deterministic | Shared mutable fixture across tests; `waitForTimeout`/`sleep` instead of condition waits | `rg "setTimeout\|sleep\(" --glob '*.test.{ts,tsx}' $SRC` | major |
| O8 | Non-rendering logic has pure-logic tests | Zod schemas, formatters, mappers, stores, URL serializers, extracted async-RSC fetches with no `*.test.ts` beside them | `find $SRC -name '*.test.ts'` vs the schema/util/store inventory; spot-check 3 schemas + the stores | major |
| O9 | Pure-logic tests don't render | `render()`/`renderHook` inside a `*.test.ts`, or a formatter tested through a component | `rg "render\(" --glob '*.test.ts' $SRC` | major |
| O10 | Assertions on schema errors use path/code, not message | `expect(err.message).toBe('Required')` — breaks on locale or a Zod bump | `rg "issues\[0\]\?\.message\|error.message" --glob '*.test.{ts,tsx}' $SRC` | major |
| O11 | Browser seams are injected, not global | Logic reading `Date.now()`/`window`/`localStorage` directly, so its test needs jsdom | `rg "Date.now\(\)\|localStorage\|window\." $SRC --glob '!*.test.*'` cross-referenced with untested units | major |
| O12 | Forms, dialogs, menus, data regions and shared components have an axe check | No accessibility check in the component tests of any of them | `rg "axe-core\|accessibilityViolations\|toHaveNoViolations" $SRC` | minor |

---

## P — Localization  *(conditional)*
*Owning skill: [`languages`](../../languages/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| P1 | No hardcoded user-facing strings in localized UI | Literal English text in JSX on a multi-language app | `rg ">[A-Z][a-z]+ [a-z]+" $SRC` (visual scan) vs `t(` usage | major |
| P2 | Locale pipeline matches the render strategy | Locale resolved client-side only on server-rendered routes (flash of wrong language) | Read the i18n setup + `proxy.ts` | major |
| P3 | Formatting via `Intl`, not string surgery | Manual date/number formatting bypassing the locale | `rg "toLocaleDate\|Intl\." $SRC` vs manual formatting | minor |
| P4 | RTL supported where a locale needs it | `dir` never set; physical CSS properties (`margin-left`) instead of logical (`margin-inline-start`) | `rg "dir=\|margin-left\|padding-left" $SRC` | major |
| P5 | Catalogs complete — no missing-key fallbacks in production | Keys rendering as raw ids | Compare catalog files across locales | minor |

---

## Q — PWA / offline  *(conditional)*
*Owning skill: [`installable-offline-app`](../../installable-offline-app/SKILL.md)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| Q1 | Manifest complete (name, icons, display, start_url, theme) | Partial manifest — install prompt never fires | `cat public/manifest.json` / `app/manifest.ts` | major |
| Q2 | A service worker, where there is one, comes from the supported tool | Hand-rolled SW with ad-hoc caching. Installing needs only the manifest and HTTPS, so having no worker is not a finding | `rg "serwist\|vite-plugin-pwa\|workbox" package.json`; `ls public/sw.js` | major |
| Q3 | An explicit update lifecycle exists | "I redeployed and nothing changed" — no skip-waiting/update prompt path | Read the SW registration | major |
| Q4 | Offline scope is decided and shown | Shell loads offline, every screen spins forever; or a user's own data promised offline with no product decision behind it. Where it was decided, that data is in IndexedDB under the user's id and deleted at logout | Read the offline data strategy | major |
| Q5 | Dynamic routes show an honest offline state | A per-request server-rendered route precached as if it worked | Compare precache scope with route render strategies | major |
| Q6 | The worker stores listed public paths only | Serwist's `defaultCache`, or a catch-all runtime rule: it stores every `/api` GET, a signed-in user's included. The worker keeps an allowlist, and stores a response only when it says `Cache-Control: public` | `rg "defaultCache\|runtimeCaching" $SRC` | blocker |
| Q7 | Installability is shown by a check that exists | A CI step or a claim that rests on Lighthouse's PWA audit, which Lighthouse no longer has | `rg -i "lighthouse" . --glob '*.yml' --glob '*.yaml' --glob '*.json' --glob '!node_modules'` | minor |

---

## R — Auth wiring  *(conditional)*
*Owning skills: `auth/auth0-react` · `auth/_shared/auth0-concepts`*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| R1 | The right SDK lane for the render target | `@auth0/auth0-react` (SPA PKCE) used on App Router where `@auth0/nextjs-auth0` belongs, or vice versa | `package.json` + render target | major |
| R2 | Tokens never in `localStorage` / never in a client store | Access token persisted to `localStorage`/Zustand | `rg "localStorage.*token\|token.*localStorage" $SRC` | blocker |
| R3 | Authorization enforced server-side, not only in the UI | Route protected only by a conditional render / client redirect | Compare client guards with the checks in pages, actions and handlers (C9) | blocker |
| R4 | Secrets only in server env | `NEXT_PUBLIC_`-prefixed client secret; secret in a `'use client'` module | `rg "NEXT_PUBLIC_.*(SECRET\|KEY\|TOKEN)" .` | blocker |
| R5 | Session read server-side in RSC / Actions / handlers **[App]** | Session fetched client-side and trusted for authorization | `rg "getSession\|useUser" $SRC` | major |
| R6 | Logout clears everything of the user's | A query cache, persisted store or service-worker cache that survives logout: the next user of the browser sees it | Read the logout path | blocker |
| R7 | **[Vite]** Private pages use the app's own `RequireAuth` | The SDK's `withAuthenticationRequired`: it redirects as soon as a silent refresh fails, so the page and its unsaved form are unmounted (J18) | `rg "withAuthenticationRequired" $SRC` | major |
| R8 | **[App]** The refresh runs in `proxy.ts`, and sign-in in place is a window that reports back | A refresh in a Server Component, which cannot write the new cookie; a popup from `@auth0/nextjs-auth0`, which has none, instead of a window reporting on a `BroadcastChannel` | read `proxy.ts` and the 401 path; `rg "BroadcastChannel" $SRC` | major |

---

## S — Project structure, TS strictness, secrets & comments
*Owning skills: [`project-setup`](../../project-setup/SKILL.md) · [`basics`](../../basics/SKILL.md) · [`code-review`](../../code-review/SKILL.md) (S10–S12)*

| # | Check | Violation looks like | Find it with | Sev |
|---|---|---|---|---|
| S1 | `strict: true` in `tsconfig.json` | Strict off, or `strictNullChecks`/`noImplicitAny` individually disabled | `cat tsconfig.json` | major |
| S2 | No `any` | `: any`, `as any`, `as unknown as X` | `rg ":\s*any\b\|as any\|as unknown as" $SRC` | major |
| S3 | No bare suppressions | `@ts-ignore` / `@ts-expect-error` / `eslint-disable` with no justification comment | `rg "@ts-ignore\|@ts-expect-error\|eslint-disable" $SRC` | major |
| S4 | Variant props are discriminated unions | `variant?: string` with stringly-typed branching | `rg "variant\??:\s*string" $SRC` | major |
| S5 | Feature-folder layout, consistently applied | Half the app in `features/`, half in a flat `components/` dump of 90 files | `ls src/**; find $SRC -name '*.tsx' \| sed 's\|/[^/]*$\|\|' \| sort \| uniq -c \| sort -rn \| head` | minor |
| S6 | No secrets in the client bundle or in the repo | API keys, connection strings, tokens committed, or exposed through `NEXT_PUBLIC_` or `VITE_` | `rg "NEXT_PUBLIC_\|VITE_" .`; `rg -i "api[_-]?key\|secret\|password" --glob '!*.test.*' $SRC` | blocker |
| S7 | Lint + format configured and enforced | No ESLint config, or a config nothing runs | `ls .eslintrc* eslint.config.*`; CI workflow | minor |
| S8 | Structured logging on the server; no stray `console.log` | `console.log` in server code and hot render paths | `rg "console\.(log\|debug)" $SRC` | minor |
| S9 | Env access is validated and typed | `process.env.X!` used raw with no schema/validation | `rg "process\.env\." $SRC` | major |
| S10 | No inline comments inside component bodies, hooks, or JSX | Step markers (`// render the header`, `{/* the list */}`), a line restating the line below, leftover `TODO`/`FIXME` with no ticket, commented-out JSX | `rg -n "^\s+//\|\{/\*" $SRC` then read the hits that sit inside a body — a hit is never a finding | minor |
| S11 | TSDoc only where the name genuinely cannot carry the meaning | A doc block restating the component name; TSDoc on every member of a `Props` interface or every field of a Zod schema | `rg -n -A1 "^\s*/\*\*" $SRC` — check what each sits above | minor |
| S12 | Surviving comments are true and load-bearing | A comment describing behaviour the component no longer has — the comment is the defect, and deletion is the fix | Read the code around every comment S10/S11 surfaced; grep cannot decide this one | major |
| S13 | Every row of the `## Enforced by the build` table in `react-lint.md` (the project's copy in `.claude/rules/fe-react/`) is on at error level | A table id missing from `eslint.config.*`, or set to `warn` or `off` (the Next preset sets `exhaustive-deps` and `alt-text` to `warn` and `jsx-no-target-blank` to `off`). A row with a bold condition counts only where it holds: **Compiler off**, **Next.js**, **TanStack Query**. Also a `no-restricted-*` entry the config lacks; no test-file block; `strict` off. Major when a row was turned off to pass a gate | `rg -n "react-hooks/\|jsx-a11y/\|react/\|no-restricted\|no-floating-promises\|no-explicit-any" eslint.config.*`; `rg -n '"strict"' tsconfig*.json`; compare each id with the table | minor |
| S14 | A feature is imported through its two doors | An import into another feature that goes past `index.ts`, or `server.ts` for a `server-only` read; shared code (`src/components/`, `src/hooks/`, `src/lib/`) importing a feature; an import cycle. An `index.ts` that re-exports a `server-only` module breaks its client importers. Files under `src/app/` may import any feature's doors | `rg "from '@/features/[^/']+/" $SRC` and drop the `/server'` hits; `rg "@/features" src/components src/hooks src/lib` | major |
| S15 | **[App]** Security headers and one CSP for the app | No CSP, `frame-ancestors`, `Referrer-Policy`, `Permissions-Policy` or HSTS. **Either CSP form conforms**: a `next.config` header with `'unsafe-inline'` scripts, or a nonce from `proxy.ts` on every page. A nonce on some pages only, or `script-src 'self'` alone, which stops static pages from hydrating, does not | read `next.config.*` and `proxy.ts`; `rg "Content-Security-Policy" .` | major |
| S16 | Stored or model HTML is sanitised, and links from data are checked | `dangerouslySetInnerHTML` on an unsanitised value; an `href` from data that is not `https:`, `mailto:` or a same-origin path | `rg "dangerouslySetInnerHTML\|href=\{" $SRC` and follow each value | blocker |
| S17 | **[App]** Source maps are not public | `.map` files served from `.next/static`: `productionBrowserSourceMaps` on, with no step that deletes them after the upload; with Sentry on Turbopack, setting it by hand leaves them public | `rg "productionBrowserSourceMaps\|sourcemaps" next.config.*`; the CI step that deletes them; `find .next/static -name '*.map'` where a build exists | major |
| S18 | **[App]** The server is traced | No `instrumentation.ts` registering OpenTelemetry, or outgoing calls that do not carry the trace | `find . -maxdepth 2 -name 'instrumentation.ts'`; `rg "propagateContextUrls\|registerOTel" .` | minor |
| S19 | **[App]** Server Actions work behind the proxy that hosts the app | A deployment that changes the host, and no `experimental.serverActions.allowedOrigins` naming the public one | `rg "allowedOrigins" next.config.*` + the deployment | major |

**S10–S12 are the audit face of [`engineering/code-comments`](../../../../../engineering/code-comments/SKILL.md)** — read it for the rule, the complex-flow test that earns TSDoc, the never-comment trivia list, and the family-vs-per-finding reporting split (S10 is one family with a count and 3–5 cited sites; each **S12** stale comment is its own finding). Two local notes: the `'use client'` / `'use server'` directives are **not** comments, and **S3 already owns bare suppressions** — an un-justified `eslint-disable-next-line react-hooks/exhaustive-deps` belongs there, not here.

---

## Section index — for the report's applicability matrix

| Letter | Section | Conditional? |
|---|---|---|
| A | Build health, version lane & migration hygiene | always |
| B | RSC & the `'use client'` boundary | App Router only |
| C | Routing & navigation | always (rows tagged per lane) |
| D | State ownership | always |
| E | Data access & realtime transport | realtime rows conditional |
| F | Forms & validation | always (skip if no forms — say so) |
| G | Component library & styling authority | always |
| H | Responsive & motion | always |
| I | Accessibility | always |
| J | Error resilience | always |
| K | Performance | always |
| L | SEO & discoverability | App Router / public site |
| M | Testability (`data-testid`) | always |
| N | UI conventions | always |
| O | Component & pure-logic tests | always (absence is O1) |
| P | Localization | multi-language apps only |
| Q | PWA / offline | installable/offline apps only |
| R | Auth wiring | apps with auth only |
| S | Project structure, TS strictness, secrets & comments | always |
