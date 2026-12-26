---
name: state-management
description: Use when React state lives in the wrong place (lifted state, Context, Zustand, Redux Toolkit, server vs client state). Triggers "where should this state live". Not for forms (forms).
disable-model-invocation: true
---

# React — State Management

Picks the right state primitive for the job. House style: **local first, lift only when shared, Context for cross-cutting non-frequent client state, TanStack Query (or RSC/Server Actions) for server state, Zustand for global client state when needed, Redux Toolkit only when the team's already on it.** React 19 + TypeScript strict; Next.js App Router primary (RSC changes *where* state lives), Vite SPA fallback. On React 18, `use(Context)` is `useContext(Context)` and `<Context value>` is `<Context.Provider value>`.

## Inputs needed

1. **What kind of state**: server data (fetched from API), UI state (toggles, modals, focus), session state (current user, theme), form state, URL-derivable state
2. **Sharing scope**: one component, one screen, one feature, app-wide
3. **Mutation pattern**: rarely changed, edited frequently, optimistic updates needed
4. **Persistence**: in-memory, sessionStorage, localStorage, URL, cookie
5. **Framework**: Next.js App Router (RSC implications) or Vite SPA

## Decision tree

```
Is this server data (fetched from an API / DB)?
  ├─ yes → In an RSC route? fetch in the Server Component; mutate with a Server Action.
  │        Need it in a Client Component (caching, refetch, optimistic)? → TanStack Query.
  │        Never put server state in a global client store.
  └─ no  ↓
Can it be derived from the URL (filter, page, tab, selected id)?
  ├─ yes → the URL is the state — useSearchParams. Shareable + back-button works.
  └─ no  ↓
Is the state used by only one component?
  ├─ yes → useState / useReducer in that component
  └─ no  ↓
Is it a parent + a few children?
  ├─ yes → lift to the parent + prop passing. Two levels is fine.
  └─ no  ↓
Is it cross-cutting (theme, user, feature flags)?
  ├─ yes → React Context + a consumer hook
  └─ no  ↓
Changed frequently or by many disconnected components?
  ├─ yes → Zustand (or Redux Toolkit if already adopted)
  └─ no  → Context is still fine
```

## Server state vs client state — the #1 lesson

```
Server state           Client state
─────────────────────  ──────────────────────────
Lives in the API/DB    Lives in the browser
Async                  Sync
Shared with others     Single user
Stale unless refreshed Always current
Needs caching          Doesn't need caching
```

**Don't store server data in Redux / Zustand / Context.** That re-invents caching, refetch and invalidation. On the App Router, the *first* answer for server state is **not a client library at all**: fetch in a Server Component and pass props; mutate with a Server Action that invalidates the read. Reach for TanStack Query when a **Client Component** needs client-side caching/refetch/optimism. [`data-fetching`](../data-fetching/SKILL.md) owns the fetch mechanics; this skill owns *which bucket the state belongs in*.

```ts
// src/features/orders/useCreateOrder.ts
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { requestJson } from '@/lib/request-json';
import { OrderSchema, type CreateOrderInput } from './order.schema';
import { ordersQueries } from './orders.queries';

export function useCreateOrder() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (order: CreateOrderInput) =>
      requestJson('/api/orders', OrderSchema, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify(order),
      }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ordersQueries.all }),
  });
}
```

The matching read, its key factory and the request helper are in `data-fetching`. The new order never passes through a client store: the list is invalidated and refetched.

## useState / useReducer

The default. `useState` for one or two scalars; `useReducer` when state has multiple related fields with non-trivial transitions — it makes the transitions explicit and discoverable:

```tsx
type CartAction =
  | { type: 'add'; item: CartItem }
  | { type: 'remove'; id: string }
  | { type: 'clear' };

function cartReducer(items: CartItem[], action: CartAction): CartItem[] {
  switch (action.type) {
    case 'add':    return [...items, action.item];
    case 'remove': return items.filter((item) => item.id !== action.id);
    case 'clear':  return [];
  }
}
// const [items, dispatch] = useReducer(cartReducer, []);
```

**Derive, don't store.** If a value can be computed from existing state/props during render, compute it — don't add a second `useState` kept in sync with a `useEffect`. That effect-sync pattern is the most common state bug in React.

## Context — for cross-cutting client state

Use for state that's read by many components, written rarely (theme, density, locale, feature flags), and app- or feature-wide. The hook throws outside its provider, so a missing provider fails with its name instead of as an `undefined` further down.

