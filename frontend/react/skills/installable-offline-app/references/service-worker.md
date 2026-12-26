# The service worker, for Next.js and for Vite

*Deep dive for [`fe-react:pwa`](../SKILL.md). Read it when you add a worker or change what one stores.*

**Contents:**

- The cache rule, for both lanes
- Next.js
- The update prompt
- Vite
- Clearing at logout
- Tests

## The cache rule, for both lanes

```ts
// src/worker/cache-rules.ts
const PUBLIC_DATA = ['/api/catalog'];

export function isPublicData(pathname: string): boolean {
  return PUBLIC_DATA.some((path) => pathname === path || pathname.startsWith(`${path}/`));
}

/** The server has to call a response public. Silence means it may belong to one user. */
export function isStorable(request: Request, response: Response): boolean {
  const directives = (response.headers.get('cache-control') ?? '').split(',').map((directive) => directive.trim().toLowerCase());
  return response.status === 200 && !request.headers.has('authorization') && directives.includes('public');
}
```

A worker does not see the request's cookies, so it cannot tell a signed-in request by looking. That is why the server's header decides.

## Next.js

`pnpm add serwist @serwist/next` and `pnpm add -D @serwist/cli esbuild`. The worker is built **after** `next build`, by its own command, so it works with Turbopack:

```json
{ "scripts": { "build": "next build && serwist build serwist.config.mjs", "typecheck": "tsc --noEmit && tsc --noEmit -p src/worker" } }
```

```js
// serwist.config.mjs
import { serwist } from '@serwist/next/config';

export default serwist({
  swSrc: 'src/worker/sw.ts',
  swDest: 'public/sw.js',
  precachePrerendered: false,
  globPatterns: ['.next/static/**/*.{js,css,woff2}', 'public/**/*', '.next/server/app/offline.html'],
});
```

`precachePrerendered` is `true` by default and would fetch every static page at install. The proxy answers the private ones with a redirect, and the worker would store the sign-in page under their names. The one page it needs is listed.

```ts
// src/worker/sw.ts
import { ExpirationPlugin, NetworkFirst, NetworkOnly, Serwist, type PrecacheEntry } from 'serwist';
import { isPublicData, isStorable } from './cache-rules';

declare const self: ServiceWorkerGlobalScope & { __SW_MANIFEST: (PrecacheEntry | string)[] | undefined };

const publicData = new NetworkFirst({
  cacheName: 'public-data',
  networkTimeoutSeconds: 3,
  plugins: [
    { cacheWillUpdate: ({ request, response }) => Promise.resolve(isStorable(request, response) ? response : null) },
    new ExpirationPlugin({ maxEntries: 50, maxAgeSeconds: 24 * 60 * 60 }),
  ],
});

new Serwist({
  precacheEntries: self.__SW_MANIFEST,
  skipWaiting: false,
  clientsClaim: true,
  runtimeCaching: [
    { matcher: ({ request }) => request.mode === 'navigate', handler: new NetworkOnly() },
    { matcher: ({ url, sameOrigin }) => sameOrigin && isPublicData(url.pathname), handler: publicData },
  ],
  fallbacks: { entries: [{ url: '/offline', matcher: ({ request }) => request.destination === 'document' }] },
}).addEventListeners();
```

```json
// src/worker/tsconfig.json
{
  "extends": "../../tsconfig.json",
  "compilerOptions": { "lib": ["esnext", "webworker"], "types": [], "plugins": [], "incremental": false },
  "include": ["./**/*.ts"],
  "exclude": []
}
```

- **The worker has its own `tsconfig.json`, and the app's one excludes `src/worker`.** Serwist's samples put `/// <reference lib="webworker" />` in the worker file. In a project that also holds the app, that line replaces the DOM types everywhere and `HTMLElement` and `localStorage` stop compiling.
- **`src/app/offline/page.tsx` is a static page** with a sentence, no data, and `<a href="">Try again</a>`, which asks for the address the user wanted. With locales the page is under `[locale]`: list `.next/server/app/en/offline.html` and use `/en/offline`.
- **In `src/proxy.ts`, add `sw.js` and the icons to the matcher's exclusions and `/offline` to the public paths.** `public/sw.js` is build output: git ignores it.
- **`@serwist/turbopack`** builds the worker in a route instead. With `cacheComponents` that route is not prerendered, so each server bundles the worker with esbuild when a browser asks for it. Prefer the build step above.

