---
name: accessibility
description: Use when making React components accessible (semantic markup, focus on navigation, keyboard + ARIA, live regions). Triggers "make this component accessible". Not for scans (accessibility-testing).
disable-model-invocation: true
---

# React — Accessibility

Standardizes **authoring** accessible React UIs. Targets **WCAG 2.2 AA** as the baseline. The house rule: **lean on the platform** (real `<button>`, `<a href>`, `<dialog>`, `<label>`), reach for ARIA only when no semantic element exists, take complex widgets from the component library's headless base (Base UI, Radix or React Aria), and manage the one thing an SPA/App-Router app breaks that a classic page load gave for free — **focus and announcement on navigation**.

**Boundary — authoring, not scanning.** This skill makes the app accessible as you build it. *Verifying* it (automated axe/Lighthouse scans, WCAG audit gates in CI, screen-reader regression) is qa's `accessibility-testing` — a **peer** the orchestrator invokes separately, never loaded here. `eslint-plugin-jsx-a11y` in the dev loop is fine and expected (it catches the easy mistakes as you type); the *runtime* scan + CI gate is QA's. Build accessible; let QA prove it.

**What of WCAG 2.2 is *not* here.** Nine criteria are new in 2.2 and most are **design decisions made before this skill runs** — target size (2.5.8), a non-drag alternative (2.5.7), accessible authentication (3.3.8), redundant entry (3.3.7), consistent help (3.2.6), focus not obscured (2.4.11/2.4.12) and focus appearance (2.4.13). They belong to `design/accessible-by-design`; this skill implements what that decided (the focus token, the alternative control, the carried-forward value) and never invents it. A build cannot reach 2.2 AA from this file alone.

**Version rule:** the accessibility *concepts* are version-agnostic. a `ref` is a plain prop on React 19; on 18 wrap with `forwardRef`. The **navigation-focus gap** is the same on the App Router and the Vite SPA lane (React Router).

## Lean on the platform

Most a11y bugs come from re-implementing in `<div>` what the browser gives free. The browser does focus, keyboard, ARIA mapping, and form submission correctly — the moment you replace them, you own them.

| Want | Use — not |
|---|---|
| Click **and** keyboard activation | `<button>` — never `<div onClick>` (no focus, no Enter/Space, no role) |
| Navigate to a URL | `<a href>` / `<Link href>` / `<NavLink>` — never a click-handler-only `router.push` on a `<div>` (also a [`component-writer`](../component-writer/SKILL.md) rule) |
| Submit a form | `<button type="submit">` inside `<form>` |
| Modal dialog | the library's dialog, or native `<dialog>` (focus trap + Esc for free) — never a `<div>` overlay |
| Label a control | `<label htmlFor>` / wrap — never placeholder-as-label |
| Loading | `aria-busy="true"` + a visible indicator |
| Page regions | `<nav>` / `<main>` (one) / `<footer>` — the `navigation`/`main`/`contentinfo` landmarks let a screen reader jump between regions; never rebuild them from `<div>`s |
| A link that opens a new tab | real `<a target="_blank" rel="noopener">` **plus** a visible "opens in new tab" cue and an `aria-label` suffix ("… (opens in new tab)") — emission is [`component-writer`](../component-writer/SKILL.md)'s |

**Landmarks come from the elements.** Wrap the header nav in `<nav>`, the primary content in a single `<main id="main-content">`, and the footer in `<footer>` — that gives screen-reader users a region map for free (and satisfies the [`ui-rules`](../ui-rules/SKILL.md) footer/nav conventions). Add `aria-label` to distinguish multiple `<nav>`s ("Primary", "Breadcrumb").

**First rule of ARIA: don't use ARIA if a semantic element will do.** ARIA is a patch for missing semantics — a wrong `role`/`aria-*` is worse than none. Reach for it only for custom widgets with no native equivalent, live regions, and relationships (`aria-describedby`/`aria-controls`/`aria-labelledby`). When you must, follow the **ARIA Authoring Practices Guide (APG)** patterns verbatim.

## Focus management under client-side navigation — the SPA/App-Router gap

A classic full-page load moves focus to the top and the screen reader announces the new document. A client-side navigation (`next/link`, React Router `<Link>`) **patches the DOM in place: focus stays where it was**, often on a now-removed link. **Next.js announces the new page** by itself, from `document.title`, then the `<h1>`; it does not move focus. The Vite lane does neither, so there a polite live region (below) also gets the new title.

**1. On route change, move focus to `<main>`.** One small client component in the root layout, beside the content:

