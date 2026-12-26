# Mantine

Free (MIT), the **richest free React component set** — 130+ components, 100+ hooks, a free `mantine-datatable`, DatePickers, Charts, Notifications, and modals — with superb TypeScript DX. Pick this when a rich free component set (especially a free DataTable) is the deciding factor.

**Contents:**

- Version
- Setup
- Provider — a `'use client'` island + `ColorSchemeScript`
- Theming + dark mode
- DataTable — server-side by default
- Dialog + notifications
- RSC gotchas
- Validation

## Version

**Mantine v9** is current (March 2026, [v9.0.0](https://mantine.dev/changelog/9-0-0/)) and needs **React 19.2 or later**. A React 18 app stays on **v8**. Moving from v8 is its own PR: among others `Collapse`'s `in` became `expanded`, `Grid`'s `gutter` became `gap`, `color` on `Text` and `Anchor` became `c`, and the default radius grew from `sm` to `md`. Keep every `@mantine/*` package on one version.

Mantine styles with **CSS (real stylesheets + CSS variables)**, not a CSS-in-JS runtime — lighter than Emotion, but it still needs its provider and a pre-paint color-scheme script.

## Setup

```bash
pnpm add @mantine/core @mantine/hooks @mantine/modals @mantine/notifications mantine-datatable clsx
pnpm add -D postcss postcss-preset-mantine postcss-simple-vars
```

The PostCSS preset resolves Mantine's mixins (`light-dark()`, `$mantine-breakpoint-sm`) in your own CSS Modules:

```js
// postcss.config.mjs
const config = {
  plugins: {
    'postcss-preset-mantine': {},
    'postcss-simple-vars': {
      variables: {
        'mantine-breakpoint-xs': '36em',
        'mantine-breakpoint-sm': '48em',
        'mantine-breakpoint-md': '62em',
        'mantine-breakpoint-lg': '75em',
        'mantine-breakpoint-xl': '88em',
      },
    },
  },
};

export default config;
```

## Provider — a `'use client'` island + `ColorSchemeScript`

The stylesheets are imported once, in the root layout, the core one first. `ColorSchemeScript` stamps the color scheme into `<html>` before first paint; `mantineHtmlProps` carries the `suppressHydrationWarning` it needs:

```tsx
// src/app/layout.tsx
import '@mantine/core/styles.css';
import '@mantine/notifications/styles.css';
import 'mantine-datatable/styles.css';
import type { ReactNode } from 'react';
import { ColorSchemeScript, mantineHtmlProps } from '@mantine/core';
import { Providers } from './providers';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" {...mantineHtmlProps}>
      <head>
        <ColorSchemeScript defaultColorScheme="auto" />
      </head>
      <body>
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
```

```tsx
// src/app/providers.tsx
'use client';
import type { ReactNode } from 'react';
import { MantineProvider } from '@mantine/core';
import { ModalsProvider } from '@mantine/modals';
import { Notifications } from '@mantine/notifications';
import { theme } from './theme';

export function Providers({ children }: { children: ReactNode }) {
  return (
    <MantineProvider theme={theme} defaultColorScheme="auto">
      <Notifications position="top-right" />
      <ModalsProvider>{children}</ModalsProvider>
    </MantineProvider>
  );
}
```

**Vite SPA lane:** the same `Providers` around `<App/>`, the stylesheets imported in `main.tsx`; Mantine reads and stores the scheme in the browser.

## Theming + dark mode

One `theme` from `createTheme`, fed by the [`design/visual-identity`](../../../../../design/visual-identity/SKILL.md) tokens ([`styling`](../../styling/SKILL.md) maps them). A colour is a tuple of exactly ten shades, light to dark; the type rejects any other length. Mantine emits **CSS variables** from the theme, so your CSS Modules can read `var(--mantine-color-*)`:

```tsx
// src/app/theme.ts
import { createTheme, type MantineColorsTuple } from '@mantine/core';

const brand: MantineColorsTuple = [
  '#e7f0fb', '#cfdff3', '#9fc0e8', '#6c9fdd', '#4283d4',
  '#2872cf', '#1867c0', '#0f58ab', '#074e99', '#0d47a1',
];

export const theme = createTheme({
  primaryColor: 'brand',
  colors: { brand },
  fontFamily: 'var(--font-body), sans-serif',
});
```

**Dark mode:** `defaultColorScheme="auto"` follows the OS, and the script and the provider get the same value; toggle with `useMantineColorScheme()` (`{ colorScheme, setColorScheme, toggleColorScheme }`) from a client control. Author the dark palette deliberately — don't invert ([`styling`](../../styling/SKILL.md) owns the dark-palette discipline).

## DataTable — server-side by default

`mantine-datatable` is the free grid; drive paging/sort from a [`data-fetching`](../../data-fetching/SKILL.md) hook, never load a full table:

```tsx
// src/features/orders/OrdersTable.tsx
'use client';
import { useState } from 'react';
import { DataTable, type DataTableSortStatus } from 'mantine-datatable';
import { formatCurrency, useOrders, type Order } from '@/features/orders';

const pageSize = 25;

export function OrdersTable() {
  const [page, setPage] = useState(1);
  const [sortStatus, setSortStatus] = useState<DataTableSortStatus<Order>>({
    columnAccessor: 'reference',
    direction: 'asc',
  });
  const { rows, total, isFetching } = useOrders({
    pageIndex: page - 1,
    pageSize,
    sort: String(sortStatus.columnAccessor),
    direction: sortStatus.direction,
  });

  return (
    <DataTable
      columns={[
        { accessor: 'reference', title: 'Order', sortable: true },
        { accessor: 'total', textAlign: 'right', render: (order) => formatCurrency(order.total) },
      ]}
      records={rows}
      totalRecords={total}
      recordsPerPage={pageSize}
      page={page}
      onPageChange={setPage}
      sortStatus={sortStatus}
      onSortStatusChange={setSortStatus}
      fetching={isFetching}
      data-testid="Orders.Grid"
    />
  );
}
```

Paging/sort are controlled props → callbacks → your server query. Its pages count from 1; most APIs and the other grids here count from 0.

## Dialog + notifications

`@mantine/modals` gives a **modal manager** (imperative confirm/alert) and `@mantine/notifications` gives toasts. `onDelete` is the feature's Server Action, or a mutation, that returns a result:

```tsx
// src/features/orders/DeleteOrderButton.tsx
'use client';
import { Button } from '@mantine/core';
import { modals } from '@mantine/modals';
import { notifications } from '@mantine/notifications';
import type { DeleteOrder, OrderSummary } from '@/features/orders';

export function DeleteOrderButton({ order, onDelete }: { order: OrderSummary; onDelete: DeleteOrder }) {
  async function deleteOrder() {
    const { ok } = await onDelete(order.id);
    notifications.show(
      ok
        ? { color: 'green', message: `Order ${order.reference} deleted` }
        : { color: 'red', message: `Order ${order.reference} was not deleted. Try again.`, autoClose: false },
    );
  }

  function askToDelete() {
    modals.openConfirmModal({
      title: `Delete order ${order.reference}?`,
      children: 'This cannot be undone.',
      labels: { confirm: 'Delete order', cancel: 'Cancel' },
      confirmProps: { color: 'red', 'data-testid': 'Orders.DeleteConfirm' },
      onConfirm: deleteOrder,
    });
  }

  return <Button color="red" onClick={askToDelete} data-testid="Orders.Delete">Delete</Button>;
}
```

The confirm modal closes on confirm, so a failure lives in the notification: `autoClose: false` keeps it until the user closes it.

## RSC gotchas

| Symptom | Cause | Fix |
|---|---|---|
| Context/hook error in a Server Component | An interactive Mantine component rendered in an RSC | Move under a `'use client'` boundary; provider is a client island |
| `Component.Part` is undefined in a Server Component | A compound part read as a static member of a client component | Import the flat name (`TabsList`, not `Tabs.List`), or render it in a client file |
| Color-scheme flash on load | `ColorSchemeScript` missing from `<head>` | Add it, with the provider's `defaultColorScheme` |
| Styles missing / components unstyled | `@mantine/core/styles.css` (and family stylesheets) not imported | Import each family's stylesheet once in the root layout |
| `light-dark()` or a breakpoint variable reaches the browser as written | `postcss-preset-mantine` not configured | Add the PostCSS config above |
| Grid loads whole table then pages client-side | `page`/`sortStatus` not wired to a server query | Control them and translate to a `data-fetching` call |

**`data-testid` on Mantine controls:** inline `data-testid="..."` forwards to the rendered root, `DataTable` and `confirmProps` included. Full rules in [`test-ids`](../../test-ids/SKILL.md).

## Validation

- Every `@mantine/*` package has one version; the stylesheets are imported once; `ColorSchemeScript` is in `<head>`; `MantineProvider` is in a client island.
- A test opens the confirm modal, confirms, and sees the notification, once for each result.
- `DataTable` gets `totalRecords` from the server; a test asserts the query its callbacks produce.
- Dark mode following the OS, and no flash on load: **unverified** unless an end-to-end test covers them.
