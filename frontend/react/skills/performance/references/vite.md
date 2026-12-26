# The Vite lane: routes, vendor chunks and reading the bundle

*Deep dive for [`fe-react:performance`](../SKILL.md). Read it when the app is a Vite SPA and a route, a vendor chunk or its bundle size is in question.*

**Contents:**

- Every route but the first is lazy
- Preload a likely route
- When a route's chunk fails
- Vendor chunks
- Reading the bundle
- Headers

## Every route but the first is lazy

Without splitting, the first visit downloads every route. The code below is the same on React Router 8 and 7, both from the `react-router` package. The loaders have a file of their own, because the navigation needs them too and an import from the route table would be circular. `src/route-loaders.ts`:

```ts
export const loadOrdersRoute = () => import('./routes/orders');
export const loadReportsRoute = () => import('./routes/reports');
```

`src/routes.tsx`:

```tsx
import { createBrowserRouter, type RouteObject } from 'react-router';
import { AppShell } from './components/AppShell';
import { RouteError } from './components/RouteError';
import { RouteSkeleton } from './components/RouteSkeleton';
import { loadOrdersRoute, loadReportsRoute } from './route-loaders';
import { HomeRoute } from './routes/home';

export const routes: RouteObject[] = [
  {
    Component: AppShell,
    children: [
      {
        ErrorBoundary: RouteError,
        HydrateFallback: RouteSkeleton,
        children: [
          { index: true, Component: HomeRoute },
          { path: 'orders', lazy: loadOrdersRoute },
          { path: 'reports', lazy: loadReportsRoute },
        ],
      },
    ],
  },
];

export const createAppRouter = () => createBrowserRouter(routes);
```

A lazy route's module exports the names React Router reads: `Component`, and `loader` or `ErrorBoundary` where the route has one. `src/routes/reports.tsx` starts with `export function Component()`.

- **The first route shown is eager.** Lazy, it adds a request before the first paint: the entry must run before the browser learns which chunk it needs. Where most visits start on another route, that one is eager instead.
- **`HydrateFallback` has the size of a route**, because a visitor who opens `/orders` directly sees it first. On a later navigation React Router keeps the old route on screen while the next one loads, so the navigation shows the pending state.
- **`HydrateFallback` and `ErrorBoundary` sit below the shell**, so the navigation stays usable in both cases.
- `lazy` on a route works only in a data router. An app still on `<BrowserRouter>` wraps each route element in `React.lazy` and one `<Suspense>` until it moves.

## Preload a likely route

`src/components/AppNav.tsx`, with `preload` from [`lazy-loading.md`](lazy-loading.md):

```tsx
import { NavLink, useNavigation } from 'react-router';
import { preload } from '@/lib/preload';
import { loadOrdersRoute } from '../route-loaders';

const preloadOrders = preload(loadOrdersRoute);

export function AppNav() {
  const isNavigating = useNavigation().state !== 'idle';

  return (
    <nav aria-label="Main" aria-busy={isNavigating}>
      <NavLink to="/orders" onPointerEnter={preloadOrders} onFocus={preloadOrders} data-testid="App.Nav.Orders">
        Orders
      </NavLink>
    </nav>
  );
}
```

`<Link prefetch>` works in React Router's framework mode only. In a data-router SPA the handlers above are the way.

## When a route's chunk fails

`src/components/RouteError.tsx`, with the reload guard from [`lazy-loading.md`](lazy-loading.md):

```tsx
import { useEffect } from 'react';
import { useRouteError } from 'react-router';
import { isChunkError, reloadOnce } from '@/lib/chunk-error';
import { env } from '@/lib/env';
import { useNotify } from '@/lib/notify';

export function RouteError() {
  const error = useRouteError();
  const notify = useNotify();

  useEffect(() => {
    if (isChunkError(error) && reloadOnce(env.VITE_BUILD_ID)) return;
    notify.error({ code: 'route', message: 'Couldn’t load this page.' });
  }, [error, notify]);

  return (
    <div role="alert" data-testid="App.Route.Error">
      <h1>Couldn’t load this page</h1>
      <p>Reload to get the current version.</p>
      <button type="button" onClick={() => window.location.reload()} data-testid="App.Route.Error.Reload">
        Reload page
      </button>
    </div>
  );
}
```

## Vendor chunks

A vendor chunk makes nothing smaller. It pays when the app deploys often and the libraries in it change rarely: a returning visitor keeps React in the cache while the app's chunk changes. An app that deploys monthly needs none.

`vite.config.ts` for Vite 8, with the manifest that the size check reads:

```ts
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';
import { visualizer } from 'rollup-plugin-visualizer';
import { defineConfig } from 'vite';

export default defineConfig(({ mode }) => ({
  plugins: [
    react(),
    mode === 'analyze' && visualizer({ filename: 'bundle-stats.html', gzipSize: true }),
  ],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  build: {
    manifest: true,
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [{ name: 'react', test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/ }],
        },
      },
    },
  },
}));
```

- **Name the packages. Never match all of `node_modules`**: that also pulls the libraries of lazy routes into the chunk every visit downloads.
- One group is usually enough. Leave the rest to the automatic splitting.
- Vite 7 and older bundle with Rollup: there the setting is `build.rollupOptions.output.manualChunks`.

## Reading the bundle

1. **`pnpm build` prints each chunk with its gzipped size.** The entry and what it imports are the first load; a lazy route has its own line. A heavy library in the entry's chunk means a static import somewhere.
2. **`node scripts/check-bundle-size.mts`** adds the chunks up per route: [`budgets-in-ci.md`](budgets-in-ci.md).
3. **`pnpm exec vite build --mode analyze`** writes `bundle-stats.html`, a treemap for a person. It lies outside `dist`, so it is not deployed; add it to `.gitignore`. The mode also changes which `.env` file is read, so throw that build away.

A library larger than expected: import the function from its own path rather than from a barrel file, then look for a smaller library or the platform (`Intl` for dates and numbers), then make it lazy.

## Headers

| Response | `Cache-Control` | Why |
|---|---|---|
| `index.html` | `no-cache` | it names the current chunks; a stale copy asks for deleted ones |
| `/assets/*` | `public, max-age=31536000, immutable` | the name holds a content hash |
