# Chakra UI v3

Free (MIT), accessible component library with a **style-props + recipes** DX. v3 is a **complete rewrite on Ark UI** (headless, WAI-ARIA primitives) with a Panda-inspired styling system. Pick this when you want the ergonomic style-props/recipe API and strong out-of-the-box accessibility.

**Contents:**

- Version
- Setup
- Provider — a `'use client'` island, once at the root
- Theming + dark mode
- DataGrid — Chakra has none; compose or bring one
- Dialog + toaster
- RSC gotchas
- Validation

## Version

**Chakra v3** ([Announcing v3](https://chakra-ui.com/blog/announcing-v3)) is a breaking rewrite — the API, theming (`createSystem`), and imports differ substantially from v2, and most snippets online are still v2. Verify you're reading v3 docs. v3 works with React 18 and 19 and with Next 16. It uses **Emotion** under the hood (CSS-in-JS runtime) — same client-boundary consequence as MUI.

## Setup

```bash
pnpm add @chakra-ui/react @emotion/react next-themes
pnpm dlx @chakra-ui/cli snippet add toaster     # components/ui/toaster.tsx, your code
```

`next-themes` drives color mode (v3 delegates dark mode to it rather than owning a color-mode manager). In the generated `toaster.tsx` change `placement: "bottom-end"` to `"top-end"`: the house notification sits top-right. In `next.config.ts` add `experimental: { optimizePackageImports: ['@chakra-ui/react'] }`, which Chakra's Next.js guide recommends.

## Provider — a `'use client'` island, once at the root

`ChakraProvider` uses Context + Emotion, so it's a Client Component. This replaces the CLI's `provider` snippet, whose theme is the default one:

```tsx
// src/app/providers.tsx
'use client';
import type { ReactNode } from 'react';
import { ChakraProvider } from '@chakra-ui/react';
import { ThemeProvider } from 'next-themes';
import { Toaster } from '@/components/ui/toaster';
import { system } from './theme';

export function Providers({ children }: { children: ReactNode }) {
  return (
    <ChakraProvider value={system}>
      <ThemeProvider attribute="class" defaultTheme="system" disableTransitionOnChange>
        {children}
        <Toaster />
      </ThemeProvider>
    </ChakraProvider>
  );
}
```

```tsx
// src/app/layout.tsx
import type { ReactNode } from 'react';
import { Providers } from './providers';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body>
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
```

**Vite SPA lane:** same `Providers`, wrapping `<App/>` in `main.tsx`.

## Theming + dark mode

v3 theming is `createSystem` + `defaultConfig` — define tokens (colors, fonts, semantic tokens) in the config, fed from [`design/visual-identity`](../../../../../design/visual-identity/SKILL.md) ([`styling`](../../styling/SKILL.md) maps them). Every value sits in a `{ value }` object:

```tsx
// src/app/theme.ts
import { createSystem, defaultConfig, defineConfig } from '@chakra-ui/react';

const config = defineConfig({
  theme: {
    tokens: {
      colors: { brand: { 500: { value: '#1867c0' } } },
      fonts: { body: { value: 'var(--font-body), sans-serif' } },
    },
    semanticTokens: {
      colors: { canvas: { value: { base: '{colors.white}', _dark: '{colors.gray.900}' } } },
    },
  },
});

export const system = createSystem(defaultConfig, config);
```

**Dark mode:** `next-themes` with `attribute="class"` toggles a `.dark` class; `_dark` conditions in semantic tokens resolve automatically. Toggle with `useTheme()` (`setTheme('dark'|'light'|'system')`) from a client control; `defaultTheme="system"` follows the OS, and `suppressHydrationWarning` on `<html>` covers the class it sets before React starts. Author the dark palette deliberately ([`styling`](../../styling/SKILL.md)).

## DataGrid — Chakra has none; compose or bring one

Chakra ships primitives (`Table`, `Pagination`), **not** a feature-complete DataGrid. For a real grid, use the `useTable` component of [`shadcn`](shadcn.md)'s "DataGrid" section (**TanStack Table 9**, server-driven off a [`data-fetching`](../../data-fetching/SKILL.md) call) with Chakra's parts in place of shadcn's: `Table.Root`, `Table.Header`, `Table.Row`, `Table.ColumnHeader`, `Table.Body`, `Table.Cell`. (If a batteries-included grid matters more than the style-props DX, reconsider **Mantine**.)

## Dialog + toaster

`Dialog` with `role="alertdialog"` for a destructive confirmation. `Backdrop`, `Positioner` and `Content` are all yours to render; without `Positioner` the content is not placed. `onDelete` is the feature's Server Action, or a mutation, that returns a result:

```tsx
// src/features/orders/DeleteOrderButton.tsx
'use client';
import { useState } from 'react';
import { Button, Dialog, Portal } from '@chakra-ui/react';
import { toaster } from '@/components/ui/toaster';
import type { DeleteOrder, OrderSummary } from '@/features/orders';

export function DeleteOrderButton({ order, onDelete }: { order: OrderSummary; onDelete: DeleteOrder }) {
  const [open, setOpen] = useState(false);

  async function confirm() {
    const { ok } = await onDelete(order.id);
    if (!ok) {
      toaster.error({ title: `Order ${order.reference} was not deleted. Try again.`, duration: Infinity, closable: true });
      return;
    }
    setOpen(false);
    toaster.success({ title: `Order ${order.reference} deleted` });
  }

  return (
    <Dialog.Root role="alertdialog" open={open} onOpenChange={(event) => setOpen(event.open)}>
      <Dialog.Trigger asChild>
        <Button colorPalette="red" data-testid="Orders.Delete">Delete</Button>
      </Dialog.Trigger>
      <Portal>
        <Dialog.Backdrop />
        <Dialog.Positioner>
          <Dialog.Content data-testid="Orders.DeleteDialog">
            <Dialog.Header>
              <Dialog.Title>Delete order {order.reference}?</Dialog.Title>
            </Dialog.Header>
            <Dialog.Body>This cannot be undone.</Dialog.Body>
            <Dialog.Footer>
              <Dialog.ActionTrigger asChild>
                <Button variant="outline" data-testid="Orders.DeleteCancel">Cancel</Button>
              </Dialog.ActionTrigger>
              <Button colorPalette="red" onClick={confirm} data-testid="Orders.DeleteConfirm">Delete order</Button>
            </Dialog.Footer>
          </Dialog.Content>
        </Dialog.Positioner>
      </Portal>
    </Dialog.Root>
  );
}
```

Chakra composes with `asChild` (Ark UI), like Radix and unlike Base UI.

## RSC gotchas

| Symptom | Cause | Fix |
|---|---|---|
| Context/hook error in a Server Component | An interactive Chakra component in an RSC | Move under a `'use client'` boundary; provider is a client island |
| Color-mode flash on load | `next-themes` not wired, or `suppressHydrationWarning` missing on `<html>` | Wrap in `next-themes` `ThemeProvider`, add `suppressHydrationWarning` |
| Hydration error under Turbopack | Known to Chakra's Next.js guide | Add `--webpack` to the `dev` and `build` scripts, as the guide says |
| v2 snippets don't compile | v3 is a rewrite — different imports/theming API | Read v3 docs; `createSystem`, not `extendTheme` |
| Missing a real DataGrid | Chakra has primitives only | Compose `Table` + TanStack Table (server-driven) or pick Mantine |

**`data-testid` on Chakra controls:** inline `data-testid="..."` forwards to the rendered root; for compound parts, put it on the specific part (`Dialog.Content`, `Table.Row`). Full rules in [`test-ids`](../../test-ids/SKILL.md).

## Validation

- `ChakraProvider value={system}` + `next-themes` mount once in a client island; `<html>` has `suppressHydrationWarning`.
- `git grep -nE 'extendTheme|useToast\b|ModalOverlay'` finds nothing: those are v2.
- A test opens the dialog, confirms, and sees the toast; a second one returns `{ ok: false }` and finds the dialog still open.
- The composed grid's `manual*` flags are set and a test asserts the state the query receives.
- No color-mode flash or hydration error on load: **unverified** unless an end-to-end test covers it.
