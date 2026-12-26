---
name: component-writer
description: Use when scaffolding a page, component, hook, context or boundary into a Next.js or Vite React repo. Triggers "scaffold a component for X", "extract a custom hook". Not for explanations (concepts).
disable-model-invocation: true
---

# React — Generator

Scaffolds React components, hooks, pages, and patterns into the active repo. Everything lands **RSC-by-default**, typed strictly, with a `data-testid` on every interactive element and list/grid container, real `<Link href>` navigation, `metadata` on every route, stable keys, cleaned-up effects, and a co-located test for units with logic.

**Version rule:** detect the React/Next major first (`package.json`). Next.js 16 is the target; report an older one and hand it to [`migration`](../migration/SKILL.md). React 19 idioms are primary: `use()`, Actions + `useActionState`, `useOptimistic`, **ref-as-prop**, `<Context value>`, async transitions, `<title>`/`<meta>` hoisting. React 18 lives on the Vite lane only, with `forwardRef`, `<Context.Provider value>`, a `busy` state in place of an async transition, and `react-helmet`. Never emit a React-19-only API into an 18 project. **Also read whether the React Compiler is on**: it decides how a Context value is written (below).

## Inputs needed

The React and Next majors (or the Vite lane) · the pattern · the name and its responsibilities · interactive or presentational · props in and events out · the data source (the feature's data function, TanStack Query, a Server Action, local state) · shared state (none, context, store).

## The boundary decision (do this first)

Every generated artifact starts as a **Server Component**. Add `'use client'` **only** to the leaf that needs interactivity — state, effects, event handlers, browser APIs, a library component with hooks. Never blanket a whole route client because one button needs `onClick`; push the boundary to the smallest island and pass server-fetched data down as **serializable props**. The one function that crosses is a **Server Action**; any other function prop from a Server Component is an error. The Vite SPA lane has no RSC — every component is a client component, so the directive is omitted there. Boundary placement per route is [`project-setup`](../project-setup/SKILL.md)'s; this skill applies it per artifact.

## Recipes

### Page / route (App Router, RSC + `metadata`)

The page calls the **feature's data function**: the URL, the timeout, the parse and the typed error live there, once ([`data-fetching`](../data-fetching/SKILL.md)). The heading and the toolbar render at once; only the region that waits for data sits in `<Suspense>`, with a fallback of the final size. With `cacheComponents: true` that boundary is required: an uncached read outside one fails the build.

```tsx
// src/app/orders/page.tsx
import type { Metadata } from 'next';
import Link from 'next/link';
import { Suspense } from 'react';
import { OrdersTable, OrdersTableSkeleton } from '@/features/orders';
import { getOrders } from '@/features/orders/server';

export const metadata: Metadata = { title: 'Orders' };

export default function OrdersPage() {
  return (
    <>
      <h1>Orders</h1>
      <Link href="/orders/new" data-testid="Orders.NewLink">New order</Link>
      <Suspense fallback={<OrdersTableSkeleton />}>
        <OrdersRegion />
      </Suspense>
    </>
  );
}

async function OrdersRegion() {
  const orders = await getOrders();
  return <OrdersTable orders={orders} data-testid="Orders.Grid" />;
}
```

The page renders no `<main>`: the root layout owns the single one, because route focus lands on it ([`accessibility`](../accessibility/SKILL.md)). Dynamic titles use `generateMetadata`; a per-route not-found uses `not-found.tsx` + `notFound()` from `next/navigation` ([`seo`](../seo/SKILL.md) owns the metadata/404 depth). **SPA lane:** no `metadata` export — render `<title>` in the route component (React 19) or use `react-helmet` (18), and fetch with TanStack Query.

### Reusable component (presentational — stays a Server Component)

```tsx
// src/features/orders/OrdersTable.tsx
import type { Order } from './order';

type Props = { orders: readonly Order[]; 'data-testid'?: string };

export function OrdersTable({ orders, 'data-testid': testId }: Props) {
  return (
    <table data-testid={testId}>
      <thead>
        <tr>
          <th scope="col">Reference</th>
          <th scope="col">Status</th>
        </tr>
      </thead>
      <tbody>
        {orders.map((order) => (
          <tr key={order.id} data-testid="Orders.Grid.Row">
            <td>{order.reference}</td>
            <td>{order.status}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
```

Keys are the **stable domain id**, never the array index. The row's `data-testid` is **static**, and a test finds one row by its text ([`test-ids`](../test-ids/SKILL.md)).

### Interactive component (`'use client'` island)

```tsx
// src/features/orders/ConfirmButton.tsx
'use client';
import { useId, useTransition } from 'react';

type Props = {
  label: string;
  onConfirm: () => Promise<void>;
  disabledReason?: string;
  'data-testid': string;
};

export function ConfirmButton({ label, onConfirm, disabledReason, 'data-testid': testId }: Props) {
  const [pending, startTransition] = useTransition();
  const reasonId = useId();
  const blocked = pending || disabledReason !== undefined;

  return (
    <>
      <button
        type="button"
        aria-disabled={blocked}
        aria-describedby={disabledReason ? reasonId : undefined}
        onClick={() => {
          if (!blocked) startTransition(onConfirm);
        }}
        data-testid={testId}
      >
        {pending ? 'Working…' : label}
      </button>
      {disabledReason && <span id={reasonId}>{disabledReason}</span>}
    </>
  );
}
```

- `aria-disabled`, not `disabled`: the button stays focusable, so the reason reaches a keyboard and a screen reader (disable, don't hide: [`ui-rules`](../ui-rules/SKILL.md) §4). The click handler does the blocking.
- An async transition needs React 19. A rejection inside it goes to the nearest error boundary, so an `onConfirm` that can fail in an expected way returns a result and shows it.
- Only the interactive leaf is a client component; its parent page/table can stay a Server Component.

### Custom hook

One file per hook, named `use<Verb><Noun>.ts`, **in the feature folder that uses it**. It moves to `src/hooks/` when a second feature needs it. Exhaustive dep array, cleanup returned, single responsibility.

```typescript
// src/features/orders/useDebouncedValue.ts
import { useEffect, useState } from 'react';

export function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delayMs);
    return () => clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}
```

### Context + provider + consumer hook

In one file: the context (private), the provider, and a consumer hook that throws outside the provider. Never export the raw context — consumers would skip the null-check.

```tsx
// src/features/cart/CartContext.tsx
'use client';
import { createContext, useContext, useState, type ReactNode } from 'react';

type CartItem = { id: string; name: string };

type CartContextValue = {
  items: readonly CartItem[];
  add: (item: CartItem) => void;
  remove: (id: string) => void;
};

const CartContext = createContext<CartContextValue | null>(null);

export function CartProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<readonly CartItem[]>([]);
  const value: CartContextValue = {
    items,
    add: (item) => setItems((current) => [...current, item]),
    remove: (id) => setItems((current) => current.filter((item) => item.id !== id)),
  };
  return <CartContext value={value}>{children}</CartContext>;
}

export function useCart(): CartContextValue {
  const cart = useContext(CartContext);
  if (!cart) throw new Error('useCart must be used within <CartProvider>');
  return cart;
}
```

**This is the form for the React Compiler on**, which keeps the value stable by itself. With the Compiler off, wrap the same object in `useMemo(() => ({ … }), [items])`, or every parent render re-renders every reader; the lint rule `react/jsx-no-constructed-context-values` reports the miss.

Split read and write contexts when their consumers differ, so readers don't re-render when only the writer changes. Context is for **client** state — server state stays in TanStack Query / RSC fetch ([`state-management`](../state-management/SKILL.md)).

### Composite widget — take the library's

Tabs, menus, comboboxes, dialogs and trees carry a keyboard and ARIA contract. Take them from the component library ([`component-library`](../component-library/SKILL.md)); never rebuild one. This one works in a Server Component, and the panels stay server-rendered:

```tsx
// src/features/orders/OrderTabs.tsx
import type { ReactNode } from 'react';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';

export function OrderTabs({ lines, history }: { lines: ReactNode; history: ReactNode }) {
  return (
    <Tabs defaultValue="lines">
      <TabsList aria-label="Order details">
        <TabsTrigger value="lines" data-testid="Order.Tabs.Lines">Lines</TabsTrigger>
        <TabsTrigger value="history" data-testid="Order.Tabs.History">History</TabsTrigger>
      </TabsList>
      <TabsContent value="lines">{lines}</TabsContent>
      <TabsContent value="history">{history}</TabsContent>
    </Tabs>
  );
}
```

The markup is the same on both shadcn bases; the keyboard is not. On **Radix** an arrow key selects the tab. On **Base UI** it only moves focus, and `Enter` or `Space` selects: add `activateOnFocus` to `TabsList` when showing a panel is cheap.

### Compound component

For parts that share state but have a loose layout, so the caller arranges them. It fits when the parts are native elements with **no ARIA contract of their own**; otherwise it is the composite widget above. State travels through a private context.

```tsx
// src/features/orders/RowSelection.tsx
'use client';
import { createContext, useContext, useState, type ReactNode } from 'react';

type Selection = {
  selected: ReadonlySet<string>;
  toggle: (id: string) => void;
  clear: () => void;
};

const SelectionContext = createContext<Selection | null>(null);

function useSelection(): Selection {
  const selection = useContext(SelectionContext);
  if (!selection) throw new Error('RowSelection parts must be used within <RowSelection>');
  return selection;
}

export function RowSelection({ children }: { children: ReactNode }) {
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const value: Selection = {
    selected,
    toggle: (id) => setSelected((current) => current.symmetricDifference(new Set([id]))),
    clear: () => setSelected(new Set()),
  };
  return <SelectionContext value={value}>{children}</SelectionContext>;
}

export function RowSelectionCheckbox({ id, label }: { id: string; label: string }) {
  const { selected, toggle } = useSelection();
  return (
    <input
      type="checkbox"
      checked={selected.has(id)}
      onChange={() => toggle(id)}
      aria-label={label}
      data-testid="Orders.Grid.Row.Select"
    />
  );
}

export function RowSelectionToolbar({ children }: { children: ReactNode }) {
  const { selected, clear } = useSelection();
  if (selected.size === 0) return null;
  return (
    <div data-testid="Orders.Selection">
      <span>{selected.size} selected</span>
      {children}
      <button type="button" onClick={clear} data-testid="Orders.Selection.Clear">Clear</button>
    </div>
  );
}
```

**Export the parts by name, never as static members** (`RowSelection.Checkbox`): a Server Component that imports a client file gets references to its exports, and a static member is `undefined` there. See `frontend/react/bundled/composition-patterns` for the deep treatment (explicit variants over booleans).

### Container / presentation split

Only when the presenter is reused with different data sources, or the container's state coordination would obscure the markup. Otherwise one component is fine. On the App Router the container is a **Server Component** that fetches and passes **serializable props, and only the fields the presenter renders**. The interaction, and its state, belongs to the presenter: a server container has no handler to give it.

```tsx
// src/features/orders/OrderPickerRegion.tsx
import { OrderPicker } from './OrderPicker';
import { getOrders } from './server';

export async function OrderPickerRegion() {
  const orders = await getOrders();
  return <OrderPicker orders={orders.map(({ id, reference }) => ({ id, reference }))} />;
}
```

`OrderPicker` is a `'use client'` file that takes `orders` and keeps the selected id in its own `useState`. A row that opens another page is a `<Link>`, not a button with a callback.

### Error boundary + fallback

App Router: use the framework's `error.tsx` file convention at the route level — don't hand-roll. Below a route, a boundary around one region is [`error-handling`](../error-handling/SKILL.md)'s, and so are the reporting and the notification that go with every surfaced failure.

```tsx
// src/app/orders/error.tsx
'use client';

type Props = { error: Error & { digest?: string }; retry: () => void };

export default function OrdersError({ error, retry }: Props) {
  return (
    <div role="alert" data-testid="Orders.Error">
      <p>Couldn’t load orders.</p>
      {error.digest && <p>Reference: {error.digest}</p>}
      <button type="button" onClick={retry} data-testid="Orders.Error.Retry">Try again</button>
    </div>
  );
}
```

**"Try again" calls `retry`**, a stable prop since Next 16.3: it fetches the segment again and renders it. `reset` only clears the error and renders the same failed data, so a server read fails again.

### Suspense and lazy loading

Data that arrives later sits in `<Suspense>`, as in the page recipe. The skeleton **approximates the final layout** (height, columns), because a generic spinner shifts the page. What to load lazily, when, and with which fallback and boundary is decided in [`performance`](../performance/SKILL.md).

## Rules

The standards this skill's output must meet are the fe-react rule files `react.md`, `react-data.md` and `react-forms.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

Beyond the rule files, this skill's own rules:

- **A context is exported through its provider and a `use*` hook**, never as the raw context.
- **Component files PascalCase, hooks camelCase.**

## Generation outputs

For every artifact:

1. The file(s) under the project's conventional folder: `src/app/` for routing, `src/features/<feature>/` for the feature's components and hooks, `src/components/` and `src/hooks/` on the second consumer
2. An export from the feature's `index.ts` when something outside the feature uses it, or from `server.ts` when it imports `server-only`
3. A **Vitest + React Testing Library** test for logic-bearing units — exercise behavior, not implementation (`getByRole('button', { name: 'Save' })`, not a `querySelector`) ([`component-testing`](../component-testing/SKILL.md))
4. A Storybook entry if Storybook is in the project

## Validation

Run the project's own scripts with the package manager `packageManager` names:

- typecheck (`tsc --noEmit`) — 0 errors
- lint — 0 warnings (React Hooks + a11y rules included)
- test — the generated tests pass; each covers the interaction, the blocked or empty case, and the cleanup of an effect
- build, for a new route — it reports a missing `<Suspense>`, a function prop that cannot cross and a `server-only` import in a client file

What none of these shows, such as a hydration warning or a double fetch in a browser, is reported as **unverified**.
