---
name: data-fetching
description: Use when a React component fetches or writes data (Server Component fetch, TanStack Query, Server Actions, Suspense). Triggers "how should this load data". Not for pushed data (realtime).
disable-model-invocation: true
---

# React — Data Access (request/response lane)

Owns the **request/response transport lane**: a component asks for data and gets an answer, or writes and gets an outcome. Data the server pushes (updates, streams, presence) is [`realtime`](../realtime/SKILL.md)'s. A surface often uses both: fetch the initial state here, then hand off to `realtime`, which owns the seam.

The standards are the fe-react rule files `react-data.md`, `react-server.md` and `react.md` (`.claude/rules/fe-react/` in the project, or `frontend/react/skills/rules/` until `/fe-react:rules` installs them); where this skill disagrees with a rule file, the rule file wins.

**Version rule:** read the React and Next majors first, then `cacheComponents` in `next.config`. Next.js 16 is the target; an older one is reported and goes to [`migration`](../migration/SKILL.md). `cacheComponents: true` decides how a read is cached (below). A Vite SPA has no Server Components or Server Actions and uses TanStack Query throughout.

## Situational references

A task that contains the situation in the first column reads the file in the second.

| Situation | Where |
|---|---|
| The project has **no request helper** yet (deadline, `ProblemDetails`, parsing, typed error in one place) | [`references/request-helper.md`](references/request-helper.md) |
| **TanStack Query is being set up**, or a Client Component needs data the server can fetch first | [`references/query-client-and-hydration.md`](references/query-client-and-hydration.md) |
| A page makes **more than one request**, or one region can fail while the rest stays useful | [`references/composing-calls.md`](references/composing-calls.md) |

## The core decision: fetch on the server by default

| Component | Runs where | Reach data how |
|---|---|---|
| **Server Component** (default) | server | **`await` directly** in the body: `fetch` an API, or query the DB or service in-process. Pass the fields the client needs down as props. |
| **Client Component** (`'use client'`) | browser, and once on the server | a **client hook**, TanStack Query against an API, only when the client owns the request |
| **Server Action** (`'use server'`) | server, on invocation | write to the DB or API, then invalidate: the mutation counterpart of a Server Component read |

The server default ships no fetching JS, keeps secrets server-side and avoids a client waterfall. The client owns the request only for a filter that refetches without a navigation, infinite scroll, polling, an optimistic mutation, or a Vite SPA.

Fetch logic lives in a **data module**, so a component names the data function and not the transport: `features/orders/data.ts` for server reads, `features/orders/orders.queries.ts` for client queries. **A data function throws a typed error**; the boundary or the query turns it into the failed state. A read another feature uses is exported from `features/orders/server.ts`, never from `index.ts`, because an index that re-exports a `server-only` module breaks every client importer.

### Server lane

`requestJson` is the project's request helper: it adds the deadline, parses the body with the endpoint's schema and throws `AppError`.

```ts
// src/features/orders/data.ts
import 'server-only';
import { cache } from 'react';
import { env } from '@/lib/env';
import { requestJson } from '@/lib/request-json';
import { getServerToken } from '@/features/auth/server';
import { OrderSchema } from './order.schema';

export const getOrder = cache(async (id: string) => {
  const token = await getServerToken();
  return requestJson(`${env.API_URL}/orders/${encodeURIComponent(id)}`, OrderSchema, {
    headers: { authorization: `Bearer ${token}` },
  });
});
```

React `cache()` runs identical calls once per render, so the page and its `generateMetadata` share one request. `server-only` turns an import from a client file into a build error. Querying the database or a service directly here is preferred over an HTTP hop to your own API. Base URLs and the token come from config and the auth layer ([`project-setup`](../project-setup/SKILL.md)), never a literal.

**State what each read caches.** Next caches no `fetch` by default.

| The read | `cacheComponents: true` | Without it |
|---|---|---|
| Per user, or must be current | no directive; the component sits in a `<Suspense>` | `cache: 'no-store'`; without it a route that reads nothing from the request fetches once, at build |
| The same for everyone | `'use cache'` with `cacheLife` and `cacheTag` | `next: { revalidate: 3600, tags: ['catalog'] }` |

