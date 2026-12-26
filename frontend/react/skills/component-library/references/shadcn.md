# shadcn/ui

**Not a dependency — a code-gen kit.** The CLI copies component source (headless primitives + **Tailwind CSS**) into *your* repo, where you own and edit it. Pick this when the team wants full control of the component code, no runtime component dependency, and is fluent in Tailwind. **The styling authority flips to Tailwind here** (see [`styling`](../../styling/SKILL.md)) — this is the one library branch where Tailwind is correct.

**Contents:**

- Which base: Base UI or Radix
- Setup
- Provider — mostly none; a client boundary per interactive component
- Theming + dark mode
- DataGrid — compose with TanStack Table
- Dialog + toast (sonner)
- RSC gotchas
- Validation

## Which base: Base UI or Radix

The same components come on two primitive libraries. Since July 2026 `init` picks **Base UI**; Radix is still fully supported, and an existing Radix project does not need to migrate ([changelog](https://ui.shadcn.com/docs/changelog/2026-07-base-ui-default)).

| Project | Base | `style` in `components.json` | Primitive package | Render your own element |
|---|---|---|---|---|
| **New app** | Base UI | `base-…` (default `base-nova`) | `@base-ui/react` | `render={<Button />}` |
| **Already on Radix** | stays Radix | `radix-…`, or a style with no prefix from before the split | `radix-ui`, or `@radix-ui/react-*` | `asChild` with one child |

**Read `components.json` first, and write only that base's form.** Each is a type error on the other base. Never add the second primitive library beside the first.

## Setup

```bash
pnpm dlx shadcn@latest init              # Base UI; add `-b radix` for a new app that must use Radix
pnpm dlx shadcn@latest add button alert-dialog tabs table sonner
```

`init` writes `components.json`, adds the tokens to `globals.css`, and creates `lib/utils.ts` with `cn()`. There is **no `tailwind.config`**: Tailwind 4 is configured in CSS, and `components.json` keeps its `config` field empty. Components land in `components/ui/` — **your code**, edit freely. There is no library version to pin: "upgrading" a component is re-running `add` and diffing.

**`data-table` is not in the registry** (`add data-table` fails). It is a guide: `add table`, install `@tanstack/react-table`, and write the grid yourself, as below.

## Provider — mostly none; a client boundary per interactive component

shadcn has **no theme Context provider** — theming is CSS variables, so a Server Component can render a presentational shadcn component with no boundary. Two things need a client island: **dark mode** (`next-themes`) and **toasts** (`sonner`, one `<Toaster />`; the generated one reads `next-themes`, so it sits inside that provider).

```tsx
// src/components/theme-provider.tsx
'use client';
import type { ReactNode } from 'react';
import { ThemeProvider as NextThemesProvider } from 'next-themes';

export function ThemeProvider({ children }: { children: ReactNode }) {
  return (
    <NextThemesProvider attribute="class" defaultTheme="system" disableTransitionOnChange>
      {children}
    </NextThemesProvider>
  );
}
```

```tsx
// src/app/layout.tsx
import type { ReactNode } from 'react';
import { Inter } from 'next/font/google';
import { ThemeProvider } from '@/components/theme-provider';
import { Toaster } from '@/components/ui/sonner';
import './globals.css';

const inter = Inter({ subsets: ['latin'], variable: '--font-sans' });

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" className={inter.variable} suppressHydrationWarning>
      <body>
        <ThemeProvider>
          {children}
          <Toaster position="top-right" closeButton />
        </ThemeProvider>
      </body>
    </html>
  );
}
```

**Name the font variable `--font-sans`.** `init` writes `--font-sans: var(--font-sans)` into `@theme inline`, so with the `--font-geist-sans` of a fresh `create-next-app` the text falls back to the browser's font, with no error.

The generated interactive components carry `'use client'` where they need it. Your own component with an `onClick` or a hook still needs its own.

## Theming + dark mode

The tokens are plain CSS variables in `globals.css`, light in `:root` and dark in `.dark`. `@theme inline` maps each one to a Tailwind colour, which is what creates `bg-primary` or `text-muted-foreground`:

```css
/* src/app/globals.css: the shape `init` writes, shortened */
@import "tailwindcss";
@import "tw-animate-css";
@import "shadcn/tailwind.css";

@custom-variant dark (&:is(.dark *));

@theme inline {
  --color-background: var(--background);
  --color-primary: var(--primary);
  --color-primary-foreground: var(--primary-foreground);
  --radius-lg: var(--radius);
}

:root { --background: oklch(1 0 0); --primary: oklch(0.205 0 0); --primary-foreground: oklch(0.985 0 0); --radius: 0.625rem; }
.dark { --background: oklch(0.145 0 0); --primary: oklch(0.922 0 0); --primary-foreground: oklch(0.205 0 0); }
```

- **Replace the values, keep the names**: the generated components read them. The values come from [`design/visual-identity`](../../../../../design/visual-identity/SKILL.md); any CSS colour format works, and [`styling`](../../styling/SKILL.md) owns the mapping.
- **A new token takes both halves**: the value in `:root` and `.dark`, and a `--color-<name>` line in `@theme inline`. With only the first, no utility exists.
- **Older projects** hold bare HSL channels (`0 0% 100%`) read through `hsl(var(--background))` in `tailwind.config`. That is Tailwind 3's form: keep it until the project moves to Tailwind 4, and never mix the two.

**Dark mode:** `next-themes` toggles the `.dark` class; `defaultTheme="system"` follows the OS, and `suppressHydrationWarning` on `<html>` covers the class it sets before React starts. Author the `.dark` palette deliberately — don't invert.

## DataGrid — compose with TanStack Table

**TanStack Table 9**: the hook is `useTable` (it replaced v8's hook), the table declares the features it uses, and the core row model is always included. For real data the server does the work: set `manualPagination` and `manualSorting`, pass `rowCount`, and drive a [`data-fetching`](../../data-fetching/SKILL.md) query from the state — never load a full table:

```tsx
// src/features/orders/OrdersGrid.tsx
'use client';
import {
  createColumnHelper,
  rowPaginationFeature,
  rowSortingFeature,
  tableFeatures,
  useTable,
  type OnChangeFn,
  type PaginationState,
  type SortingState,
} from '@tanstack/react-table';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import type { Order } from './order';

const features = tableFeatures({ rowPaginationFeature, rowSortingFeature });
const column = createColumnHelper<typeof features, Order>();
const columns = column.columns([
  column.accessor('reference', { header: 'Order' }),
  column.accessor('status', { header: 'Status' }),
]);

type Props = {
  rows: readonly Order[];
  total: number;
  sorting: SortingState;
  onSortingChange: OnChangeFn<SortingState>;
  pagination: PaginationState;
  onPaginationChange: OnChangeFn<PaginationState>;
};

export function OrdersGrid({ rows, total, sorting, onSortingChange, pagination, onPaginationChange }: Props) {
  const table = useTable({
    features,
    columns,
    data: rows,
    getRowId: (order) => order.id,
    rowCount: total,
    manualPagination: true,
    manualSorting: true,
    state: { sorting, pagination },
    onSortingChange,
    onPaginationChange,
  });

  return (
    <>
      <Table data-testid="Orders.Grid">
        <TableHeader>
          {table.getHeaderGroups().map((group) => (
            <TableRow key={group.id}>
              {group.headers.map((header) => (
                <TableHead key={header.id} aria-sort={ariaSort[String(header.column.getIsSorted())]}>
                  <button
                    type="button"
                    onClick={header.column.getToggleSortingHandler()}
                    data-testid={`Orders.Grid.Sort.${header.column.id}`}
                  >
                    <table.FlexRender header={header} />
                  </button>
                </TableHead>
              ))}
            </TableRow>
          ))}
        </TableHeader>
        <TableBody>
          {table.getRowModel().rows.map((row) => (
            <TableRow key={row.id} data-testid="Orders.Grid.Row">
              {row.getAllCells().map((cell) => (
                <TableCell key={cell.id}>
                  <table.FlexRender cell={cell} />
                </TableCell>
              ))}
            </TableRow>
          ))}
        </TableBody>
      </Table>
      <button
        type="button"
        onClick={() => table.nextPage()}
        disabled={!table.getCanNextPage()}
        data-testid="Orders.Grid.NextPage"
      >
        Next page
      </button>
    </>
  );
}

const ariaSort: Record<string, 'ascending' | 'descending' | undefined> = { asc: 'ascending', desc: 'descending' };
```

- **`onSortingChange` and `onPaginationChange` receive a value or an updater function.** A `useState` setter takes both; any other handler has to resolve the function first.
- **A method exists only when its feature is registered.** `row.getVisibleCells()` needs the column-visibility feature; without it use `row.getAllCells()`.
- Filters, column pinning, export and long lists are in [`data-grid`](../../data-grid/SKILL.md).

## Dialog + toast (sonner)

A destructive confirmation is an `AlertDialog`: it takes focus and does not close on a click outside. `onDelete` is the feature's Server Action, or a mutation, that returns a result.

```tsx
// src/features/orders/DeleteOrderButton.tsx
'use client';
import { useState } from 'react';
import { toast } from 'sonner';
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/components/ui/alert-dialog';
import { Button } from '@/components/ui/button';
import type { DeleteOrder, OrderSummary } from './order';

export function DeleteOrderButton({ order, onDelete }: { order: OrderSummary; onDelete: DeleteOrder }) {
  const [open, setOpen] = useState(false);

  async function confirm() {
    const { ok } = await onDelete(order.id);
    if (!ok) {
      toast.error(`Order ${order.reference} was not deleted. Try again.`, { duration: Infinity });
      return;
    }
    setOpen(false);
    toast.success(`Order ${order.reference} deleted`);
  }

  return (
    <AlertDialog open={open} onOpenChange={setOpen}>
      <AlertDialogTrigger render={<Button variant="destructive" />} data-testid="Orders.Delete">
        Delete
      </AlertDialogTrigger>
      <AlertDialogContent data-testid="Orders.DeleteDialog">
        <AlertDialogHeader>
          <AlertDialogTitle>Delete order {order.reference}?</AlertDialogTitle>
          <AlertDialogDescription>This cannot be undone.</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel data-testid="Orders.DeleteCancel">Cancel</AlertDialogCancel>
          <Button variant="destructive" onClick={confirm} data-testid="Orders.DeleteConfirm">Delete order</Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
```

The dialog stays open on a failure, so the user can try again. On **Radix** only the trigger differs:

```tsx
<AlertDialogTrigger asChild>
  <Button variant="destructive" data-testid="Orders.Delete">Delete</Button>
</AlertDialogTrigger>
```

## RSC gotchas

| Symptom | Cause | Fix |
|---|---|---|
| Hook/Context error when using `Dialog`/`Select`/`onClick` | Your wrapping component isn't `'use client'` | Add `'use client'` to *your* component (the shadcn part already has it) |
| A button inside a button, or a trigger that ignores your `<Button>` | `asChild` on Base UI, or `render` on Radix | Use the form of the base in `components.json` |
| Dark class flash on load | `next-themes` not wired / no `suppressHydrationWarning` | Wrap in the `next-themes` provider, add `suppressHydrationWarning` on `<html>` |
| Two styling systems fighting | Tailwind here *and* a CSS-in-JS library present | shadcn's authority is Tailwind — don't also run MUI/Chakra ([`styling`](../../styling/SKILL.md)) |
| Grid pages in the browser | TanStack Table `manual*` flags not set | Set `manualPagination`/`manualSorting`/`manualFiltering` and drive `data-fetching` |

**`data-testid`:** trivial — the component source is yours, and every generated part passes its props on; set `data-testid` on the JSX. Full rules in [`test-ids`](../../test-ids/SKILL.md).

## Validation

- `components.json` names one base, `package.json` has one primitive library, and the diff has no `asChild` on Base UI and no `render` on Radix.
- `package.json` has no CSS-in-JS library, and a new app has no `tailwind.config`.
- A test opens the dialog, confirms, and sees the result; a second one returns `{ ok: false }` and finds the dialog still open.
- A test sorts and pages the grid and asserts the state the query receives; the `manual*` flags are set.
- The theme following the OS, and no flash on load: **unverified** unless an end-to-end test covers them.