```tsx
// src/components/OfflineSupport.tsx
'use client';
import type { ReactNode } from 'react';
import { SerwistProvider } from '@serwist/next/react';
import { UpdatePrompt } from './UpdatePrompt';

export function OfflineSupport({ children }: { children: ReactNode }) {
  return (
    <SerwistProvider
      swUrl="/sw.js"
      disable={process.env.NODE_ENV === 'development'}
      cacheOnNavigation={false}
      reloadOnOnline={false}
    >
      {children}
      <UpdatePrompt />
    </SerwistProvider>
  );
}
```

Both `false` values matter. `cacheOnNavigation` asks the worker to store each page the user opens, and `reloadOnOnline` reloads the page when the connection returns, with whatever was typed in it.

## The update prompt

```tsx
// src/components/UpdatePrompt.tsx
'use client';
import { useEffect, useState } from 'react';
import { useSerwist } from '@serwist/next/react';

export function UpdatePrompt() {
  const { serwist } = useSerwist();
  const [isWaiting, setIsWaiting] = useState(false);

  useEffect(() => {
    if (!serwist) return;
    const show = () => setIsWaiting(true);
    serwist.addEventListener('waiting', show);
    return () => serwist.removeEventListener('waiting', show);
  }, [serwist]);

  if (!serwist || !isWaiting) return null;

  const update = () => {
    serwist.addEventListener('controlling', () => window.location.reload());
    serwist.messageSkipWaiting();
  };

  return (
    <div role="status" data-testid="Update.Prompt">
      <p>A new version is available. Save your work, then reload.</p>
      <button type="button" data-testid="Update.Reload" onClick={update}>Reload</button>
    </div>
  );
}
```

The reload waits for `controlling`: reloading earlier would load the old version again.

## Vite

`pnpm add -D vite-plugin-pwa`. The same rule goes into the plugin's options:

```ts
// vite.config.ts
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';
import { VitePWA } from 'vite-plugin-pwa';

export default defineConfig({
  plugins: [
    react(),
    VitePWA({
      registerType: 'prompt',
      manifest: { name: 'Contoso Field Ops', short_name: 'FieldOps', theme_color: '#0b5cff', icons: [] },
      workbox: {
        navigateFallbackDenylist: [/^\/api\//],
        runtimeCaching: [
          {
            urlPattern: ({ url, sameOrigin }) => sameOrigin && url.pathname.startsWith('/api/catalog/'),
            handler: 'NetworkFirst',
            options: {
              cacheName: 'public-data',
              networkTimeoutSeconds: 3,
              expiration: { maxEntries: 50, maxAgeSeconds: 24 * 60 * 60 },
              cacheableResponse: { statuses: [200], headers: { 'X-Public-Data': '1' } },
            },
          },
        ],
      },
    }),
  ],
});
```

- **The generated worker compares headers whole**, so it cannot look for `public` inside `Cache-Control`. The API sends a header of its own on public data. An app that wants the function above uses `strategies: 'injectManifest'` with the Serwist worker file's rules.
- **`urlPattern` is copied into the worker as text.** It must not use a variable or an import from the config file.
- The update prompt uses the plugin's hook:

```tsx
// src/components/UpdatePrompt.vite.tsx
import { useRegisterSW } from 'virtual:pwa-register/react';

export function UpdatePrompt() {
  const { needRefresh: [isWaiting], updateServiceWorker } = useRegisterSW();
  if (!isWaiting) return null;

  return (
    <div role="status" data-testid="Update.Prompt">
      <p>A new version is available. Save your work, then reload.</p>
      <button type="button" data-testid="Update.Reload" onClick={() => void updateServiceWorker(true)}>Reload</button>
    </div>
  );
}
```

Add `vite-plugin-pwa/react` to `types` in `tsconfig.app.json` for the virtual module.

## Clearing at logout

```ts
// src/lib/clear-worker-caches.ts
/** Deletes what the worker stored while the app ran. The precache holds only the app's own files and stays. */
export async function clearWorkerCaches(): Promise<void> {
  if (!('caches' in globalThis)) return;

  const names = await caches.keys();
  await Promise.all(names.filter((name) => !name.includes('-precache-')).map((name) => caches.delete(name)));
}
```

Nothing personal should be in there. The call is for the day a rule is wrong, and it also removes what an older worker with `defaultCache` left behind.

## Tests