```tsx
// src/components/RouteFocus.tsx
'use client';
import { useEffect, useRef } from 'react';
import { usePathname } from 'next/navigation';

export function RouteFocus() {
  const pathname = usePathname();
  const focusedPathname = useRef(pathname);
  useEffect(() => {
    if (focusedPathname.current === pathname) return;
    focusedPathname.current = pathname;
    document.getElementById('main-content')?.focus();
  }, [pathname]);
  return null;
}
```

```tsx
// src/app/layout.tsx, inside <body>
<a href="#main-content" className="sr-only focus:not-sr-only" data-testid="Shell.SkipLink">Skip to content</a>
<main id="main-content" tabIndex={-1}>{children}</main>
<Suspense fallback={null}>
  <RouteFocus />
</Suspense>
```

- It compares pathnames instead of remembering "first render": the first load keeps its focus, in Strict Mode too, where effects run twice.
- The `<Suspense>` is required with Cache Components: on a route whose params are unknown at build time, `usePathname` suspends, and without a boundary the build fails. On Vite use `useLocation().pathname` and no boundary.
- The focus target needs `tabIndex={-1}` so it can receive programmatic focus without entering the tab order.
- The **skip link** is the first focusable element and stays invisible until focused; without Tailwind, write those two states in `globals.css`.

**2. Programmatic focus after a context change** — reveal a panel, show an error summary, focus the first invalid field on submit. Attach a `ref` and call `.focus()` in an effect that runs after the state change.

Use the `autoFocus` attribute only for a page's single primary input; scripted focus for everything conditional (a stray `autoFocus` traps screen-reader users).

**3. Dialogs — trap while open, restore on close.** The component library's `Dialog` traps focus, closes on `Esc`, restores focus to the trigger and sets the roles. Without a library, a native `<dialog>` opened with `showModal()` keeps focus inside and closes on `Esc`. **Never hand-roll a focus trap.** What is left to you: a title that names the dialog, and a trigger that still exists on close (after a delete, focus the list's heading).

## Live-region announcements

Focus handles "where am I"; a **live region** handles "something just happened" without moving focus. Render a persistent, visually-hidden region and write to it:

```tsx
<div role="status" aria-live="polite" className="sr-only">{announcement}</div>
```

It says "Order saved.", "12 results loaded." or "Filter applied, 0 matches."

- `aria-live="polite"` / `role="status"` — waits for a pause (async results, save confirmations, result counts). `role="alert"` / `aria-live="assertive"` — interrupts (errors only; use sparingly).
- The region must exist in the DOM **before** you write to it — mounting the whole node at announce time doesn't announce. Update its text content, not its presence.
- A component library's snackbar/toast is often already a live region — verify (`role="status"`) rather than double-announcing.

## Keyboard + ARIA in custom widgets — use a library

The complex APG patterns (combobox, menu, tabs, tree, listbox) have changed across spec revisions and are easy to get subtly wrong. **Use the component library's**, which on shadcn means the project's base (Base UI for a new app, Radix where it exists), or React Aria, rather than hand-rolling — they ship the correct roles, key maps, roving tabindex, and focus management:

| Widget | Reach for | What it handles |
|---|---|---|
| Dialog / Modal | the library's `Dialog` / `AlertDialog`, native `<dialog>` | focus trap, `Esc`, restore, `aria-modal` |
| Menu / Dropdown | the library's `DropdownMenu` / `Menu` | `↑↓` move, `Enter`/`Space`, `Esc`, type-ahead, roving tabindex |
| Tabs | the library's `Tabs` | `←→` between tabs, `aria-selected`, `aria-controls` (Base UI selects on `Enter`, Radix on the arrow) |
| Combobox / Autocomplete | Base UI `Combobox` or React Aria `ComboBox`; Radix has none | `↓` open, options, `Enter` commit, `Esc`, `aria-activedescendant` |
| Tree | React Aria `Tree` | `↑↓` nodes, `←→` collapse/expand, roving tabindex |

If you genuinely must build one, follow the **APG** for that widget: correct `role`, the expected key map, and **roving tabindex** (one stop for the group, arrows move within — never make every child tabbable).

Baseline for **every** interactive element: reachable by `Tab`, activates on `Enter` (links/buttons) or `Space` (buttons/checkboxes), a visible **focus indicator** (never `outline:none` without a replacement — [`styling`](../styling/SKILL.md) owns `:focus-visible`), logical DOM tab order (avoid `tabIndex > 0`).

## Images & icons

