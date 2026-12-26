# Lazy loading, one sample per row

*Deep dive for [`fe-react:performance`](../SKILL.md). Read it when a decision in that skill's lazy-loading table is written as code.*

**Contents:**

- Where the two lanes differ
- A heavy widget below the fold
- A heavy modal, tab or drawer body
- A library used only in a handler
- A widget that touches window
- Translations
- The boundary for a chunk that fails
- What the tests assert

A route needs no code on Next.js, where the router splits it. In a Vite SPA it is a `lazy` route object: [`vite.md`](vite.md).

## Where the two lanes differ

| | Next.js | Vite |
|---|---|---|
| Lazy component | `dynamic(() => import('./X').then((m) => m.X), { loading })` | `lazy(() => import('./X').then((m) => ({ default: m.X })))` inside `<Suspense fallback>` |
| Where it is declared | in a `'use client'` file, always | anywhere, at module level |
| Build id for the reload guard | `NEXT_PUBLIC_BUILD_ID` | `VITE_BUILD_ID` |

**`dynamic()` in a Server Component does not split a Client Component.** The build then puts its chunk into the route's first load, and a visibility wrapper around it saves nothing. Keep the `dynamic()` call and the wrapper in one client file, as below.

## A heavy widget below the fold

The wrapper, for both lanes. `src/components/WhenVisible.tsx`:

```tsx
'use client';

import { useEffect, useRef, useState, type ReactNode } from 'react';

type WhenVisibleProps = {
  fallback: ReactNode;
  children: ReactNode;
};

/** Mounts `children` once the region is within 300px of the viewport, and keeps them mounted. */
export function WhenVisible({ fallback, children }: WhenVisibleProps) {
  const region = useRef<HTMLDivElement>(null);
  const [isNear, setIsNear] = useState(false);

  useEffect(() => {
    const element = region.current;
    if (isNear || !element) return;

    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) setIsNear(true);
      },
      { rootMargin: '300px 0px' },
    );
    observer.observe(element);
    return () => observer.disconnect();
  }, [isNear]);

  return <div ref={region}>{isNear ? children : fallback}</div>;
}
```

Next.js, `src/features/dashboard/RevenuePanel.tsx`:

```tsx
'use client';

import dynamic from 'next/dynamic';
import { LazyBoundary } from '@/components/LazyBoundary';
import { WhenVisible } from '@/components/WhenVisible';
import type { RevenuePoint } from './types';

const RevenueChart = dynamic(() => import('./RevenueChart').then((module) => module.RevenueChart), {
  loading: () => <RevenueChartSkeleton />,
});

function RevenueChartSkeleton() {
  return <div className="h-80 w-full animate-pulse rounded-md bg-muted" data-testid="Dashboard.Revenue.Loading" />;
}

export function RevenuePanel({ points }: { points: RevenuePoint[] }) {
  return (
    <section aria-labelledby="revenue-title" data-testid="Dashboard.Revenue">
      <h2 id="revenue-title">Revenue</h2>
      <LazyBoundary name="the revenue chart" testId="Dashboard.Revenue">
        <WhenVisible fallback={<RevenueChartSkeleton />}>
          <RevenueChart points={points} />
        </WhenVisible>
      </LazyBoundary>
    </section>
  );
}
```

Vite, the same file. Only the lazy component and its fallback change:

```tsx
import { lazy, Suspense } from 'react';
import { LazyBoundary } from '@/components/LazyBoundary';
import { WhenVisible } from '@/components/WhenVisible';
import type { RevenuePoint } from './types';

const RevenueChart = lazy(() => import('./RevenueChart').then((module) => ({ default: module.RevenueChart })));

function RevenueChartSkeleton() {
  return <div className="h-80 w-full animate-pulse rounded-md bg-muted" data-testid="Dashboard.Revenue.Loading" />;
}

export function RevenuePanel({ points }: { points: RevenuePoint[] }) {
  return (
    <section aria-labelledby="revenue-title" data-testid="Dashboard.Revenue">
      <h2 id="revenue-title">Revenue</h2>
      <LazyBoundary name="the revenue chart" testId="Dashboard.Revenue">
        <WhenVisible fallback={<RevenueChartSkeleton />}>
          <Suspense fallback={<RevenueChartSkeleton />}>
            <RevenueChart points={points} />
          </Suspense>
        </WhenVisible>
      </LazyBoundary>
    </section>
  );
}
```