```ts
// src/features/catalog/data.ts
import 'server-only';
import { cacheLife, cacheTag } from 'next/cache';
import { z } from 'zod';
import { env } from '@/lib/env';
import { requestJson } from '@/lib/request-json';

const ProductsSchema = z.array(z.object({ id: z.string(), name: z.string() }));

export async function getCatalog() {
  'use cache';
  cacheLife('hours');
  cacheTag('catalog');
  return requestJson(`${env.API_URL}/products`, ProductsSchema);
}
```

- **A cached function cannot read `cookies()` or `headers()`**, itself or through a helper such as `getServerToken()`. Read the value outside and pass it in; it becomes part of the cache key, so pass an id and never a token.
- **An error loses its class and `status` on the way out of a cached function.** A caller that has to branch on the failure gets a returned value from it, or calls an uncached function.
- Entries live in each server's memory. `'use cache: remote'` shares them when the platform provides a store.

### Client lane — TanStack Query

```ts
// src/features/orders/orders.queries.ts
import { queryOptions } from '@tanstack/react-query';
import { requestJson } from '@/lib/request-json';
import { OrdersSchema, type OrderFilters } from './order.schema';

export const ordersQueries = {
  all: ['orders'] as const,
  list: (filters: OrderFilters) =>
    queryOptions({
      queryKey: [...ordersQueries.all, 'list', filters],
      queryFn: ({ signal }) => {
        const query = new URLSearchParams({ search: filters.search, page: String(filters.page) });
        return requestJson(`/api/orders?${query}`, OrdersSchema, { signal });
      },
    }),
};
```

`useQuery(ordersQueries.list(filters))` reads it, and `invalidateQueries({ queryKey: ordersQueries.all })` refreshes every list. One factory per resource keeps the key and the function together, so a key cannot miss a parameter.

- **Pass `signal` on**: navigating away or changing the key cancels the request. `requestJson` joins it with the deadline; a cancelled request is not a failure and is never rendered or notified.
- **`queryFn` calls a route handler or the API, never a Server Action**: actions run one at a time.
- The client is created **per request on the server and once in the browser**. A module-level client on the server hands one user's data to the next.

### Writes — Server Actions (App Router)

A Server Action is a public endpoint, whoever renders the button, so a check on the page does not protect it. Always in this order: authenticate, parse, authorize this user for this record, write, invalidate, return a typed result.

```ts
// src/features/orders/actions.ts
'use server';
import { updateTag } from 'next/cache';
import { getCurrentUser } from '@/features/auth/server';
import { logger } from '@/lib/logger';
import { CancelOrderSchema, type CancelOrderInput } from './order.schema';
import { ordersRepository } from './repository';

export type CancelOrderResult =
  | { ok: true }
  | { ok: false; code: 'signed-out' | 'invalid' | 'not-found' | 'failed' };

export async function cancelOrder(input: CancelOrderInput): Promise<CancelOrderResult> {
  const user = await getCurrentUser();
  if (!user) return { ok: false, code: 'signed-out' };

  const parsed = CancelOrderSchema.safeParse(input);
  if (!parsed.success) return { ok: false, code: 'invalid' };

  try {
    const order = await ordersRepository.find(parsed.data.orderId);
    if (order?.ownerId !== user.id) return { ok: false, code: 'not-found' };
    await ordersRepository.cancel(order.id);
  } catch (error) {
    logger.error({ error, orderId: parsed.data.orderId }, 'cancel order failed');
    return { ok: false, code: 'failed' };
  }

  updateTag('orders');
  return { ok: true };
}
```

`input` is typed for the honest caller and parsed for the others. Another user's order answers `not-found`, which does not reveal that it exists. `redirect()` works by throwing, so it goes after the `try`.

| After the write | Call |
|---|---|
| The user must see their own change in a cached read | `updateTag(tag)`, in a Server Action only |
| Others may see it a little later (a public list) | `revalidateTag(tag, 'max')`; it does not refresh the screen the user is on |
| The read on screen is not cached | `refresh()` from `next/cache`, in a Server Action only |
| A webhook or route handler must expire it now | `revalidateTag(tag, { expire: 0 })` |

A **form** submitted through an action (field errors, kept values, pending) is [`forms`](../forms/SKILL.md)'s. In a **Vite SPA** a write is a `useMutation` that invalidates the resource's key on success ([`state-management`](../state-management/SKILL.md) has the sample).

## No double-fetch

