---
name: routing
description: Use when adding, nesting or debugging Next.js App Router routes (layouts, parallel and intercepting modal routes, `proxy.ts`). Triggers "make this a modal route". Not for metadata (seo).
disable-model-invocation: true
---

# React — Routing & Navigation (Next.js App Router)

Owns the **URL → UI mapping**: which file makes a route, how routes nest and share chrome, how a segment reads its params, how you move between routes, and what runs before a route renders. Blazor's `@page` directive collapses this into one line; the App Router spreads it across a file-convention system, so it gets its own skill.

**The seam with siblings.** [`project-setup`](../project-setup/SKILL.md) picks the **render target and per-route rendering strategy** at setup time; this skill owns the **route topology** you build inside that choice. [`data-fetching`](../data-fetching/SKILL.md) owns what a route *fetches* once it renders; [`seo`](../seo/SKILL.md) owns the `metadata` hung off a route; [`error-handling`](../error-handling/SKILL.md) owns what `error.tsx` *renders*. This skill owns only the files, the segments, and the navigation between them.

**Version rule.** Next.js 16 is the target. `params` and `searchParams` are **Promises**: `await` them, or `use()` them in a Client Component; reading them synchronously no longer works. An older Next goes to [`migration`](../migration/SKILL.md) first. The **Vite SPA** lane uses **React Router** instead, 8 in a new app: the file conventions below do not exist there; see "The Vite / React Router lane".

**With `cacheComponents` on** (new apps have it), three things change here:
- Reading `params` without `generateStaticParams`, `searchParams`, `cookies()` or `headers()` outside a `<Suspense>` boundary fails the build. Pass the promise down and `await` it inside the boundary.
- `usePathname()` and `useParams()` need that boundary too, on a route whose params are not all known at build.
- A route you leave is hidden, not unmounted: its state survives, its effects are cleaned up, and its DOM stays in the page with `display: none`. A test query must ask for the visible element.

## The file conventions

Inside `app/`, **the folder is the URL, the file is the role.** A folder only becomes a route when it contains a `page.tsx` (or `route.ts`).

| File | Role | Re-renders on sibling navigation? |
|---|---|---|
| `page.tsx` | The route's UI. Makes the segment publicly routable. | Yes — it *is* the route |
| `layout.tsx` | Shared chrome wrapping children. Receives `children`. | **No — it persists**, state survives |
| `template.tsx` | Like a layout, but **remounts** per navigation | Yes — fresh instance every time |
| `loading.tsx` | Suspense fallback for the segment | — |
| `error.tsx` | Error boundary for the segment (must be `'use client'`) | — |
| `not-found.tsx` | UI for `notFound()` and unmatched URLs | — |
| `default.tsx` | Fallback for an unmatched **parallel** slot; the build fails without it | — |
| `route.ts` | HTTP endpoint (GET/POST/…) instead of UI | — |

**`layout` vs `template` is the answer to "why does/doesn't my state reset".** A layout is mounted once and kept — a scroll position, an open sidebar, or a form draft inside it survives navigation between its children. A template remounts on every navigation, so it resets. Reach for `template.tsx` only when you *want* the reset (enter animations, per-route logging); a layout is the default.

**`page.tsx` and `route.ts` cannot coexist** in the same segment — one URL, one handler.

### Folders that don't become URL segments

```
app/
  (marketing)/            # route GROUP — organizes files, adds NOTHING to the URL
    layout.tsx            #   marketing-only chrome
    about/page.tsx        #   → /about   (NOT /marketing/about)
  (app)/
    layout.tsx            #   authenticated chrome — a separate root for this group
    dashboard/page.tsx    #   → /dashboard
  _components/            # PRIVATE folder — underscore opts the subtree out of routing
    Chart.tsx
```

Route groups are how you give two sections **different layouts without different URLs** — the single most useful convention in the system, and the one most often missed. Private `_folders` let colocated components live next to the routes that use them without becoming routes.

### Dynamic segments

```
app/blog/[slug]/page.tsx          → /blog/hello          params: { slug: 'hello' }
app/shop/[...path]/page.tsx       → /shop/a/b/c          params: { path: ['a','b','c'] }   (catch-all, requires ≥1)
app/docs/[[...path]]/page.tsx     → /docs AND /docs/a/b  params: { path?: string[] }       (optional catch-all)
```

`PageProps<'/blog/[slug]'>` is a global type that Next generates from the folders, so a renamed segment is a type error:

