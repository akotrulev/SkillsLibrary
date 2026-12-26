# MUI (Material UI)

Free (MIT) Material-Design component library, the largest React component ecosystem, `theme` + `sx` styling and the MUI X DataGrid. Pick it when Material Design is the requirement; the default for a new app is [`shadcn`](shadcn.md).

**Contents:**

- Version
- Setup
- Provider — a `'use client'` island, once at the root
- Theming + dark mode
- DataGrid — server-side by default
- Dialog + snackbar
- RSC gotchas
- Validation

## Version

**MUI v9** is current (April 2026, [release post](https://mui.com/blog/introducing-mui-v9/)); there is no Material UI v8. Material UI and MUI X share the major. It accepts React 17–19 and needs Chrome 117, Firefox 121 or Safari 17.

**A v7 project** keeps v7 until it is upgraded on purpose, one PR, with the [upgrade guide](https://mui.com/material-ui/migration/upgrade-to-v9/). What bites most:

| v7 | v9 |
|---|---|
| `InputProps`, `inputProps`, `InputLabelProps` on `TextField` | `slotProps.input`, `slotProps.htmlInput`, `slotProps.inputLabel` |
| `PaperProps`, `TransitionComponent`, `BackdropProps` on `Dialog` | `slotProps.paper`, `slots.transition`, `slotProps.backdrop` |
| `disableEscapeKeyDown` | check `reason` in `onClose` |
| `GridLegacy`, `<Grid item xs={12}>` | `<Grid size={{ xs: 12, md: 6 }}>` |
| System props (`<Grid mt={2}>`) | `sx={{ mt: 2 }}` |

## Setup

```bash
pnpm add @mui/material @emotion/react @emotion/styled @emotion/cache @mui/material-nextjs @mui/x-data-grid notistack
```

MUI styles with **Emotion** (a CSS-in-JS runtime) — that's why interactive MUI lives in Client Components (see gotchas). `@mui/material-nextjs` flushes Emotion's styles during SSR so there's no unstyled flash on the App Router. Its import path names the Next major: `v16-appRouter`.

## Provider — a `'use client'` island, once at the root

The theme provider relies on React Context + the Emotion runtime. Put it in one client `Providers` component rendered from the root layout:

```tsx
// src/app/providers.tsx
'use client';
import type { ReactNode } from 'react';
import Button from '@mui/material/Button';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { AppRouterCacheProvider } from '@mui/material-nextjs/v16-appRouter';
import { SnackbarProvider, closeSnackbar } from 'notistack';
import { theme } from './theme';

export function Providers({ children }: { children: ReactNode }) {
  return (
    <AppRouterCacheProvider>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <SnackbarProvider
          anchorOrigin={{ vertical: 'top', horizontal: 'right' }}
          action={(id) => <Button color="inherit" onClick={() => closeSnackbar(id)}>Close</Button>}
        >
          {children}
        </SnackbarProvider>
      </ThemeProvider>
    </AppRouterCacheProvider>
  );
}
```

```tsx
// src/app/layout.tsx
import type { ReactNode } from 'react';
import InitColorSchemeScript from '@mui/material/InitColorSchemeScript';
import { Providers } from './providers';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body>
        <InitColorSchemeScript attribute="class" />
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
```

**Vite SPA lane:** no `AppRouterCacheProvider` — wrap `<App/>` in the rest of `Providers` in `main.tsx`.

## Theming + dark mode

One `theme` object at the root; feed its palette from the [`design/visual-identity`](../../../../../design/visual-identity/SKILL.md) token system ([`styling`](../../styling/SKILL.md) owns the mapping). With `cssVariables` a colour scheme is a class swap, not a re-render:

```tsx
// src/app/theme.ts
'use client';
import { createTheme } from '@mui/material/styles';

export const theme = createTheme({
  cssVariables: { colorSchemeSelector: 'class' },
  colorSchemes: {
    light: { palette: { primary: { main: '#1867c0' } } },
    dark: true,
  },
  typography: { fontFamily: 'var(--font-body), sans-serif' },
});
```

- **The palette goes inside `colorSchemes`**, one per scheme. A top-level `palette` beside `colorSchemes` sets the light scheme only.
- **`InitColorSchemeScript` is what prevents the flash**: it stamps the scheme before the first paint. Its `attribute` must equal `colorSchemeSelector`, it comes first in `<body>`, and `<html>` needs `suppressHydrationWarning`. The default mode is `system`; a different one is passed to both the script and the provider as `defaultMode`.
- **Don't hand-set component colors** — set palette tokens, let components derive.

`mode` is `undefined` on the server and on the first render, so the toggle renders nothing until it is known:

```tsx
// src/components/ColorModeSelect.tsx
'use client';
import { useColorScheme } from '@mui/material/styles';

export function ColorModeSelect() {
  const { mode, setMode } = useColorScheme();
  if (!mode) return null;
  return (
    <label>
      Theme
      <select
        value={mode}
        onChange={(event) => setMode(event.target.value as 'system' | 'light' | 'dark')}
        data-testid="Shell.ThemeSelect"
      >
        <option value="system">System</option>
        <option value="light">Light</option>
        <option value="dark">Dark</option>
      </select>
    </label>
  );
}
```

## DataGrid — server-side by default

`<DataGrid>` (MUI X) with server-side paging/sort/filter — never load a full table client-side. Drive it from a [`data-fetching`](../../data-fetching/SKILL.md) hook:

```tsx
// src/features/orders/OrdersGrid.tsx
'use client';
import { useState } from 'react';
import { DataGrid, type GridColDef, type GridPaginationModel, type GridSortModel } from '@mui/x-data-grid';
import { formatCurrency, useOrders, type Order } from '@/features/orders';

const columns: GridColDef<Order>[] = [
  { field: 'reference', headerName: 'Order', flex: 1 },
  { field: 'total', headerName: 'Total', type: 'number', valueFormatter: (value: number) => formatCurrency(value) },
];

export function OrdersGrid() {
  const [page, setPage] = useState<GridPaginationModel>({ page: 0, pageSize: 25 });
  const [sortModel, setSortModel] = useState<GridSortModel>([{ field: 'reference', sort: 'asc' }]);
  const { rows, total, isFetching } = useOrders({
    pageIndex: page.page,
    pageSize: page.pageSize,
    sort: sortModel[0]?.field ?? 'reference',
    direction: sortModel[0]?.sort ?? 'asc',
  });

  return (
    <DataGrid
      columns={columns}
      rows={rows}
      rowCount={total}
      loading={isFetching}
      paginationMode="server"
      sortingMode="server"
      filterMode="server"
      paginationModel={page}
      onPaginationModelChange={setPage}
      sortModel={sortModel}
      onSortModelChange={setSortModel}
      pageSizeOptions={[25, 50, 100]}
      data-testid="Orders.Grid"
    />
  );
}
```

`paginationMode="server"` (plus `sortingMode`/`filterMode`) makes the grid emit callbacks instead of slicing in the browser; `rowCount` tells it how many pages exist. **The free grid allows at most 100 rows per page.** Multi-column sorting, column pinning and tree data need Pro; row grouping, aggregation and Excel export need Premium; both are paid per application since v9.

## Dialog + snackbar

MUI ships components, not a global service — compose a `<Dialog>`, and use `notistack` for snackbars. Both are client. `onDelete` is the feature's Server Action, or a mutation, that returns a result:

```tsx
// src/features/orders/DeleteOrderButton.tsx
'use client';
import { useId, useState } from 'react';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import { useSnackbar } from 'notistack';
import type { DeleteOrder, OrderSummary } from '@/features/orders';

export function DeleteOrderButton({ order, onDelete }: { order: OrderSummary; onDelete: DeleteOrder }) {
  const [open, setOpen] = useState(false);
  const titleId = useId();
  const { enqueueSnackbar } = useSnackbar();

  async function confirm() {
    const { ok } = await onDelete(order.id);
    if (!ok) {
      enqueueSnackbar(`Order ${order.reference} was not deleted. Try again.`, { variant: 'error', persist: true });
      return;
    }
    setOpen(false);
    enqueueSnackbar(`Order ${order.reference} deleted`, { variant: 'success' });
  }

  return (
    <>
      <Button color="error" onClick={() => setOpen(true)} data-testid="Orders.Delete">Delete</Button>
      <Dialog open={open} onClose={() => setOpen(false)} aria-labelledby={titleId} data-testid="Orders.DeleteDialog">
        <DialogTitle id={titleId}>Delete order {order.reference}?</DialogTitle>
        <DialogContent>This cannot be undone.</DialogContent>
        <DialogActions>
          <Button onClick={() => setOpen(false)} data-testid="Orders.DeleteCancel">Cancel</Button>
          <Button color="error" onClick={confirm} data-testid="Orders.DeleteConfirm">Delete order</Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
```

A failure persists until the user closes it (the `action` in `Providers`), and the dialog stays open for another try.

## RSC gotchas

| Symptom | Cause | Fix |
|---|---|---|
| `useContext`/`createContext` error, or a function prop that cannot cross | An interactive MUI component (Button with `onClick`, Dialog, Menu) rendered in a Server Component | Move it under a `'use client'` boundary |
| Unstyled flash then styled on hydrate (App Router) | Emotion styles not flushed during SSR | Wrap in `AppRouterCacheProvider` from `@mui/material-nextjs` |
| Theme flashes light then dark on load | Color scheme applied after first paint | `cssVariables` + `InitColorSchemeScript` first in `<body>` |
| Grid loads the whole table then pages in the browser | `paginationMode`/`sortingMode`/`filterMode` left at `client` | Set them to `server` and wire the callbacks to a `data-fetching` query |
| `component={Link}` fails in a Server Component on Next 16 | `Link` is a function prop | Re-export `Link` from a `'use client'` file and pass that |

**`data-testid` on MUI controls:** inline `data-testid="..."` forwards to the rendered root, on `DataGrid` and `Dialog` too; for slotted internals use `slotProps`. Full rules in [`test-ids`](../../test-ids/SKILL.md).

## Validation

- `AppRouterCacheProvider` + `ThemeProvider` mount once in a client `Providers` island; the script's `attribute` equals `colorSchemeSelector`.
- `git grep -nE 'InputProps|PaperProps|TransitionComponent|GridLegacy|disableEscapeKeyDown'` finds nothing on v9.
- A test opens the dialog, confirms, and sees the snackbar; a second one returns `{ ok: false }` and finds the dialog still open.
- `<DataGrid>` has all three modes on `server`; a test asserts the query its callbacks produce.
- No unstyled or light flash on load: **unverified** unless an end-to-end test covers it.