A Server Component's result travels in the payload, and the browser never repeats that fetch. The double fetch comes back when a Client Component reads the same data in a `useEffect` or an unprimed query. Pass it as props, or prefetch and hydrate ([`references/query-client-and-hydration.md`](references/query-client-and-hydration.md)).

## Streaming slow data with `<Suspense>`

Next streams the fallback first and the content when it is ready. The boundary around it keeps a failure in the region:

```tsx
// src/app/report/page.tsx
export default function ReportPage() {
  return (
    <>
      <ReportHeader />
      <RegionBoundary label="the report">
        <Suspense fallback={<TableSkeleton data-testid="Report.Loading" />}>
          <SlowReport />
        </Suspense>
      </RegionBoundary>
    </>
  );
}
```

`SlowReport` is an async Server Component that awaits its read. `RegionBoundary` is [`error-handling`](../error-handling/SKILL.md)'s. A route's `loading.tsx` is the `<Suspense>` of the whole segment.

**Several calls on one page:** start independent calls together, await only the one the page is meaningless without, and stream each optional one in its own `<Suspense>` with its own failed body. `Promise.all` is only for calls that are critical together: it rejects on the first failure. The recipe is in [`references/composing-calls.md`](references/composing-calls.md).

## Where the types come from

**With an OpenAPI document**, generate the types (`openapi-typescript openapi.json -o src/lib/api.generated.ts`) and hold the schema to them. Types vanish at run time, so the response is still parsed:

```ts
import { z } from 'zod';
import type { components } from '@/lib/api.generated';

type OrderDto = components['schemas']['Order'];

export const OrderSchema = z.object({
  id: z.string(),
  customerEmail: z.string(),
  totalMinor: z.number().int(),
}) satisfies z.ZodType<OrderDto>;
```

A field the schema misses or mistypes now fails `tsc`. CI regenerates the file and fails on a difference. **Without one**, the Zod schema is the type's source: `type Order = z.infer<typeof OrderSchema>`. Never a hand-written interface and a cast.

## Correctness rules

- **A parse failure is an error, not an emptiness.** Catching it into `[]` turns a broken contract into a silent "no records".
- **Never index a route map unchecked** (`routes['read']`), and **assert that no `{placeholder}` is left in a URL template**. A lookup that asks for a literal `{accountId}` and swallows the 404 gives an empty dropdown that nothing reports.
- **A tab that comes back must not show yesterday's data as current.** Keep `refetchOnWindowFocus` and `refetchOnReconnect` on and tune `staleTime`. A surface with no query library refetches on `visibilitychange` and `online`, and shows the stale marker meanwhile ([`error-handling`](../error-handling/SKILL.md)).
- **A slow old answer must never replace a newer one.** A query keyed by every parameter handles it. A hand-written effect fetch aborts in its cleanup:

  ```ts
  useEffect(() => {
    const controller = new AbortController();
    requestJson(`/api/orders?${new URLSearchParams({ search })}`, OrdersSchema, { signal: controller.signal })
      .then((found) => { setOrders(found); setError(null); })
      .catch((failure) => { if (!controller.signal.aborted) setError(toAppError(failure)); });
    return () => controller.abort();
  }, [search]);
  ```

## Logout

Clear what belongs to the user, then leave with a full document load (`<a href>`, not `<Link>`), which drops everything still in memory. `clearUserStorage` removes the persisted keys ([`state-management`](../state-management/SKILL.md)); the service worker's caches are [`installable-offline-app`](../installable-offline-app/SKILL.md)'s.

```ts
// src/lib/clear-user-data.ts
import { getQueryClient } from '@/lib/query-client';
import { clearUserStorage } from '@/lib/safe-storage';

export function clearUserData() {
  getQueryClient().clear();
  clearUserStorage();
}
```

## Validation

Done when every line holds. What a line's test cannot reach is reported as unverified, not looked at in a browser.

- The project's build and typecheck pass. The build proves the `server-only` boundary and, with `cacheComponents`, that every uncached read sits in a `<Suspense>`.
- A test per action: signed out, invalid input, another user's record and a failed write each return their code and write nothing; success calls `updateTag`.
- A test of the data function with a stubbed `fetch`: a `ProblemDetails` body, a drifted body, a missed deadline and a caller's abort.
- A test of the search: the slowest answer first leaves the rows of the current input.
- A test per page with several calls: a failed optional call leaves the page rendered; a failed critical one rejects it.
- A test that logout empties the query cache and the user's keys.
