---
name: component-library
description: Use when picking or wiring a React component library (shadcn/ui + Tailwind, Mantine, MUI, Chakra) and its theme. Triggers "which component library". Not for hand-written CSS (styling).
disable-model-invocation: true
---

# React — Component Library (one-of-N family)

Picks and wires the UI component library that supplies your grids, dialogs, inputs, and theming. **One** library per app — mixing two doubles the CSS surface, the JS payload, and the theming story. This SKILL.md is the **decision matrix + shared rules**; the per-library setup/theming/DataGrid/service/RSC-boundary depth lives in `references/<library>.md` — read exactly one after you've chosen.

**Version rule:** detect the React/Next major first (`package.json`). Libraries move fast against the RSC model — a library's App-Router story (which components are client-only, whether it ships a Next integration package, how the theme survives Server Components) differs by *library* major. Current majors (December 2026): **shadcn/ui** on Tailwind 4, with **Base UI** as the base of a new app ([July 2026](https://ui.shadcn.com/docs/changelog/2026-07-base-ui-default)) · **MUI v9** ([post](https://mui.com/blog/introducing-mui-v9/); there is no v8 of Material UI) · **Mantine v9**, which needs React 19.2 ([v9.0.0](https://mantine.dev/changelog/9-0-0/)), or v8 on React 18 · **Chakra UI v3**. Pin the library major to your React/Next line and read the reference's version notes. A project on an older major keeps it; the upgrade is its own PR.

## The decision

```
Is this an EXISTING app already on a component library?
  YES → keep it. The library in the repo is the authority; changing it is a wholesale
        migration with its own justification, never a side effect of a feature.
  NO  ↓
Do you need a rich FREE component set (DataTable, DatePicker, Charts, 100+ hooks)
WITHOUT owning the component source?
  YES → Mantine         (largest free set + free DataTable, superb DX)            → references/mantine.md
  NO  ↓
Is Material Design itself the requirement (a brand or spec mandates it)?
  YES → MUI             (Material, largest ecosystem, MUI X DataGrid + paid tiers) → references/mui.md
  NO  ↓
Prefer an accessible style-props / recipe DX (Ark UI under the hood)?
  YES → Chakra UI v3                                                              → references/chakra.md
  NO  ↓
Is the design fully bespoke / minimal, with a design system you own end-to-end?
  YES → none            (headless: Base UI / React Aria + TanStack Table + your CSS) → references/none.md
  NO  → shadcn/ui       (DEFAULT — Base UI primitives + Tailwind; you own the code)  → references/shadcn.md
```

| Library | Cost | Look | Strength | RSC reality | Reference |
|---|---|---|---|---|---|
| **shadcn/ui** *(default)* | Free (you own the code) | Tailwind, fully themeable | Copy-in components on Base UI (new app) or Radix (where the project has it); you own the source, total control | Components are client where they use hooks (`'use client'` at the file top, generated for you); styling authority flips to **Tailwind** | [`shadcn`](references/shadcn.md) |
| **MUI (Material UI)** | Free (MIT); MUI X has a Pro tier | Material Design | Largest ecosystem, `theme` + `sx`, MUI X DataGrid (free + Pro), `@mui/material-nextjs` App-Router integration | Emotion runtime → interactive components are **client**; wrap in `'use client'` islands, use the Next integration for SSR style flush | [`mui`](references/mui.md) |
| **Mantine** | Free (MIT) | Neutral, modern | **Richest free set** + free `mantine-datatable`, 100+ hooks, best-in-class DX | Needs `'use client'` provider + `ColorSchemeScript` in the root layout; components are client | [`mantine`](references/mantine.md) |
| **Chakra UI v3** | Free (MIT) | Neutral, accessible | Style-props + recipes, Ark UI a11y primitives, strong theming | v3 provider is `'use client'`; `next-themes` for color mode | [`chakra`](references/chakra.md) |
| **none** | — | Fully custom | Zero component dep/payload; you own every primitive | You own the RSC boundary; headless primitives (Base UI/React Aria) are client; pairs with [`styling`](../styling/SKILL.md) | [`none`](references/none.md) |

**Default = shadcn/ui on Tailwind** unless a row above clearly fits better. It is the default because there is **no styled-component dependency and no paid tier** — the source is yours, the headless primitives carry the a11y, and everything MUI X gates behind Pro/Premium (multi-sort, column pinning, row grouping, aggregation, tree data) is free in the TanStack engine the [`data-grid`](../data-grid/SKILL.md) skill builds on. The cost is real and stated up front: **you own the component code forever** — upgrading a component means re-running `shadcn add` and merging your edits by hand, and you build the grid toolbar yourself. Pick **Mantine** when a rich free component set out of the box matters more than owning the source; **MUI** when Material Design is the requirement; **Chakra** for the style-props DX; **none** when the design is bespoke and any library would fight it.

