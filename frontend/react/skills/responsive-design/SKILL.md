---
name: responsive-design
description: Use when a React layout must adapt across screen sizes (breakpoints, CSS Grid/Flexbox, container queries). Triggers "make this page responsive". Not for tokens or dark mode (styling).
disable-model-invocation: true
---

# React — Responsive design (breakpoints, grids, cross-breakpoint alignment)

Owns **how a React app adapts to viewport width**: the breakpoint contract, the layout system that reflows
(library grid vs your own CSS), the patterns (nav collapse, table→card, drawer), and the discipline that keeps
elements **aligned with each other when a breakpoint flips**. [`styling`](../styling/SKILL.md) owns the CSS
mechanics this rides on (CSS Modules, tokens, mobile-first); this skill owns the responsive *strategy and layout*.

**Version rule:** everything here is CSS/markup-level and identical across React majors. Two edges are version-sensitive: **Tailwind 4
holds the breakpoints in CSS** (`@theme`), where Tailwind 3 had `theme.screens`; and the **RSC/SSR caveat** (below): a JS
breakpoint hook runs in a Client Component and must not cause a hydration mismatch.

## The breakpoint contract — one definition, three consumers

Breakpoints are a **contract**, not a per-file choice. Define them **once**, and make every consumer read that
one source: your CSS, your TS (when client components branch on width), and the QA suite.

On the Tailwind lane the contract is the `--breakpoint-*` variables. The defaults (`sm` 40rem, `md` 48rem, `lg` 64rem, `xl` 80rem, `2xl` 96rem) need no code. Write only what differs:

```css
/* src/app/globals.css */
@theme static {
  --breakpoint-3xl: 120rem;
  --breakpoint-2xl: initial;
}
```

`3xl:` now exists as a prefix and `2xl:` does not. Keep the unit `rem`, like the defaults: with mixed units the generated queries can sort in the wrong order.

```ts
// src/lib/breakpoints.ts: the pixel mirror, for client components and the QA suite
export const breakpoints = { sm: 640, md: 768, lg: 1024, xl: 1280 } as const;

export const minWidth = (name: keyof typeof breakpoints) => `(min-width: ${breakpoints[name] / 16}rem)`;
```

Rules:
- **Adopt ONE breakpoint set and mirror it everywhere.** On the Tailwind lane it is `@theme`, read by the utilities'
  prefixes and by your own CSS: `@variant md { … }`, or `@media (width >= theme(--breakpoint-md))`; a CSS Module needs
  `@reference "../../app/globals.css";` at its top for either. On a CSS-in-JS library, adopt **ITS** values wholesale —
  MUI's `theme.breakpoints.values` (`xs 0 / sm 600 / md 900 / lg 1200 / xl 1536`), Mantine's `theme.breakpoints`
  (`sm` 48em / `md` 62em / `lg` 75em), Chakra's tokens. Either way you never introduce a second set. With neither, write
  the four values above in plain media queries; a media query cannot read `var()`.
- **Breakpoints are content-driven, few, and named** — add one where the *layout* breaks, not per device
  ("tablet"). 3–4 is the norm; a 5th needs a reason.
- **Mobile-first `min-width` queries only** (per [`styling`](../styling/SKILL.md)); mixing `min-` and
  `max-width` on the same boundary creates the 1px overlap/gap bugs QA's boundary tests exist to catch.

## Layout system decision — off-the-shelf grid vs your own CSS

```
On the default lane (shadcn/ui + Tailwind)?
  YES → Tailwind's grid/flex utilities with breakpoint prefixes are the DEFAULT
        (`grid grid-cols-1 md:grid-cols-2 gap-4`); `@container` + `@md:` when the component
        must respond to ITS OWN box rather than the viewport.
  NO  ↓
CSS-in-JS component library present (MUI / Mantine / Chakra)?
  YES → its responsive grid + visibility props are the DEFAULT for page/section layout
        (MUI `<Grid size={{ xs: 12, md: 6 }}>` · Mantine `<Grid>`/`<SimpleGrid>` · Chakra `<SimpleGrid>`).
        Drop to raw CSS Grid/Flexbox (CSS Modules) for bespoke regions the 12-col model fights.
  NO  → CSS Grid for 2-D page layout, Flexbox for 1-D rows/toolbars — in CSS Modules, tokens for gaps.
Component must adapt to its CONTAINER (card in sidebar vs main)? → container query, either branch.
```

