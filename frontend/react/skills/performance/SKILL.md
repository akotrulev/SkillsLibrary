---
name: performance
description: Use when a React route, list, image or dependency is added, or a UI is slow. Triggers "lazy load", "bundle size", "this list re-renders too much". Not for load tests (load-testing).
disable-model-invocation: true
---

# React performance

Decide what loads, and when, while the route is designed: that costs one line in the decision record, and a rewrite later. **For each new route, record its JavaScript budget, what is lazy, and when each lazy piece loads**, from the two tables below. The rest of this skill is for a screen that is already slow.

Read `package.json` first. Next.js has every section here. A Vite SPA has no server render, so skip "Server render".

## What loads when

**Heavy is 30 KB gzipped or more.** An editor, chart, map, PDF viewer or spreadsheet library is heavy without measuring.

| What | When it loads | Next.js | Vite |
|---|---|---|---|
| A route | on navigation | split by the router | `lazy` on the route object; every route except the first one shown |
| A heavy widget below the fold | near the viewport | `next/dynamic`, mounted by an `IntersectionObserver` wrapper | `React.lazy`, same wrapper |
| A heavy modal, tab or drawer body | on open | `next/dynamic`, rendered only when open | `React.lazy`, rendered only when open |
| A library used only in a handler (export, PDF, zip) | in the handler | `await import()` | `await import()` |
| A widget that touches `window` while rendering | in the browser only | `ssr: false`, **inside a `'use client'` file**: it is an error in a Server Component | not applicable |
| Translations | the active locale only | the request's catalog | `await import()` per locale |

**Never lazy-load** the largest element above the fold, navigation, anything every visit renders, or a component under about 10 KB: a split there only adds a request. Judge the fold on a phone and on a desktop, because a region below it on one can be the largest element on the other.

**Every lazy piece has** a fallback of its final size, an error boundary, since a chunk can fail after a deploy, and, when a click opens it, a preload on `pointerenter` and `focus`.

## Budgets

Starting values. A project sets its own and records them.

| Budget | Value | Enforced by |
|---|---|---|
| JavaScript per route, first load | 150 KB gzipped | the size check in CI, both lanes |
| LCP / CLS | 2.5 s / 0.1 | Lighthouse CI on a throttled profile, and field data |
| TBT | 200 ms | Lighthouse CI, as the lab stand-in for INP |
| INP | 200 ms at p75 | field data only: it has no lab value |
| TTFB | 0.8 s at p75 | field data |
| Largest image / fonts | 200 KB / two families, `woff2`, subset | the size check |
| Third-party scripts | each one named with an owner; none blocks rendering | review |
| Rows on screen without virtualization | 200, counted after paging | `react-performance.md` |

An empty Next.js 16.5 page already ships 137 KB, so on that lane measure before promising 150.

## Situational depth

| Situation | Read |
|---|---|
| A piece is lazy, preloaded, browser-only or can fail to load | [`references/lazy-loading.md`](references/lazy-loading.md) |
| The app is a Vite SPA, and a route, a vendor chunk or its bundle is in question | [`references/vite.md`](references/vite.md) |
| A page gains an image, a font, or a script or embed from another company | [`references/images-fonts-scripts.md`](references/images-fonts-scripts.md) |
| A project gets its first budget, or a budget fails | [`references/budgets-in-ci.md`](references/budgets-in-ci.md) |

## Where a slow screen spends its time

| Symptom | Cause | Section |
|---|---|---|
| Blank or frozen for seconds on first load | JavaScript shipped | What loads when, Client JavaScript |
| Nothing appears until a slow API answers | server render | Server render |
| Typing or clicking lags | rendering too much | Rendering |
| Scrolling a long page or list stutters | too many rows or too much layout | Rendering |
| Memory and refetches grow in a tab left open | caches without a limit | Client JavaScript |

## Client JavaScript

- **A Server Component ships no JavaScript.** Put `'use client'` on the smallest interactive leaf, and pass server output through it as `children`. This saves more than any split ([`basics`](../basics/SKILL.md) owns the boundary).
- **Check a new dependency's size before adding it.** Import from the module's own path where a barrel file pulls in the package. Next.js already does this for a built-in list of libraries, `lucide-react`, `date-fns` and `recharts` among them; `experimental.optimizePackageImports` adds others.

| Lever | Worth it when | How |
|---|---|---|
| Fewer fields to the client | a Client Component receives a record or a list | pass the fields it renders; props are serialized into the HTML and again into each navigation |
| Prefetch cost | a page shows dozens of links to different routes | with `partialPrefetching: true`, which `create-next-app` writes, links to one route share one prefetch: leave them alone. Without it, `prefetch={false}` on long link lists |
| Provider placement | a provider serves one route (a map, an editor, a wizard) | mount it in that route's layout; in the root layout every page pays for it |
| Query cache limits | an infinite list, or a tab open all day | `maxPages` with both page-param functions; a shorter `gcTime` for large responses |
| Stable store selectors | a selector returns an object or an array | `useShallow`, or select one primitive per call |

```ts
import { useInfiniteQuery } from '@tanstack/react-query';
import { getOrdersPage } from './orders-api';

export function useOrdersFeed() {
  return useInfiniteQuery({
    queryKey: ['orders', 'feed'],
    queryFn: ({ pageParam, signal }) => getOrdersPage(pageParam, signal),
    initialPageParam: 1,
    getNextPageParam: (last) => last.nextPage,
    getPreviousPageParam: (first) => first.previousPage,
    maxPages: 5,
    gcTime: 60_000,
  });
}
```