```ts
// src/lib/use-required-context.ts
import { use, type Context } from 'react';

export function useRequiredContext<T>(context: Context<T | null>, hook: string): T {
  const value = use(context);
  if (value === null) throw new Error(`${hook} must be used within its provider`);
  return value;
}
```

```tsx
// src/components/DensityProvider.tsx
'use client';
import { createContext, useState, type ReactNode } from 'react';
import { useRequiredContext } from '@/lib/use-required-context';

type Density = 'comfortable' | 'compact';
type DensityValue = { density: Density; setDensity: (density: Density) => void };
const DensityContext = createContext<DensityValue | null>(null);

export function DensityProvider({ children }: { children: ReactNode }) {
  const [density, setDensity] = useState<Density>('comfortable');
  return <DensityContext value={{ density, setDensity }}>{children}</DensityContext>;
}

export const useDensity = () => useRequiredContext(DensityContext, 'useDensity');
```

This is the form with the React Compiler on: it memoizes the value. **With the Compiler off**, wrap the value in `useMemo`, or every consumer re-renders with the provider.

### Split read/write contexts

When a value changes often, components that only write should not re-render with it. `dispatch` never changes, so it gets a context of its own:

```tsx
const CartItemsContext = createContext<CartItem[] | null>(null);
const CartDispatchContext = createContext<((action: CartAction) => void) | null>(null);

export function CartProvider({ children }: { children: ReactNode }) {
  const [items, dispatch] = useReducer(cartReducer, []);
  return (
    <CartDispatchContext value={dispatch}>
      <CartItemsContext value={items}>{children}</CartItemsContext>
    </CartDispatchContext>
  );
}

export const useCartItems = () => useRequiredContext(CartItemsContext, 'useCartItems');
export const useCartDispatch = () => useRequiredContext(CartDispatchContext, 'useCartDispatch');
```

A component that uses only `useCartDispatch` no longer re-renders when the items change.

## Zustand — when Context isn't enough

The right choice when a store must be reachable across non-overlapping trees, many components subscribe to specific slices, or you want `persist`/`devtools` without Redux ceremony. **Adding or changing a store, or persisting client state: read [`references/zustand-store.md`](references/zustand-store.md).** It has the store, the provider and the guarded storage.

- **App Router: a store per request, through a provider.** `'use client'` files also run on the server, where a module-level store is one object shared by every user's request.
- **Vite SPA: a module-level store.** The browser is the only place it runs.
- **Subscribe through a selector that returns one stable value.** One that builds an object or an array needs `useShallow`; without it the component loops:

```tsx
import { useShallow } from 'zustand/react/shallow';
import { useCartStore } from './CartStoreProvider';

export function CartSummary() {
  const { count, totalMinor } = useCartStore(useShallow((state) => ({
    count: state.items.length,
    totalMinor: state.items.reduce((sum, item) => sum + item.priceMinor * item.qty, 0),
  })));
  return <output data-testid="Cart.Summary">{count} items, {totalMinor}</output>;
}
```

## Redux Toolkit — when the team's already on it

RTK (`createSlice`, RTK Query for server state) is fine where the team wants one store. A new project uses TanStack Query and Zustand.

```ts
const cartSlice = createSlice({
  name: 'cart',
  initialState: { items: [] as CartItem[] },
  reducers: {
    added(state, action: PayloadAction<CartItem>) { state.items.push(action.payload); },
    removed(state, action: PayloadAction<string>) { state.items = state.items.filter((item) => item.id !== action.payload); },
  },
});
export const { added, removed } = cartSlice.actions;
```

## Jotai — atomic state

Atom-based primitives for fine-grained reactive UI (complex calculators, canvas tools). Niche — don't introduce without a measured need.

## Persisting state

| Where | Use case |
|---|---|
| **memory (`useState`/store)** | default — survives a render, not a reload |
| **`sessionStorage`** | per-tab, cleared on close (in-progress wizard step) |
| **`localStorage`** | cross-tab, persistent (theme, recently-viewed); never read in render (hydration) |
| **URL search params** | shareable/deep-linkable state (filter, page, tab) |
| **Cookie** | server-readable (auth/session — see `auth/auth0-react`) |

### Storage can fail — degrade, never crash

`localStorage` **throws** when the quota is full (`QuotaExceededError`) and where the browser blocks storage, for example in an embedded third-party frame. A `persist` store or a persisted query cache can then take down a render that had nothing to do with persistence.

