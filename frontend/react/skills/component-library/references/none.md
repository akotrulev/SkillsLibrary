# none — headless primitives + your own CSS

No component library. You build a small set of primitives (Button, TextField, Dialog, Toast, DataTable) on **headless behavior libraries** — Base UI or React Aria for accessibility/interaction, TanStack Table for grids — styled with your own **CSS Modules**, or with Tailwind where the project uses it ([`styling`](../../styling/SKILL.md) owns this). Pick this when the design is fully bespoke, the payload budget is tight, or a component library would fight the design system rather than serve it.

**Contents:**

- What replaces the library
- Providers — a client boundary where behavior lives
- Dialog (focus trap + Escape free)
- DataTable, theming and dark mode
- RSC gotchas
- Validation

**Trade-off, stated honestly:** headless libraries give you the hard accessibility parts (focus trap, ARIA wiring, keyboard nav) for free — that's why you reach for them instead of raw `<div>`s — but you own every visual detail, every responsive breakpoint, and the DataGrid features (virtualization, filter UIs) a batteries-included library ships. For most CRUD apps, shadcn/ui or Mantine is less work. If you find yourself rebuilding a DataGrid from scratch, reconsider the decision.

## What replaces the library

| Library gives you | Here you use |
|---|---|
| Styled controls | **Your primitives** — Base UI or React Aria behavior + your CSS ([`styling`](../../styling/SKILL.md) owns this) |
| Theme + dark mode | **Design tokens** as CSS custom properties, from [`design/visual-identity`](../../../../../design/visual-identity/SKILL.md) — [`styling`](../../styling/SKILL.md) |
| DataGrid | `<table>` + **TanStack Table 9** (`useTable`, headless) + server paging via [`data-fetching`](../../data-fetching/SKILL.md); past 200 rendered rows `@tanstack/react-virtual` |
| Dialog service | **Base UI `AlertDialog` / `Dialog`** (or React Aria) — focus trap + `Escape` + ARIA free — as a `'use client'` primitive |
| Snackbar/toast | **`sonner`** — one `<Toaster />` mounted client-side |

**One headless library per app.** A new app takes Base UI (`@base-ui/react`, `render` prop) or React Aria; a project already on Radix (`asChild`) stays on Radix.

## Providers — a client boundary where behavior lives

There's no theme Context to mount (tokens are CSS), so a Server Component can render a purely-presentational primitive with no boundary. The interactive primitives (Dialog, Menu, Toast) are **`'use client'`**. The root layout mounts the `next-themes` provider and one `<Toaster position="top-right" closeButton />` inside it, exactly as in [`shadcn`](shadcn.md), except that `Toaster` comes from `sonner` directly.

## Dialog (focus trap + Escape free)

One primitive for every confirmation. The caller gives the title, which names the object, and the verb on the button:

```tsx
// src/components/ConfirmDialog.tsx
'use client';
import type { ReactNode } from 'react';
import { AlertDialog } from '@base-ui/react/alert-dialog';
import styles from './ConfirmDialog.module.css';

type Props = {
  trigger: string;
  title: string;
  confirmLabel: string;
  onConfirm: () => void;
  children: ReactNode;
  'data-testid': string;
};

export function ConfirmDialog({ trigger, title, confirmLabel, onConfirm, children, 'data-testid': testId }: Props) {
  return (
    <AlertDialog.Root>
      <AlertDialog.Trigger data-testid={`${testId}.Trigger`}>{trigger}</AlertDialog.Trigger>
      <AlertDialog.Portal>
        <AlertDialog.Backdrop className={styles.backdrop} />
        <AlertDialog.Popup className={styles.popup} data-testid={testId}>
          <AlertDialog.Title>{title}</AlertDialog.Title>
          <AlertDialog.Description>{children}</AlertDialog.Description>
          <AlertDialog.Close data-testid={`${testId}.Cancel`}>Cancel</AlertDialog.Close>
          <AlertDialog.Close onClick={onConfirm} data-testid={`${testId}.Confirm`}>{confirmLabel}</AlertDialog.Close>
        </AlertDialog.Popup>
      </AlertDialog.Portal>
    </AlertDialog.Root>
  );
}
```

```css
.backdrop { position: fixed; inset: 0; background: color-mix(in srgb, var(--color-text) 40%, transparent); }
.popup {
  position: fixed; inset: 0; margin: auto;
  width: min(100% - 2rem, 28rem); height: fit-content;
  padding: calc(var(--spacing) * 4); background: var(--color-surface); color: var(--color-text);
}
```

Base UI gives you the focus trap, `Escape`-to-close, focus return, scroll lock, and the `Title`/`Description` ARIA wiring, while every pixel is your CSS.

## DataTable, theming and dark mode

The grid is the `useTable` component of [`shadcn`](shadcn.md)'s "DataGrid" section with plain `<table>`, `<tr>` and `<td>` in place of the `Table*` parts; you write the filter UI yourself ([`data-grid`](../../data-grid/SKILL.md)). Tokens and the `.dark` swap are entirely [`styling`](../../styling/SKILL.md)'s: no component theme exists to configure.

## RSC gotchas

| Symptom | Cause | Fix |
|---|---|---|
| Hook/Context error | A headless primitive (or your stateful component) rendered without `'use client'` | `'use client'` on the interactive primitive/component |
| Focus escapes the dialog | Hand-rolled dialog, no focus trap | Use the headless library's Dialog — trap + Escape are free |
| Table janky at thousands of rows | Full list rendered without windowing | Server paging via `data-fetching`; `@tanstack/react-virtual` past 200 rows on screen |
| Toast does nothing | `<Toaster/>` not mounted, or called from the server | Mount `<Toaster/>` once client-side; call `toast()` from a client component |

**`data-testid`:** trivial — it's your JSX. Your primitives take a `data-testid` prop and compose suffixes, as above ([`test-ids`](../../test-ids/SKILL.md) rule for custom components).

## Validation

- `package.json` has one headless library; interactive primitives are `'use client'`; the toast host mounts once.
- A test of the dialog primitive opens it, closes it with `Escape`, finds focus back on the trigger, and confirms. The accessibility is on you here.
- The grid's `manual*` flags are set and a test asserts the state the query receives.
- Contrast, focus visibility and dark mode on screen: **unverified** unless an end-to-end test covers them.
