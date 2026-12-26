# A Zustand store, per request and persisted

*Deep dive for [`fe-react:state-management`](../SKILL.md). Read it when a Zustand store is added or changed, or when client state is persisted.*

**Contents:**

- The store and its provider (App Router)
- The store in a Vite SPA
- Guarded storage
- Tests it needs

## The store and its provider (App Router)

```ts
// src/features/cart/cart-store.ts
import { createStore } from 'zustand/vanilla';
import { createJSONStorage, devtools, persist } from 'zustand/middleware';
import { z } from 'zod';
import { createSafeStorage } from '@/lib/safe-storage';
import { CartItemSchema, type CartItem } from './cart.schema';

export type CartState = {
  items: CartItem[];
  add: (item: CartItem) => void;
  remove: (id: string) => void;
};

const PersistedCartSchema = z.object({ items: z.array(CartItemSchema) }).catch({ items: [] });

export const createCartStore = () =>
  createStore<CartState>()(
    devtools(
      persist(
        (set) => ({
          items: [],
          add: (item) => set((state) => ({ items: [...state.items, item] }), false, 'cart/add'),
          remove: (id) => set((state) => ({ items: state.items.filter((item) => item.id !== id) }), false, 'cart/remove'),
        }),
        {
          name: 'user:cart',
          storage: createJSONStorage(createSafeStorage),
          partialize: ({ items }) => ({ items }),
          merge: (persisted, current) => ({ ...current, ...PersistedCartSchema.parse(persisted) }),
          skipHydration: true,
        },
      ),
      { enabled: process.env.NODE_ENV === 'development' },
    ),
  );
```

```tsx
// src/features/cart/CartStoreProvider.tsx
'use client';
import { createContext, useEffect, useState, type ReactNode } from 'react';
import { useStore } from 'zustand';
import { useRequiredContext } from '@/lib/use-required-context';
import { createCartStore, type CartState } from './cart-store';

const CartStoreContext = createContext<ReturnType<typeof createCartStore> | null>(null);

export function CartStoreProvider({ children }: { children: ReactNode }) {
  const [store] = useState(createCartStore);
  useEffect(() => { void store.persist.rehydrate(); }, [store]);
  return <CartStoreContext value={store}>{children}</CartStoreContext>;
}

export function useCartStore<T>(selector: (state: CartState) => T): T {
  return useStore(useRequiredContext(CartStoreContext, 'useCartStore'), selector);
}
```

`useRequiredContext` is in `SKILL.md` (Context): it throws outside the provider.

- **One store per mount of the provider**: one per request on the server, one in the browser. A module-level store on the server is shared by every user's request, and marking the file `'use client'` does not change that.
- **`skipHydration` with `rehydrate()` in an effect** keeps the first browser render equal to the server's HTML. Without it the saved cart is read during hydration and the two differ. Until the effect has run, the UI shows the empty cart.
- **`merge` parses what was stored.** An entry written by an older build falls back to empty instead of crashing the render. `partialize` stores data only.
- Mount the provider where the state is needed: the root layout, or a route whose store should end with it.

## The store in a Vite SPA

The browser is the only place the code runs, so the store is a module: `export const useCartStore = create<CartState>()(…)` from `zustand`, with the same middleware and options, no provider and no `skipHydration`. `import.meta.env.DEV` replaces the `NODE_ENV` check.

## Guarded storage

```ts
// src/lib/safe-storage.ts
import type { StateStorage } from 'zustand/middleware';
import { logger } from '@/lib/logger';

function attempt<T>(run: () => T, fallback: () => T): T {
  try {
    return run();
  } catch (error) {
    logger.warn({ error }, 'storage unavailable, keeping state in memory');
    return fallback();
  }
}

export function createSafeStorage(): StateStorage {
  const memory = new Map<string, string>();
  return {
    getItem: (key) => memory.get(key) ?? attempt(() => localStorage.getItem(key), () => null),
    setItem: (key, value) =>
      attempt(() => { localStorage.setItem(key, value); memory.delete(key); }, () => { memory.set(key, value); }),
    removeItem: (key) => { memory.delete(key); attempt(() => localStorage.removeItem(key), () => undefined); },
  };
}

export const clearUserStorage = () =>
  attempt(
    () => Object.keys(localStorage).filter((key) => key.startsWith('user:')).forEach((key) => localStorage.removeItem(key)),
    () => undefined,
  );
```

- `persist` catches a `JSON.parse` failure itself and keeps the initial state; the next write replaces the entry.
- A write that fails keeps the value in memory for this tab, and the next one that succeeds goes back to storage.
- `clearUserStorage` is one step of the logout in [`data-fetching`](../../data-fetching/SKILL.md).

## Tests it needs

- Two stores share nothing.
- `renderToString` the provider, save an entry, `hydrateRoot`, and assert that `onRecoverableError` was not called and that the saved items then show.
- An entry that is not JSON, and one of an older shape, both give an empty cart that can be written again.
- `setItem` throwing keeps the cart in memory; `getItem` throwing starts empty.