**Brownfield never re-litigates this.** An existing MUI/Mantine/Chakra app keeps its library and its styling authority — the default applies to *new* apps. Introducing Tailwind alongside a CSS-in-JS library to "start migrating" is the G1 violation, not a migration plan.

## Cross-cutting rules (every library)

These hold regardless of which reference you read:

- **One library, and one primitive base, per app.** On shadcn read `components.json` before writing: `render` belongs to Base UI, `asChild` to Radix, and a project has one of them. Two libraries = two CSS resets fighting, two theme systems, two JS bundles. Migrate wholesale, never surface-by-surface.
- **The theme provider is a `'use client'` island mounted once at the root, not per page.** MUI's `ThemeProvider`, Mantine's `MantineProvider`, Chakra's `Provider` (and their dialog/toast portals) go once in a client `Providers` component rendered from `app/layout.tsx`. Because they rely on React Context + Emotion/CSS-in-JS runtime, they **cannot** render inside a Server Component — a `<Button onClick>` dropped into an RSC fails, because a function prop cannot cross from the server. This is the #1 App-Router gotcha; each reference states its exact form (and the Vite SPA lane has no RSC, so the provider just wraps `<App>`).
- **Interactive components live in Client Components.** A library button/menu/dialog with an `onClick`/state must sit under a `'use client'` boundary. Server Components render library components only when they're purely presentational (no hooks, no handlers). Decide the boundary in [`project-setup`](../project-setup/SKILL.md) — push `'use client'` to the leaves, never blanket a route.
- **Theme once, centrally.** One theme object / token set at the root; per-component color overrides are a smell. Dark mode is a theme concern — drive it from one toggle + system-preference detection (`next-themes` or the library's color-mode API), never per-component `dark:` guessing. The design source (palette, fonts) comes from [`design/visual-identity`](../../../../design/visual-identity/SKILL.md); [`styling`](../styling/SKILL.md) owns mapping it into the theme + CSS variables.
- **`data-testid` on library controls forwards through the component's rest-props / slot props** to the rendered root. The exact prop per library (`data-testid` passthrough, `slotProps`, `component`) and the caveats live in [`test-ids`](../test-ids/SKILL.md)'s matrix — this skill and that one are kept consistent on purpose.
- **DataGrid: server-side paging/sort/filter by default.** Every library's grid can drive paging/sorting/filtering off a server callback — use it for anything past a few hundred rows; client-side load of a full table is the default anti-pattern. The grid calls a [`data-fetching`](../data-fetching/SKILL.md) function — it's a consumer, not a data owner. Deterministic default sort with a unique tiebreaker is a [`ui-rules`](../ui-rules/SKILL.md) rule.
- **Don't wrap library controls in `App*` wrappers** just to set defaults or carry test ids — pass `data-testid` inline (testability Rule 1); use the theme for defaults.

## Anti-patterns

The smells (two libraries, a library control in a Server Component, a provider per page, scattered colour overrides, a client-paged full table, an `AppButton` testid wrapper, Tailwind atop a CSS-in-JS theme) are the inverse of the cross-cutting rules above and of the fe-react rule files `react.md` and `react-styling.md` (project copies in `.claude/rules/fe-react/`, or `frontend/react/skills/rules/`; `/fe-react:rules` installs them). One more, owned here: **pin the library's major to the React/Next line** and read the reference's version notes.

## Workflow

1. **Choose** via the decision tree. State the reason (one line) in the architecture decision record ([`project-setup`](../project-setup/SKILL.md) Step-1 output).
2. **Read the one `references/<library>.md`** — packages, provider/`'use client'` wiring, theme + dark mode, DataGrid, dialog/toast services, RSC gotchas.
3. **Wire the provider once** as a client island off the root layout; register the Next integration where the library ships one (MUI).
4. **Theme centrally** from the [`design/visual-identity`](../../../../design/visual-identity/SKILL.md) output via [`styling`](../styling/SKILL.md); wire the dark-mode toggle + system-preference watch.
5. **Verify** with the checks below and the ones that close the reference.

## Validation

- The project's own build and typecheck scripts (run with the package manager `packageManager` names) clean; the theme/dialog/toast providers mount once, at the root.
- `package.json` holds one component library and one headless primitive library.
- A component test opens the dialog, confirms, and sees the toast; a second one covers the failed result.
- The DataGrid pages, sorts, and filters **server-side**: a test asserts the query its callbacks produce, one page at a time.
- A test finds each library control by its `data-testid`, so the id reached the rendered root.
- Dark mode following the system preference, and no light→dark flash on reload, need a real browser: report them as **unverified** unless an end-to-end test covers them.