- **The fallback has the final size.** One skeleton serves both waits (not near yet, and still downloading), so nothing below it moves.
- **Decide "below the fold" on the smallest screen and on the largest.** A region that is above the fold on either one may hold the largest element there, and waiting for the wrapper delays LCP. Import it normally.
- **The heading, summary and figures stay outside the wrapper**: they are in the server HTML, readable without the chart and by a crawler.

## A heavy modal, tab or drawer body

The dialog's frame is light and opens at once. Its body loads on open, and the download starts when the pointer or the focus reaches the button. `src/lib/preload.ts`:

```ts
/** Starts a dynamic import early. A failure is dropped here because the same import runs again on use, inside a boundary. */
export function preload(load: () => Promise<unknown>): () => void {
  return () => {
    load().catch(() => undefined);
  };
}
```

`src/features/invoices/EditNotesButton.tsx`:

```tsx
'use client';

import dynamic from 'next/dynamic';
import { useState } from 'react';
import { LazyBoundary } from '@/components/LazyBoundary';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogTitle } from '@/components/ui/dialog';
import { preload } from '@/lib/preload';

const loadNotesEditor = () => import('./NotesEditor').then((module) => module.NotesEditor);
const preloadNotesEditor = preload(loadNotesEditor);
const NotesEditor = dynamic(loadNotesEditor, {
  loading: () => <div className="h-96 animate-pulse rounded-md bg-muted" data-testid="Invoice.Notes.Loading" />,
});

export function EditNotesButton({ invoiceId }: { invoiceId: string }) {
  const [isOpen, setIsOpen] = useState(false);

  return (
    <>
      <Button
        onPointerEnter={preloadNotesEditor}
        onFocus={preloadNotesEditor}
        onClick={() => setIsOpen(true)}
        data-testid="Invoice.Notes.Edit"
      >
        Edit notes
      </Button>
      <Dialog open={isOpen} onOpenChange={setIsOpen}>
        <DialogContent data-testid="Invoice.Notes.Dialog">
          <DialogTitle>Invoice notes</DialogTitle>
          <LazyBoundary name="the editor" testId="Invoice.Notes">
            {isOpen && <NotesEditor invoiceId={invoiceId} />}
          </LazyBoundary>
        </DialogContent>
      </Dialog>
    </>
  );
}
```

- **One loader function** feeds both the preload and `dynamic()`, so the preload warms the module that opens.
- **`onFocus` is there for keyboard users**, who never fire a pointer event.
- **`{isOpen && …}` stays** even where the library unmounts closed content: rendered while closed, the body downloads on every visit.
- It renders only after a click, so it is not part of the server render and needs no `ssr: false`.
- Opened by most visitors? Then keep it in a hidden `<Activity>`, which downloads it on every visit after hydration.

## A library used only in a handler

`src/features/orders/ExportOrdersButton.tsx`, the same on both lanes. `orders-workbook.ts` is the only file that imports the spreadsheet library:

```tsx
'use client';

import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { useNotify } from '@/lib/notify';
import type { Order } from './types';

export function ExportOrdersButton({ orders }: { orders: Order[] }) {
  const notify = useNotify();
  const [isExporting, setIsExporting] = useState(false);

  async function handleExport() {
    setIsExporting(true);
    try {
      const { downloadOrdersWorkbook } = await import('./orders-workbook');
      await downloadOrdersWorkbook(orders);
    } catch {
      notify.error({ code: 'orders-export', message: 'Couldn’t export the orders. Reload the page and try again.' });
    } finally {
      setIsExporting(false);
    }
  }

  return (
    <Button disabled={isExporting} onClick={handleExport} data-testid="Orders.Export">
      {isExporting ? 'Exporting…' : 'Export to Excel'}
    </Button>
  );
}
```

An error boundary does not catch a rejected `import()` in a handler. The `catch` is what tells the user.

## A widget that touches window

`src/features/stores/StoreMap.tsx`, for a library that reads `window` when it is imported:

```tsx
'use client';

import dynamic from 'next/dynamic';
import { LazyBoundary } from '@/components/LazyBoundary';
import type { Store } from './types';

const StoreMapCanvas = dynamic(() => import('./StoreMapCanvas').then((module) => module.StoreMapCanvas), {
  ssr: false,
  loading: () => <div className="h-96 animate-pulse rounded-md bg-muted" data-testid="Stores.Map.Loading" />,
});

export function StoreMap({ stores }: { stores: Store[] }) {
  return (
    <LazyBoundary name="the map" testId="Stores.Map">
      <StoreMapCanvas stores={stores} />
    </LazyBoundary>
  );
}
```

`src/app/stores/page.tsx` stays a Server Component and renders the client file:

```tsx
import { getStores } from '@/features/stores/server';
import { StoreMap } from '@/features/stores/StoreMap';

export default async function StoresPage() {
  const stores = await getStores();

  return (
    <main>
      <h1>Stores</h1>
      <StoreMap stores={stores} />
    </main>
  );
}
```

- `ssr: false` in `page.tsx` itself fails the build: "`ssr: false` is not allowed with `next/dynamic` in Server Components".
- The visitor and the crawler get only the fallback in the HTML, so the store list itself belongs outside the map.
- When only the component's own first render needs the browser, and its code may ship with the route, use `use(browser())` from `react-dom` inside `<Suspense>` (React 19.3) instead: it skips the server render without a separate download.
- A Vite SPA renders only in the browser, so this row does not apply there.

## Translations

`src/i18n/load-messages.ts`, for both lanes. Each `import()` has a literal path, so each locale is its own chunk:

```ts
const catalogs = {
  en: () => import('../../messages/en.json'),
  de: () => import('../../messages/de.json'),
};

export type Locale = keyof typeof catalogs;

export async function loadMessages(locale: Locale) {
  const catalog = await catalogs[locale]();
  return catalog.default;
}
```

On Next.js the server loads the catalog, and the client provider receives only the namespaces its components use, because the messages are serialized into the page. The provider belongs to [`languages`](../../languages/SKILL.md).

## The boundary for a chunk that fails

A deploy can delete the chunk an open tab is about to ask for. `src/lib/chunk-error.ts`:

```ts
const RELOADED_BUILD = 'chunk-error.reloaded-build';
const CHUNK_MESSAGE =
  /dynamically imported module|Importing a module script failed|Unable to preload CSS/i;

export function isChunkError(error: unknown): boolean {
  return error instanceof Error && (error.name === 'ChunkLoadError' || CHUNK_MESSAGE.test(error.message));
}

/** Reloads at most once per build. Returns false when it did not reload, so the caller shows the failed state. */
export function reloadOnce(buildId: string, reload = () => window.location.reload()): boolean {
  try {
    if (sessionStorage.getItem(RELOADED_BUILD) === buildId) return false;
    sessionStorage.setItem(RELOADED_BUILD, buildId);
  } catch {
    return false;
  }
  reload();
  return true;
}
```

`src/components/LazyBoundary.tsx`. `env` is the project's parsed environment module and `useNotify` its notification hook; on Vite read `VITE_BUILD_ID`:

```tsx
'use client';

import type { ReactNode } from 'react';
import { ErrorBoundary } from 'react-error-boundary';
import { env } from '@/lib/env';
import { isChunkError, reloadOnce } from '@/lib/chunk-error';
import { useNotify } from '@/lib/notify';

type LazyBoundaryProps = {
  name: string;
  testId: string;
  hasUnsavedWork?: boolean;
  children: ReactNode;
};

export function LazyBoundary({ name, testId, hasUnsavedWork = false, children }: LazyBoundaryProps) {
  const notify = useNotify();
  const message = `Couldn’t load ${name}.`;

  function handleError(error: unknown) {
    if (isChunkError(error) && !hasUnsavedWork && reloadOnce(env.NEXT_PUBLIC_BUILD_ID)) return;
    notify.error({ code: 'lazy-region', message });
  }

  return (
    <ErrorBoundary
      onError={handleError}
      fallback={
        <div role="alert" data-testid={`${testId}.Error`}>
          <p>{message} Reload the page to get the current version.</p>
          <button type="button" onClick={() => window.location.reload()} data-testid={`${testId}.Error.Reload`}>
            Reload page
          </button>
        </div>
      }
    >
      {children}
    </ErrorBoundary>
  );
}
```

- **"Try again" must reload the page.** `React.lazy` keeps a rejected import, so resetting the boundary throws the same error again.
- **The guard stores the build id, not a flag.** The page reloads at most once per build, and the next deploy gets its own reload. Set the id from the commit in CI; without it every build shares one value and a tab reloads only once in its life.
- **Pass `hasUnsavedWork` when a form on the page is dirty.** The user then chooses when to reload.
- The rules for version skew as a whole, `deploymentId` included, are in [`error-handling`](../../error-handling/SKILL.md).

## What the tests assert

Each of these is a component test in jsdom, with `IntersectionObserver` stubbed:

- the fallback is shown and the lazy module is not imported until the region is near;
- focus on the button imports the body once, and opening it does not import it again;
- the first chunk error reloads and does not notify; the second shows the failed state and notifies;
- a chunk error with unsaved work never reloads;
- a failed export notifies and enables the button again.
