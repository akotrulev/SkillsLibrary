# The query client and hydration

*Deep dive for [`fe-react:data-fetching`](../SKILL.md). Read it when TanStack Query is being set up, or when a Client Component needs data the server can fetch first.*

## One client per request, one per browser

```ts
// src/lib/query-client.ts
import { environmentManager, QueryClient } from '@tanstack/react-query';
import { isTransient, toAppError } from '@/lib/app-error';

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: (failures, error) => failures < 3 && isTransient(error),
        retryDelay: (attempt, error) =>
          toAppError(error).details.retryAfterMs ?? Math.min(1000 * 2 ** attempt, 30_000),
      },
    },
  });
}

let browserClient: QueryClient | undefined;

export function getQueryClient() {
  if (environmentManager.isServer()) return createQueryClient();
  browserClient ??= createQueryClient();
  return browserClient;
}
```

```tsx
// src/app/providers.tsx
'use client';
import type { ReactNode } from 'react';
import { QueryClientProvider } from '@tanstack/react-query';
import { getQueryClient } from '@/lib/query-client';

export function Providers({ children }: { children: ReactNode }) {
  return <QueryClientProvider client={getQueryClient()}>{children}</QueryClientProvider>;
}
```

- On the server every call makes a new client, so no request sees another user's cache. In the browser there is one; recreating it on a render would drop the cache.
- `staleTime` stays above zero, or the browser refetches at once what the server just sent.
- **A Vite SPA** keeps `createQueryClient` and calls it once at module level: its server renders nothing.

## Prefetch on the server, hydrate in the client

Use it when the client owns the request afterwards (filters, polling, optimistic updates) and the first paint should have data. When nothing refetches, pass props instead.

```tsx
// src/app/orders/page.tsx
import { Suspense } from 'react';
import { dehydrate, HydrationBoundary } from '@tanstack/react-query';
import { getOrders } from '@/features/orders/server';
import { OrderFiltersSchema, OrdersRegion, ordersQueries } from '@/features/orders';
import { getQueryClient } from '@/lib/query-client';

export default function OrdersPage({ searchParams }: PageProps<'/orders'>) {
  return (
    <Suspense fallback={<p data-testid="Orders.Loading">Loading orders…</p>}>
      <PrefetchedOrders searchParams={searchParams} />
    </Suspense>
  );
}

async function PrefetchedOrders({ searchParams }: Pick<PageProps<'/orders'>, 'searchParams'>) {
  const filters = OrderFiltersSchema.parse(await searchParams);
  const queryClient = getQueryClient();
  await queryClient
    .query({ ...ordersQueries.list(filters), queryFn: () => getOrders(filters) })
    .catch(() => undefined);

  return (
    <HydrationBoundary state={dehydrate(queryClient)}>
      <OrdersRegion filters={filters} />
    </HydrationBoundary>
  );
}
```

`OrdersRegion` is a Client Component that calls `useQuery(ordersQueries.list(filters))` and finds the data there.

- **The same key, another function.** The factory's `queryFn` calls a relative URL, which has no host on the server, so the prefetch replaces it with the data module's read. Both return the same schema's type.
- **A failed prefetch is swallowed on purpose.** It is not in the dehydrated state, so the browser asks again and the region shows its own failed state. The request helper has logged an HTTP failure.
- **Do not also render the prefetched result on the server** (a count in the header). After the first refetch in the browser the two disagree.
- `queryClient.query()` is the current v5 call. `prefetchQuery` and `fetchQuery` are deprecated in its favour and still work; an older v5 has only those.
- The route handler behind `/api/orders` follows `react-server.md`: it authenticates, and answers a missing session with a 401 in JSON.