```tsx
// src/app/blog/[slug]/page.tsx
import { Suspense } from 'react';
import { getPosts, Post } from '@/features/blog/server';

export async function generateStaticParams() {
  const posts = await getPosts();
  return posts.map(({ slug }) => ({ slug }));
}

export default function BlogPostPage({ params }: PageProps<'/blog/[slug]'>) {
  return (
    <Suspense fallback={<p>Loading the post</p>}>
      <PostFromUrl params={params} />
    </Suspense>
  );
}

async function PostFromUrl({ params }: Pick<PageProps<'/blog/[slug]'>, 'params'>) {
  const { slug } = await params;
  return <Post slug={slug} />;
}
```

`generateStaticParams` pre-renders the paths it returns, and its keys match the folder name. With `cacheComponents` it must return at least one path: an empty list is a build error. Without `cacheComponents` the page may `await params` at the top.

## Modal routes: parallel + intercepting routes

A **URL-addressable modal** — opens over the current page on click, but is a real page on refresh or when the link is shared. This needs both conventions together.

```
app/
  layout.tsx                       # renders {children} AND {modal}
  page.tsx                         # the feed  →  /
  @modal/
    default.tsx                    # returns null — required, or hard nav breaks the slot
    (.)photo/[id]/page.tsx         # INTERCEPTS /photo/:id during client nav → renders in the slot
  photo/[id]/page.tsx              # the real full page  →  /photo/:id  (refresh / share / crawler)
```

```tsx
// app/layout.tsx
export default function RootLayout({
  children,
  modal,
}: {
  children: React.ReactNode;
  modal: React.ReactNode;      // the @modal slot arrives as a prop named after the folder
}) {
  return <html><body>{children}{modal}</body></html>;
}
```

- `@folder` is a **parallel route** — a named slot rendered alongside `children`, passed to the layout as a prop. It adds nothing to the URL.
- `(.)segment` **intercepts** that route during *client-side* navigation only. Prefixes: `(.)` same level · `(..)` one level up · `(..)(..)` two levels up · `(...)` from the app root.
- **Every slot needs a `default.tsx`.** On a hard navigation (refresh, direct hit) Next can't recover the slot's state and renders `default.tsx`; since Next 16 a missing one fails the build. Returning `null` is the normal answer.
- The **non-intercepted route must still exist** (`photo/[id]/page.tsx`) — that's what a refresh, a shared link, and a crawler get.

## Navigation

```tsx
import Link from 'next/link';
<Link href="/dashboard">Dashboard</Link>            // in-app navigation is always a real anchor
<Link href="/heavy" prefetch={false}>Heavy</Link>   // opt out of prefetch for rarely-taken links
```

Per the FE code rules: **in-app navigation is a real `<Link href>`, never an `onClick` `router.push` on a `<div>`.** A click handler is not keyboard-focusable, has no href for middle-click / open-in-new-tab / "copy link", and is invisible to crawlers. Use `router.push` only for navigation that follows a *non-click* event — a completed mutation, a redirect after login, a form result.

```tsx
'use client';
import { useRouter, usePathname, useSearchParams } from 'next/navigation';

const router = useRouter();        // .push .replace .back .forward .refresh
const pathname = usePathname();    // '/blog/hello' — re-renders on route change
const params = useSearchParams();  // ReadonlyURLSearchParams
```

**`useSearchParams` needs a `<Suspense>` boundary above it.** Search params are known only at request time, so a prerendered route that calls it without one fails the build. Wrap the component that reads it, or read `searchParams` in the Server Component page instead — prefer the server read.

**Server-side navigation** (Server Components, Route Handlers, Server Actions):

```tsx
import { redirect, notFound } from 'next/navigation';
if (!session) redirect('/login');   // 307 (or 303 from an Action)
if (!post) notFound();              // renders the nearest not-found.tsx, sends 404
```

Both work by **throwing** a special error. Never call them inside a `try { } catch { }` that swallows everything — the catch eats the redirect and the navigation silently doesn't happen. Call them outside the try, or re-throw.

## `proxy.ts` — the gate before the render

One `proxy.ts` beside `app/`, running on Node before the matched route renders. Next 16 renamed the `middleware` file and its exported function to `proxy`. It is the place for locale, sign-in redirects and a CSP nonce, and the wrong place for data fetching: it runs on every matched request.

**An app has one, so everything that needs it is composed in it**, in this order:

1. **Locale**: `/orders` becomes `/en/orders`. A locale redirect is answered at once.
2. **Session**: public paths, Server Actions and signed-in requests pass.
3. **Redirect**: a page goes to `/sign-in?returnTo=<path>`. `/api` gets a **401 in JSON**, never a redirect.

```ts
export function proxy(request: NextRequest): NextResponse {
  return gate(request, request.cookies.has('session'));
}
```

[`references/proxy.md`](references/proxy.md) is the whole file with its tests. **Read it before you add or change a `proxy.ts`, a locale library, an auth SDK or a return path.**

- **Every path is private unless the proxy lists it as public**, and the `matcher` skips only static files.
- **The return path is untrusted.** `//evil.example`, `/\evil.example` and `/<tab>/evil.example` all start with a slash and leave the site. Navigate only to `safeReturnPath(value)`, from the same reference.
- **It is a coarse gate, not authorization.** It sees a cookie, not your rules, and Next treats a way around it as a bug, not as a vulnerability. The page, Route Handler or Server Action that returns the data authorizes again.

## Route handlers

```ts
// src/app/api/products/route.ts
import { getProducts } from '@/features/products/server';

export async function GET() {
  return Response.json(await getProducts());
}
```

A handler that writes follows the order in `react-server.md`: authenticate, parse with Zod, authorize for this record, write, invalidate, return ([`data-fetching`](../data-fetching/SKILL.md)).

Use these for webhooks, third-party callbacks, SSE streams ([`realtime`](../realtime/SKILL.md)), and endpoints a non-React client consumes. **Do not** add a route handler just so your own Server Component can fetch it — a Server Component should call the data source directly; the extra HTTP hop is pure latency.

## The Vite / React Router lane

No file conventions: routes are **route objects** passed to `createBrowserRouter`, from the package `react-router`. A new app uses **8**, which needs React 19.2.7 and Node 22.22; a React 18 app stays on **7**, where the code below is the same.

```tsx
// src/routes.tsx
import { createBrowserRouter } from 'react-router';
import { AppShell } from '@/components/AppShell';
import { RouteError } from '@/components/RouteError';
import { OrdersPage } from '@/features/orders';

export const router = createBrowserRouter([
  {
    path: '/',
    Component: AppShell,
    ErrorBoundary: RouteError,
    children: [
      { index: true, Component: OrdersPage },
      {
        path: 'reports/:reportId',
        lazy: async () => {
          const { ReportPage } = await import('@/features/reports');
          return { Component: ReportPage };
        },
      },
    ],
  },
]);
```

`main.tsx` renders `<RouterProvider router={router} />`, imported from `react-router/dom`. The router is created once, outside React. The first route shown is imported normally and every other one is `lazy`; [`performance`](../performance/SKILL.md) says what else to split, and how to preload it.

| App Router | React Router |
|---|---|
| `app/blog/[slug]/page.tsx` | `{ path: 'blog/:slug', Component: Post }` |
| `layout.tsx` | a parent route object whose `Component` renders `<Outlet />` |
| `error.tsx` | `ErrorBoundary` on the route object |
| `params`, `searchParams` | `useParams()`, `useSearchParams()` |
| `redirect()` | `<Navigate to>`, or `redirect()` in a loader |
| `proxy.ts` | a parent route that checks the session; `safeReturnPath` applies the same |
| parallel + intercepting | no equivalent: hold the modal state in the URL query |

There is no server render in a plain Vite SPA, so no route is crawlable — see [`seo`](../seo/SKILL.md).

## Anti-patterns

Click-handler navigation, `'use client'` on a layout, `redirect()` inside `try`, an unscoped or authorizing `proxy.ts`, your own route handler fetched from a Server Component and an un-awaited `params` are rules in the fe-react rule files `react.md`, `react-data.md` and `react-server.md`. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). The routing-specific ones:

| Anti-pattern | Why it's wrong | Do instead |
|---|---|---|
| `template.tsx` used as the default wrapper | Remounts on every navigation — resets state, refires effects, re-animates | `layout.tsx` unless you specifically want the reset |
| Parallel slot with no `default.tsx` | The build fails | Add `default.tsx` returning `null` |
| Intercepting route without the real route | Refresh / share / crawler hits a dead URL | Always ship the non-intercepted `page.tsx` too |
| `useSearchParams()` with no Suspense in a static route | The build fails | Wrap in `<Suspense>`, or read `searchParams` on the server |
