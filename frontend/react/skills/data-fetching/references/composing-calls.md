# Composing several calls

*Deep dive for [`fe-react:data-fetching`](../SKILL.md). Read it when a page makes more than one request, or when one region of a route can fail while the rest stays useful.*

**Contents:**

- Critical or optional
- Dependent calls
- Failure scope in Server Components
- Tests it needs

## Critical or optional

Classify every call before writing the page. **Critical**: the page is meaningless without it (the order you are viewing). **Optional**: it enriches (suggestions, a badge, an activity feed). Critical calls decide the page; an optional one decides only its own region.

Wrong: `Promise.all` rejects on the first failure, so a dead suggestions service takes the order page down.

```ts
const [order, recommendations] = await Promise.all([getOrder(id), getRecommendations(id)]);
```

Also wrong: awaiting the critical call and then the optional one. The second starts only when the first has answered, and the page waits for both.

Right: both start together, only the critical one is awaited, and the optional one streams.

```ts
// src/lib/settle.ts
import { logger } from '@/lib/logger';

export type Settled<T> = { ok: true; value: T } | { ok: false };

export function settle<T>(call: Promise<T>, name: string): Promise<Settled<T>> {
  return call.then(
    (value) => ({ ok: true, value }),
    (error: unknown) => {
      logger.warn({ error, call: name }, 'optional call failed');
      return { ok: false };
    },
  );
}
```

```tsx
// src/app/orders/[id]/page.tsx
import { Suspense } from 'react';
import { getOrder, getRecommendations } from '@/features/orders/server';
import { OrderDetail, RecommendationList, type Order } from '@/features/orders';
import { RegionFailed } from '@/components/RegionFailed';
import { settle, type Settled } from '@/lib/settle';

export default async function OrderPage({ params }: PageProps<'/orders/[id]'>) {
  const { id } = await params;
  const recommendations = settle(getRecommendations(id), 'recommendations');
  const order = await getOrder(id);

  return (
    <>
      <OrderDetail order={order} />
      <Suspense fallback={<p data-testid="Recommendations.Loading">Loading suggestions…</p>}>
        <Recommendations pending={recommendations} />
      </Suspense>
    </>
  );
}

async function Recommendations({ pending }: { pending: Promise<Settled<Order[]>> }) {
  const result = await pending;
  if (!result.ok) return <RegionFailed label="suggestions" />;
  return <RecommendationList orders={result.value} />;
}
```

- **The optional call settles its own error the moment it starts.** If `getOrder` throws first, nothing awaits the other promise, and a bare rejection becomes an unhandled one.
- **It is still reported.** `settle` logs it, because a section that disappears silently stays gone for a month.
- **Under `cacheComponents` the route needs a `loading.tsx`**, or a `<Suspense>` above the critical read: `await params` and an uncached read outside one fail the build.
- `Promise.all` is right for calls that are critical together, and it is what makes them parallel.

The failed body offers a retry that asks the server again:

```tsx
// src/components/RegionFailed.tsx
'use client';
import { useTransition } from 'react';
import { useRouter } from 'next/navigation';

export function RegionFailed({ label }: { label: string }) {
  const router = useRouter();
  const [retrying, startTransition] = useTransition();
  return (
    <div role="alert" data-testid="RegionFailed">
      <p>Couldn’t load {label}.</p>
      <button type="button" disabled={retrying} data-testid="RegionFailed.Retry"
        onClick={() => startTransition(() => router.refresh())}>Try again</button>
    </div>
  );
}
```

## Dependent calls

- Gate query B on A's result (`enabled: a.data !== undefined`), so it never fires with `undefined`.
- Resolve the gate to a state. If A failed, B is *unavailable because A failed*, not a skeleton that never ends.
- **Render partial success**: two of three sections answering means two show data and one its failed body.

## Failure scope in Server Components

A throw in a Server Component goes to the segment's `error.tsx`, which replaces the whole route, search bar and filters included. The default therefore breaks the failure-scoping rule, so scope it:

- Put a read that can fail in **its own async Server Component**, inside a region boundary and a `<Suspense>`: the fallback, the content and the failure all land in that region. `RegionBoundary` is in [`error-handling`](../../error-handling/SKILL.md).
- Use `settle` where the call must start before its region renders, as above; let the component throw into the boundary where it need not. The data function throws either way.
- A **Server Action** returns `{ ok: false, code }` for an expected failure. A thrown one reaches the client as a generic error with no code and no field.

## Tests it needs

- Hold `getOrder` open and assert that `getRecommendations` was already called.
- Reject both, and assert that the page rejects with the critical error and that nothing was unhandled.
- Render each region with a failed result, and assert its failed body and its retry.