- **Route all storage access through one guarded wrapper** that falls back to memory ([`references/zustand-store.md`](references/zustand-store.md) has it). Losing persistence degrades the session, it must never break it.
- **A corrupt or outdated entry means defaults**: parse what was stored with a schema.
- **Name a key that belongs to the signed-in user `user:…`**, so logout removes it and keeps the device's own settings (density, theme). [`data-fetching`](../data-fetching/SKILL.md) has the whole logout.
- **Don't persist what you can't afford to lose or leak.** No tokens, no PII, no server data (that's the query cache's job). Prune what you do persist — an unbounded "recently viewed" list is how you hit quota in the first place.
- **Storage is shared across tabs** — see multi-tab below.

### Multi-tab coordination

Two tabs of one app are two copies of your client state with one shared origin. The failure is silent divergence: a user signs out in tab A and tab B keeps rendering as signed-in; tab A refreshes the token and tab B holds a dead one; both write the same persisted key and last-writer-wins.

Broadcast the transitions that matter — `BroadcastChannel` (or the `storage` event as the fallback) for **auth state changes, logout, and "your session ended"** — so sibling tabs re-render or show the re-auth affordance rather than failing on the next call ([`error-handling`](../error-handling/SKILL.md) session ladder; `auth/auth0-react` owns the token side). Cross-tab sync for ordinary UI state is usually *not* wanted — two tabs are allowed to show different filters. Sync identity and session; leave view state alone.

**URL state is underused.** Encode filters/pagination/selected-tab in the URL so pages are shareable and the back button works:

```ts
'use client';
import { usePathname, useRouter, useSearchParams } from 'next/navigation';
import { z } from 'zod';

const PageSchema = z.coerce.number().int().min(1).catch(1);

export function usePageParam() {
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const setPage = (page: number) => {
    const next = new URLSearchParams(params);
    next.set('page', String(page));
    router.push(`${pathname}?${next}`);
  };
  return [PageSchema.parse(params.get('page')), setPage] as const;
}
```

A value from the URL is input, so it is parsed. In a Vite SPA `useSearchParams` comes from `react-router` and returns `[params, setParams]` (React Router 6 has it in `react-router-dom`).

On the App Router a component that calls `useSearchParams` sits in a `<Suspense>`, or the build of a static route fails. A **Server Component** can read `searchParams` instead and render the filtered result, with no client store.

## Next.js App Router specifics

- **Server Components fetch and pass props** — minimize client state in the server tree; a value that can be a server-computed prop shouldn't become client state.
- **`'use client'` boundaries are where stores and Context providers live** — mount providers in a small client component included from the root `layout.tsx`, not by making the layout itself client.
- **A Server Action that invalidates its tag** replaces "fetch, then invalidate a client cache" for mutations, and often TanStack Query on that route.
- The picture for new App Router apps: **RSC + Server Actions for the bulk of data, client stores only for genuine client state.**

## Rules

The standards this skill's output must meet are the fe-react rule file `react.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win. Server data in a client store, effect-synced state, direct mutation, unguarded storage and URL state kept in a store are rules there.

Beyond the rule files, this skill's own rules:

- **Client state ladder**: local, then lifted, then Context for cross-cutting state, then Zustand when Context isn't enough. No Redux setup for a new small app; no `useReducer` for a single boolean; no 6-level prop drilling.
- **Selectors** for store subscriptions, with `useShallow` where one returns an object; no giant `AppContext` carrying user + theme + cart + flags.
- **Form state stays in the form library** ([`forms`](../forms/SKILL.md)), never a global store.
- **Persist deliberately** — guarded storage, a parsed entry, `user:` on what belongs to the user, prune what grows.
- **Broadcast session/auth transitions across tabs** (`BroadcastChannel`/`storage`), so a logout in one tab doesn't leave a sibling signed in; don't sync ordinary view state.
- **App Router**: providers and stores behind `'use client'`, a store per request through a provider, never a module-level one.
- **Devtools** middleware on stores in development.

## Generation steps

1. Confirm the kind of state (server / URL / UI / session / form) and sharing scope.
2. Walk the decision tree; recommend the lightest fit.
3. Server state → RSC fetch + Server Action, or a TanStack Query hook per resource ([`data-fetching`](../data-fetching/SKILL.md)).
4. UI state → `useState`/`useReducer`, or Context if shared; app-wide client state → a Zustand store with selectors (+ per-request scope on the App Router).
5. Move URL-derivable state into `searchParams`.
6. Sweep prop-drilling chains the new Context/store replaces; remove dead props.
7. Test the reducer or store as a function, each context hook outside its provider, and a persisted store with a corrupt entry and with blocked storage. A persisted store on the App Router also gets a hydration test: `renderToString`, then `hydrateRoot` with a saved entry, asserting that `onRecoverableError` was not called.