| Purpose | Render |
|---|---|
| Conveys meaning (photo, chart) | `<img alt="<concise description>" />` (Next `<Image alt>`) |
| Decorative | `alt=""` (empty alt — screen reader skips) — **missing** `alt` is a bug; empty is intentional |
| Icon paired with visible text | `<svg aria-hidden="true">` (the text is the label) |
| Icon-only button | `<button aria-label="Delete order"><TrashIcon aria-hidden="true"/></button>` |

## Display-level a11y (ui-rules cross-cut)

These are the most-missed rules and they scale badly through shared components — one omission multiplies across every grid:

- **Every icon-only button gets an accessible label** (`aria-label`). A bare `<IconButton><TrashIcon/></IconButton>` announces nothing. The **shared grid's row actions** are the highest-leverage spot: one missing label there un-labels *every* grid — fix it on the shared component ([`ui-rules`](../ui-rules/SKILL.md) renderer unification). This label is a **separate** attribute from the `data-testid` [`test-ids`](../test-ids/SKILL.md) owns — never mirror one into the other.
- **Never signal state by color or icon alone** (a red dot, a green check). ~1 in 12 men can't distinguish red/green; a screen reader sees nothing. Pair every color/icon state with **text or a labeled tooltip** ("Active", "Failed"). The **current nav location** is a state too — mark the active item with more than color (weight, an indicator, and `aria-current="page"` on the active `<Link>`).
- **Contrast** — check muted/secondary text and active/hover/selected-row colors against the **actual backgrounds** they render on (a token that passes on white can fail on a striped-row or brand-tinted surface). WCAG 2.2 AA: **4.5:1** body text, **3:1** large text (≥24px, or ≥19px bold) and UI-component/graphic boundaries (input borders, icons, focus rings). **Re-verify every pair in dark mode** — a ratio that passes on a light surface routinely fails on a dark one, so dark tokens get their own check, not a reuse. Token *definition* is [`styling`](../styling/SKILL.md)'s; *whether it passes* is this skill's.
- **Consistency within a control group** — if one row action has a tooltip, its siblings must too; if one is icon+label, the group is.
- **`prefers-reduced-motion`** must be honored on non-essential animation ([`animation`](../animation/SKILL.md) owns the mechanics; this skill owns that it's required).

## React-specific traps

- **`role="button"` on a `<div>`** with `onClick` but no `onKeyDown` — keyboard users can't activate. Use a real `<button>`.
- **`aria-hidden="true"` on a focusable element** — the screen reader hears nothing but the keyboard still lands on it (silent trap).
- **Live region added at render time** — it must be in the DOM *before* the message appears or the SR misses it.
- **Defensive `'use client'` everywhere** dragging semantic server-rendered markup client-side (also a [`performance`](../performance/SKILL.md) cost) — keep semantic content in Server Components.
- **`<select>` replaced by a clever `<div>` dropdown** — the native `<select>` is highly accessible; don't.
- **`outline: none`** without a `:focus-visible` replacement.

## Rules

The standards this skill's output must meet are the fe-react rule files `react.md`, `react-forms.md` and `react-styling.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

Beyond the rule files, this skill's own rules:

- **A skip-to-content link** in the layout and **one `<h1>` per page**, so route-change focus has a target.
- **One persistent polite live region** for async results and counts, mounted before it announces; `role="alert"` for errors only, never `assertive` for routine updates.
- **A hand-rolled composite widget** (only where no library has one) follows the APG with a roving tabindex; never a `<select>` re-implemented as a `<div>`.
- **`aria-current="page"`** on the active nav item; `aria-label` on repeated `<nav>`s; icons beside text are `aria-hidden`, and nothing focusable is.
- **Contrast checked on the real background** and re-checked in dark mode; consistency within a control group.
- **Nothing important revealed on `:hover` alone** (tooltips, truncated values); pair it with focus or show it by default.
- **`eslint-plugin-jsx-a11y`** in the dev loop. **Do not run axe/Lighthouse here** — hand that to qa `accessibility-testing`.

## Validation

Assert these in component tests (RTL + `userEvent`), never by driving a browser:

- **Keyboard:** each key flow works with `tab()` and `keyboard()` alone: reach it, operate it, leave it.
- **Route change:** a new pathname puts focus on `<main>`; the first render does not.
- **Dialog:** focus enters it, `Esc` closes it, focus returns to the trigger.
- **Async result:** the `role="status"` region is there before the action and holds the message after it; focus has not moved.
- **Names:** every control is found by `getByRole` with its accessible name, icon-only buttons included, and a state is found as text.
- **Contrast** is computed from the token values, in both modes.

**Unverified** until qa `accessibility-testing` ran: what a screen reader says, 200% zoom, forced-colors mode and the automated WCAG scan.