```ts
// src/worker/cache-rules.test.ts
import { expect, test } from 'vitest';
import { isPublicData, isStorable } from './cache-rules';

const REQUEST = new Request('https://app.example/api/catalog');

function answer(cacheControl: string, status = 200) {
  return new Response('{}', { status, headers: { 'cache-control': cacheControl } });
}

test('Should_Store_When_TheServerCallsItPublic', () => {
  expect(isStorable(REQUEST, answer('public, max-age=60'))).toBe(true);
});

test.each(['private, max-age=60', 'no-store', 'max-age=60', ''])('Should_NotStore_When_CacheControlIs%j', (cacheControl) => {
  expect(isStorable(REQUEST, answer(cacheControl))).toBe(false);
});

test('Should_NotStore_When_TheCallFailed', () => {
  expect(isStorable(REQUEST, answer('public', 500))).toBe(false);
});

test('Should_NotStore_When_TheRequestCarriesAToken', () => {
  const request = new Request(REQUEST, { headers: { authorization: 'Bearer abc' } });

  expect(isStorable(request, answer('public'))).toBe(false);
});

test.each([
  { path: '/api/catalog', expected: true },
  { path: '/api/catalog/mugs', expected: true },
  { path: '/api/catalog-drafts', expected: false },
  { path: '/api/orders', expected: false },
])('Should_Answer$expected_When_ThePathIs$path', ({ path, expected }) => {
  expect(isPublicData(path)).toBe(expected);
});
```

```ts
// src/lib/clear-worker-caches.test.ts
import { afterEach, expect, test, vi } from 'vitest';
import { clearWorkerCaches } from './clear-worker-caches';

afterEach(() => vi.unstubAllGlobals());

test('Should_KeepOnlyThePrecache_When_TheUserSignsOut', async () => {
  const names = new Set(['serwist-precache-v2-https://app.example/', 'public-data', 'apis']);
  vi.stubGlobal('caches', {
    keys: () => Promise.resolve([...names]),
    delete: (name: string) => Promise.resolve(names.delete(name)),
  });

  await clearWorkerCaches();

  expect([...names]).toEqual(['serwist-precache-v2-https://app.example/']);
});

test('Should_DoNothing_When_TheBrowserHasNoCacheStorage', async () => {
  await expect(clearWorkerCaches()).resolves.toBeUndefined();
});
```

```tsx
// src/lib/use-online.test.tsx
import { act, render, screen } from '@testing-library/react';
import { renderToString } from 'react-dom/server';
import { afterEach, expect, test, vi } from 'vitest';
import { useOnline } from './use-online';

function Banner() {
  return <p>online: {String(useOnline())}</p>;
}

function goTo(state: 'online' | 'offline') {
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(state === 'online');
  act(() => {
    window.dispatchEvent(new Event(state));
  });
}

afterEach(() => vi.restoreAllMocks());

test('Should_FollowTheConnection_When_ItDropsAndReturns', () => {
  render(<Banner />);

  goTo('offline');
  expect(screen.getByText('online: false')).toBeInTheDocument();

  goTo('online');
  expect(screen.getByText('online: true')).toBeInTheDocument();
});

test('Should_AssumeOnline_When_RenderedOnTheServer', () => {
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);

  expect(renderToString(<Banner />)).toContain('true');
});
```

```tsx
// src/components/UpdatePrompt.test.tsx
import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { UpdatePrompt } from './UpdatePrompt';

const worker = Object.assign(new EventTarget(), { messageSkipWaiting: vi.fn() });
vi.mock('@serwist/next/react', () => ({ useSerwist: () => ({ serwist: worker }) }));

test('Should_LetTheNewVersionTakeOver_When_TheUserAgrees', async () => {
  render(<UpdatePrompt />);
  expect(screen.queryByTestId('Update.Prompt')).not.toBeInTheDocument();

  act(() => {
    worker.dispatchEvent(new Event('waiting'));
  });
  expect(worker.messageSkipWaiting).not.toHaveBeenCalled();

  await userEvent.click(screen.getByRole('button', { name: 'Reload' }));
  expect(worker.messageSkipWaiting).toHaveBeenCalledOnce();
});
```

Checked on 2026-12-26 with Next.js 16.5.3 (Turbopack, `cacheComponents`), Serwist 9.6 and `vite-plugin-pwa` on Vite 8.4: both build their worker. No worker was run in a browser.