| Tool | Use for | Not for |
|---|---|---|
| Library grid (`MUI Grid`/`Mantine Grid`/`Chakra SimpleGrid`) | Page/section scaffolding, forms, card grids | Pixel-precise bespoke regions; nested grids >2 deep |
| Library visibility (`sx={{ display: { xs: 'none', md: 'block' } }}`, Mantine `visibleFrom`/`hiddenFrom`) | Hiding whole regions per breakpoint in library-heavy markup | Fine-grained styling (that's CSS) |
| **CSS Grid** (CSS Modules) | 2-D bespoke layout; `auto-fit`/`minmax` self-reflowing card grids | — |
| **Flexbox** | 1-D rows: toolbars, nav, button groups | Whole-page 2-D layout |
| **Container queries** (`container-type: inline-size`) | Reusable components that must adapt to *where they sit* | Page-level layout (viewport queries) |

Prefer **intrinsically responsive** CSS that needs no breakpoint at all — it can't misalign at a boundary, and it
works in a Server Component with zero JS (`min(16rem, 100%)` keeps a narrow container from overflowing):

```css
/* ProductGrid.module.css — reflows 4→3→2→1 with zero media queries, no JS */
.grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(16rem, 100%), 1fr)); gap: calc(var(--spacing) * 4); }
```

## Cross-breakpoint alignment — one grid owns the layout

The "elements drift apart when the screen shrinks" bug has one root cause: **siblings each carrying their own
media queries** instead of one parent owning the geometry. The fix is structural:

- **One grid container per region owns columns and gaps; children only span tracks.** When the breakpoint flips,
  the *container's* `grid-template-columns` changes once and every child reflows together — nothing can drift.
- **Shared edges come from shared tracks/tokens**, never per-child margins tuned per breakpoint. Gutters are
  `gap-4` or a token on the container; a child with its own `margin-left` compensation is the smell.
- **Never reposition siblings independently at a breakpoint** (`.a { margin-top: 12px }` at `md` to "line up"
  with `.b`). If two elements must stay aligned, put them in the same grid and let `grid-row`/`grid-column`
  express it.
- Reordering at a breakpoint uses `grid-template-areas` (or grid `order` sparingly) — **DOM order stays the
  reading/tab order** ([`accessibility`](../accessibility/SKILL.md) owns why; visual `order` never reorders focus).
- No fixed pixel widths/heights on content regions — `minmax()`, `fr`, and content sizing; a fixed width is what
  *forces* overflow at the next width down.

## Responsive patterns

| Pattern | Recipe |
|---|---|
| **Nav collapse** (full bar ⇄ hamburger/drawer) | The **hamburger is a small-screen affordance, not a default** — show top-level items as a visible horizontal bar wherever there's room ([`ui-rules`](../ui-rules/SKILL.md): don't hide nav when you can show it), collapse to the drawer only **below** the nav breakpoint. Prefer a **CSS visibility swap** (both variants in markup, media query flips them) so it works in a Server Component with no JS; the drawer open state is the only `'use client'` part. Library: MUI `Drawer` + `useMediaQuery`, Mantine `Burger` + `Drawer`. |
| **Sticky header** | `position: sticky; top: 0` (pure CSS, SSR-safe) improves reach to nav/actions on long pages; keep it **short**, optionally shrink on scroll (an `IntersectionObserver` in a `'use client'` component, observer disconnected in the effect's return). Don't make it so tall it eats the mobile viewport. |
| **Table → cards** on narrow | Prefer one structure restyled with CSS (grid-areas per row); a genuinely different mobile DOM is a per-surface decision — mind duplicate-content cost. Library grids: hide low-value columns first per breakpoint ([`ui-rules`](../ui-rules/SKILL.md) owns which columns matter). |
| **Sidebar → drawer / stacked** | Grid container swaps `grid-template-areas` at the breakpoint; the sidebar component itself is unchanged. |
| **Form density** | Multi-column library/CSS grid collapsing to one column; labels stay above inputs at all widths (no layout-dependent label position). |
| **Images/media** | The box is this skill's: `max-width: 100%; height: auto`, or a grid track. `sizes`, `srcset`, formats, weight and priority → [`performance`](../performance/SKILL.md). `sizes` must state the same breakpoints as the layout. |

## JS breakpoint logic, SSR and hydration — the React-specific caveat

CSS handles ~90% of responsive. For the rest (structurally different DOM per width) React offers **JS breakpoint
hooks** — MUI `useMediaQuery`, Mantine `useMatches`/`use-media-query`, or your own `matchMedia` hook. They are
**client-only and hydration-sensitive**:

- **Server Components / SSR know nothing about the viewport.** They render once on the server with no window. Any
  width-dependent branching must be **pure CSS** on a server-rendered surface, or gated to run after mount in a
  Client Component. A `useMediaQuery` called during SSR returns its default (usually `false`) on the server.
- **Hydration mismatch.** If the server renders the `false` branch and the client's first render disagrees, React reports
  a mismatch and may flash the wrong variant. Prefer the **CSS visibility swap** (no JS, no mismatch). Otherwise read the
  query through `useSyncExternalStore`, whose server snapshot is also what hydration uses. No mount guard and no
  `setState` in an effect is needed:

  ```ts
  // src/hooks/useMediaQuery.ts
  import { useSyncExternalStore } from 'react';

  export function useMediaQuery(query: string): boolean {
    return useSyncExternalStore(
      (onChange) => {
        const list = window.matchMedia(query);
        list.addEventListener('change', onChange);
        return () => list.removeEventListener('change', onChange);
      },
      () => window.matchMedia(query).matches,
      () => false,
    );
  }
  ```

  Call it as `useMediaQuery(minWidth('md'))`: a `rem` query follows the user's font size, as the CSS does. The server
  renders `false`, so `false` is the **mobile variant**, and a desktop shows it for a moment. On MUI use its
  `useMediaQuery(query, { defaultMatches, ssrMatchMedia })`.
- **CSS-swap duplicates DOM; JS-swap runs only after mount.** Duplicate both variants in markup (CSS swap) when
  the region is small (nav links); for big surfaces (two table layouts) prefer one restyled structure, and only
  reach for a JS swap in an already-`'use client'` surface.

## The QA handshake

The qa peer skill `qa/typescript/skills/responsive-testing` boundary-tests (bp−1/bp) whatever this skill defines.
Make that possible:

- **Publish the breakpoint contract** — the `breakpoints.ts` mirror above is exactly what the QA
  suite imports (or reads from `theme.breakpoints.values`); changing a breakpoint without telling QA breaks the
  boundary matrix, so it lives in one reviewed place.
- **Both variants of a swap carry stable, variant-suffixed testids** (`Nav.Desktop` / `Nav.Hamburger`) — per
  [`test-ids`](../test-ids/SKILL.md). QA asserts the visible one **and** the hidden one; unlabeled variants
  make that impossible.
- Every width must hold the invariant QA checks everywhere: **no horizontal overflow**.

## Rules

The standards this skill's output must meet are the fe-react rule file `react-styling.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

Beyond the rule files, this skill's own rules:

- **One breakpoint set app-wide**, held in `@theme` + a TS mirror; with a library, *its* values are the set — never a second system beside it.
- **Never `min-` + `max-` on one boundary**; no desktop-first `max-width` cascade bolted onto a mobile-first codebase.
- **One grid container owns each region's geometry** — children span tracks, never self-position per breakpoint; no per-sibling margin tuning to re-align.
- **Server-rendered surfaces are CSS-responsive only**; JS breakpoint hooks only when the DOM must differ, in `'use client'`, with a hydration-safe mobile-first default (or `ssrMatchMedia`).
- **Variant swaps: both variants testid-labeled**; no duplicated full-page DOM variants for big surfaces.
- **No fixed dimensions on content regions**; images responsive (`sizes` / `max-width: 100%`).

## Validation

- `git grep -nE '@media[^{]*[0-9](px|rem|em)' -- '*.css'` finds only the documented widths, and every value in
  `breakpoints.ts` is its `--breakpoint-*` times 16.
- A test of the JS branch, with `matchMedia` stubbed: the server render is the mobile variant, it hydrates with no
  recoverable error, it follows a change, and it removes its listener on unmount.
- Both variants of every swap are in the rendered markup with their test ids.
- Overflow from 320px up, the swap at bp−1 and bp, and the layout without JavaScript need a real browser: they are the QA
  suite's boundary tests, and until those ran they are reported as **unverified**.