```ts
import { useShallow } from 'zustand/react/shallow';
import { useOrdersStore } from './orders-store';

export function useOrderFilters() {
  return useOrdersStore(useShallow((state) => ({ status: state.status, owner: state.owner })));
}
```

## Rendering

Keys, derived state, nested components and context splitting are rules in `react.md`. What is left to decide:

**Memoization depends on the React Compiler, which is off unless the project turned it on.** Look for `reactCompiler` in `next.config`, or `compiler: true` or `reactCompilerPreset` in `vite.config`.

| Compiler | What to write |
|---|---|
| On | nothing by hand: no `useMemo`, `useCallback` or `React.memo`, and no memoized Context value |
| Off | a memoized Context `value`; elsewhere only where a memoized consumer then skips work |

| Lever | Worth it when | How |
|---|---|---|
| Virtualization | more than 200 rows are rendered after paging | `@tanstack/react-virtual`; page on the server first ([`data-grid`](../data-grid/SKILL.md)) |
| `useDeferredValue`, `useTransition` | an input, tab or filter triggers a slow render | below: the input updates first, the result follows |
| A web worker | pure computation takes more than 50 ms after the lever above | below: a transition cannot interrupt one long function |
| `content-visibility: auto` | a long page of sections or a list under the virtualization limit | with `contain-intrinsic-size`, or the scrollbar jumps |
| `<Activity>` | a hidden tab or panel must keep its input, scroll position and state | `<Activity mode={isOpen ? 'visible' : 'hidden'}>`; its effects stop while hidden, and it still renders, so not for a heavy panel few open |

A slow list follows the input. With the Compiler off, `LogList` is wrapped in `React.memo`, or it renders again with every key press:

```tsx
'use client';

import { useDeferredValue, useState } from 'react';
import { LogList } from './LogList';
import type { LogLine } from './types';

export function LogSearch({ lines }: { lines: LogLine[] }) {
  const [query, setQuery] = useState('');
  const deferredQuery = useDeferredValue(query);

  return (
    <>
      <label>
        Search
        <input value={query} onChange={(event) => setQuery(event.target.value)} data-testid="Logs.Search" />
      </label>
      <div aria-busy={query !== deferredQuery}>
        <LogList lines={lines} query={deferredQuery} />
      </div>
    </>
  );
}
```

A worker, with the same syntax on both lanes. Its module only receives, computes and answers:

```ts
import { useEffect, useState } from 'react';
import type { LogLine, LogStats } from './types';

export function useLogStats(lines: LogLine[]) {
  const [stats, setStats] = useState<LogStats | null>(null);
  const [hasFailed, setHasFailed] = useState(false);

  useEffect(() => {
    const worker = new Worker(new URL('./log-stats.worker.ts', import.meta.url), { type: 'module' });
    worker.onmessage = (event: MessageEvent<LogStats>) => setStats(event.data);
    worker.onerror = () => setHasFailed(true);
    worker.postMessage(lines);
    return () => worker.terminate();
  }, [lines]);

  return { stats, hasFailed };
}
```

```ts
import { summarise } from './summarise';
import type { LogLine } from './types';

self.onmessage = (event: MessageEvent<LogLine[]>) => self.postMessage(summarise(event.data));
```

## Server render

- **Start independent reads together** with `Promise.all`. One after the other, their times add up; so does a parent that awaits before it renders a child that reads.
- **A slow or optional region gets its own `<Suspense>`**, so the rest of the page does not wait for it. Its skeleton has the final height. How the read is written belongs to [`data-fetching`](../data-fetching/SKILL.md).
- **Work the response does not need** (an audit entry, a notification) runs in `after()` from `next/server`.

`Cache-Control`, where the project sets it itself:

| Response | Value |
|---|---|
| Hashed assets, prerendered and dynamic pages on Next.js | leave it: Next.js sets each one |
| A public `GET` route handler that may be minutes old | `public, s-maxage=300, stale-while-revalidate=600` |
| Anything that depends on the user | `private, no-store` |
| A Vite SPA's `index.html` and `/assets/*` | [`references/vite.md`](references/vite.md) |

## Diagnostics

An agent uses the first two rows. The last three are for a person looking at a screen.

| Tool | Answers |
|---|---|
| The build output and the size check | what each route ships |
| `next analyze --output`, or `vite build --mode analyze` | which import brought a library in |
| React DevTools Profiler | which components rendered, and why |
| DevTools Performance panel | which task blocked the main thread, and which element was the largest |
| The field-data dashboard | which routes are slow for real users |

Optimize what a measurement names, and measure again. Where no measurement ran, say so.

## The bundled rules

`frontend/react/bundled/reference/rules/` is a third-party set, kept for depth: worked examples of one technique at a time. Where it differs from the rule files or this skill, they win. Three of its rules are not used here:

| Rule | Here instead |
|---|---|
| `client-swr-dedup` | TanStack Query, which already deduplicates |
| `server-cache-lru` | `'use cache'` or `React.cache`: a module-level cache is mutable state that requests share |
| `bundle-defer-third-party` as written | `next/script`: its sample puts `ssr: false` in the root layout, a build error |

## Rules

The standards are the rule files `react-performance.md`, `react.md` and `react-data.md`: the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

## Validation

- **Build:** each lazy piece has its own chunk, and the size check passes for every route.
- **Test:** the fallback shows first, the module loads on the trigger, and a failed chunk shows the failed state ([`references/lazy-loading.md`](references/lazy-loading.md) lists the cases).
- **CI job:** the workflow runs the size check and Lighthouse CI with LCP, CLS and TBT as errors.
- **Reported as unverified:** the Lighthouse numbers until CI has run, INP and TTFB until there is field data, and how smooth a screen feels.
