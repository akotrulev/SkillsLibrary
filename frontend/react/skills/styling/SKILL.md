---
name: styling
description: Use when writing CSS for a React app (Tailwind 4 theme, CSS Modules, tokens, type scale, dark mode). Triggers "scope this component's CSS". Not for library theming (component-library).
disable-model-invocation: true
---

# React — Styling (CSS Modules, tokens, dark mode, the styling authority)

Owns how a React app is styled with **CSS you write**: the Tailwind theme, component-scoped CSS Modules, design tokens, dark mode, responsive rules, and the one decision that keeps a codebase coherent — **which styling authority owns the app**. It does **not** own a component library's theme system (MUI `theme`, Mantine/Chakra tokens) — that's [`component-library`](../component-library/SKILL.md); this skill layers your own CSS *on top of or instead of* a library and defines when the authority flips.

**Version rule:** CSS Modules, CSS custom properties, and `composes` behave identically across React majors. **Tailwind is version-sensitive:** Tailwind 4 is configured in CSS (`@import "tailwindcss"`, `@theme`, `@custom-variant`), and a new app has no `tailwind.config`. A project still on Tailwind 3 keeps its config file until it is upgraded on purpose; never write both. The other version-sensitive edges live in the sibling skills: which library owns the theme (v-major differences → [`component-library`](../component-library/SKILL.md)) and static-asset handling ([`performance`](../performance/SKILL.md)).

## The styling authority decision

Pick **one** primary styling authority per app. Mixing them uncontrolled is the top cause of specificity wars and dark-mode drift. This decision is driven by the component-library choice ([`component-library`](../component-library/SKILL.md)):

```
On the default lane — shadcn/ui, or bespoke on a headless kit?
  YES → Tailwind is the authority (shadcn REQUIRES it); the `@theme` block in
        `globals.css` IS the theme; CSS Modules for the rare escape hatch.
  NO ↓
On a CSS-in-JS component library (MUI / Mantine / Chakra) — usually an existing codebase?
  YES → the library theme + its style API (MUI `sx`/`styled`, Mantine style props, Chakra style props)
        is the authority. Your CSS Modules are gap-only (bespoke layout the library fights).
        Do NOT bolt Tailwind on top — its reset + utilities fight the library.
  NO ↓
Bespoke design, no library, team prefers scoped CSS over utilities?
  YES → CSS Modules + design tokens.
```

| Approach | Scope | Use when | Cost |
|---|---|---|---|
| **Tailwind** (utility-first) | Global utilities | **The default lane** — shadcn (requires it); bespoke on a headless kit | Reset fights CSS-in-JS libraries; **the authority when chosen** |
| **Library style API** (`sx`/`styled`, style props) | Per component, themed | With MUI/Mantine/Chakra — **the authority there** | Coupled to the library; runtime CSS-in-JS cost |
| **CSS Modules** (`*.module.css`) | Per file, auto-scoped | Escape hatch on the Tailwind lane; gap-only alongside a CSS-in-JS library; primary for bespoke-no-utilities | Verbose for cross-cutting utilities |
| **Design tokens** (CSS custom properties) | Global vars, consumed everywhere | **Always** — the theming backbone under any approach | None; do this regardless |
| **Global stylesheet dumping** | Global, unscoped | **Never** for component styles | Collisions, dead CSS, no ownership |

**One authority, always.** Never Tailwind *and* a CSS-in-JS library; never two of {sx, Tailwind, CSS Modules} fighting for the same element. [`component-library`](../component-library/SKILL.md) picks the authority; this skill enforces it.

## CSS Modules — `*.module.css`

A `Card.module.css` imported as `import styles from './Card.module.css'` compiles every class to a locally-unique name (`Card_title__x7f2`), so `className={styles.title}` matches only this component. Rules:

- **Scoped by import, not by selector nesting.** `.title { }` in a module is already local — no need for `.card .title`. Don't over-qualify.
- **No route/URL knowledge in CSS** — style by structure, not by page.
- **Keep the module to this component's concerns**; shared primitives go in the token layer or a shared module via `composes`, not copied into each file.
- **`:global(...)`** escapes scoping for a genuinely global selector — use sparingly (e.g. targeting a third-party class you don't control), never as a shortcut to dump global rules.

## Sharing styles — `composes` and `className`

You don't reach *into* a child: you either **pass a `className`** down (the child spreads it onto its root) or **`composes`** shared declarations from another module:

```css
/* Button.module.css */
.base { padding: calc(var(--spacing) * 2) calc(var(--spacing) * 4); border-radius: var(--radius-md); font: inherit; }
.primary { composes: base; background: var(--color-action-primary); color: var(--color-on-action); }
```

```css
/* shared: compose from another file */
.card { composes: surface from './surfaces.module.css'; padding: calc(var(--spacing) * 4); }
```

Rules + gotchas:
- **To style a child, give it a `className` prop** it spreads onto its root (`<Child className={styles.slot} />`) — the explicit contract, not reaching past it. Library components take `className`/`sx`/`slotProps` for the same purpose ([`component-library`](../component-library/SKILL.md)).
- **`composes` only works inside CSS Modules**, and only `from` another module or the same file — not from global CSS.
- **On the Tailwind lane a module is unlayered, so it beats every utility on the same element.** Style one element from one of the two. `@apply` or `@variant md` inside a module needs `@reference "../../app/globals.css";` at its top.
- **Never reach a child's internals with a descendant selector from a parent module** (`.parent :global(.child-btn)`) to override it: it breaks when the child changes. Expose a prop.

## Design tokens — the theming backbone

Define the palette/spacing/typography once as **CSS custom properties**, and reference `var(--token)` everywhere (modules, Tailwind's `@theme`, and the library theme). This is the seam where the visual direction enters the codebase — map [`design/visual-identity`](../../../../design/visual-identity/SKILL.md)'s per-brief token system (the primary authority; or a `design/theme-presets` preset for a quick-start) — palette hex + font pairing — to tokens. The *system* rules (tier model, purpose-naming, categories, theming-as-swap-set) are the stack-agnostic discipline owned by [`design/design-tokens`](../../../../design/design-tokens/SKILL.md) — this section is the React **mechanics**; defer the structure questions there.

```css
/* src/app/globals.css: tokens and base rules only */
@import "tailwindcss";

@custom-variant dark (&:where(.dark, .dark *));

@theme static {
  --color-action-primary: #1867c0;
  --color-on-action: #ffffff;
  --color-surface: #ffffff;
  --color-text: #1a1a27;
  --color-text-muted: #5a5a6e;
  --color-danger: #c62828;
}
```

**How `@theme` works.** Each variable is a normal CSS custom property **and** creates its utilities, by the prefix of its name: `--color-surface` gives `bg-surface` and `text-surface`; `--font-*`, `--text-*`, `--leading-*`, `--tracking-*`, `--radius-*`, `--breakpoint-*` and `--container-*` work the same way. A name outside those prefixes creates no utility.

- **`static` keeps every token in the output.** Plain `@theme` drops a variable Tailwind sees no use of, for example one that only a chart or a library theme reads.
- **`inline` is for a token whose value is another variable that changes below `<html>`**: the utility then holds the value itself. shadcn's generated file uses it to map `--color-primary` to `--primary`; there, change the values and keep that shape ([`component-library`](../component-library/SKILL.md)).
- **Spacing needs no tokens of its own**: `--spacing` (0.25rem) drives `p-4` and `gap-4`, and a module writes `calc(var(--spacing) * 4)`.
- **Clear a default set you replace**: `--color-*: initial;` first, so nobody reaches for `bg-blue-500`.
- **Without Tailwind** the same block is `:root { … }`, with `--spacing` and the radii declared in it, and no `@import` or `@custom-variant`.

Rules:
- **Modules consume tokens, never hardcoded hex.** `color: var(--color-text)` — a literal `#333` in a `.module.css` is a token that escaped.
- **Name functional tokens by purpose, not value.** `--color-danger` / `--color-surface-raised` / `--color-action-primary`, never `--color-red` / `--color-blue-500`. Purpose-named tokens keep meaning stable across a theme change and make an accessibility fix a one-line edit. Keep the semantic set (success / warning / danger / info) separate from brand tokens (the brand-vs-functional split is [`design/visual-identity`](../../../../design/visual-identity/SKILL.md)'s decision).
- **One token set app-wide.** No per-feature palette forks.
- **Bridge to the library, one source of truth.** With MUI/Mantine/Chakra, set the *library theme* from these CSS vars (`palette.primary.main: 'var(--color-action-primary)'`) — or emit the library's CSS vars and have your modules read *those*. Never run two diverging color systems. With Tailwind/shadcn, the tokens *are* the theme.

## Type scale & hierarchy

Typography is where `design/visual-identity`'s taste becomes tokens. That skill decides the *treatment* (the display/body pairing, the personality); this section is the *mechanics*: a scale, a hierarchy, responsive sizing, weight/tracking discipline. A single `--font-body` value is a font, not a type *system*.

**A modular scale as tokens.** Pick one ratio (1.2 minor-third for dense UI, 1.25 major-third, 1.333 perfect-fourth for editorial) and generate steps from one base:

```css
@theme static {
  --font-display: var(--font-fraunces), Georgia, serif;   /* the characterful face, used with restraint */
  --font-body: var(--font-inter), system-ui, sans-serif;

  --text-sm: 0.8rem;       /* base 1rem, ratio 1.25 */
  --text-lg: 1.25rem;
  --text-xl: 1.563rem;
  --text-2xl: 1.953rem;
  --text-3xl: clamp(2rem, 1.4rem + 3vw, 3.5rem);   /* fluid: min, preferred, max */

  --leading-tight: 1.15;
  --leading-body: 1.5;
  --tracking-tight: -0.02em;
}
```

A Tailwind text size also carries a line height (`--text-lg--line-height`). Set it for each step you redefine, or the default of the old size stays.

**Fonts:** `next/font` on Next.js, self-hosted `woff2` on Vite; which files, how many and how they load is [`performance`](../performance/SKILL.md)'s. This skill owns the last step: `Inter({ subsets: ['latin'], variable: '--font-inter' })` puts a variable on the `<html>` that carries `className={inter.variable}`, and `--font-body` reads it.

**Heading hierarchy is structural, not cosmetic.** Map the scale onto real heading levels once, globally, so `<h1>`–`<h4>` carry hierarchy and components don't re-pick sizes. One `<h1>` per page (also the [`accessibility`](../accessibility/SKILL.md) focus target on route change); never skip a level for size — restyle, don't relabel.

```css
@layer base {
  h1 { font-family: var(--font-display); font-size: var(--text-3xl); line-height: var(--leading-tight); letter-spacing: var(--tracking-tight); }
  h2 { font-family: var(--font-display); font-size: var(--text-2xl); line-height: var(--leading-tight); }
  h3 { font-size: var(--text-xl); line-height: var(--leading-tight); font-weight: 600; }
  body { font-family: var(--font-body); font-size: 1rem; line-height: var(--leading-body); }
}
```

**The layer matters:** a rule outside a layer beats every Tailwind utility, so an unlayered `h1` makes `text-xl` on a heading do nothing.

**Weight & tracking discipline.** Two or three weights, not six. Large display text wants **negative** tracking; small caps/labels slightly **positive**; body at `0`. Body line-height looser (~1.5) than headings (~1.15). Cap measure at ~66ch on long-form text.

Rules: sizes come from scale tokens (never a literal `fontSize: 17` in `sx` or `font-size: 17px` in a module); headings carry hierarchy globally; one ratio + one base app-wide.

## Dark mode

Dark mode is a **token swap**, not a per-component `dark:` sprinkle. Toggle a class/attribute on `<html>` (driven by **`next-themes`**, or the library's color-mode API) and redefine the tokens:

```css
/* below @theme, which holds the light values */
.dark {
  --color-surface: #1a1a27;
  --color-text: #f2f2f7;
}
```

`@custom-variant dark` (in the token block) makes the rare `dark:` utility follow the same class. Without that line `dark:` follows only the operating system, and the user's own choice is ignored.

Rules:
- **Dark mode is a deliberately-authored second palette, not an inversion.** Never `filter: invert()` or algorithmically negate hex. **Desaturate accents** (saturated brand colors vibrate on dark surfaces), **avoid pure `#000`** (a very dark neutral reads better and lets shadows show), and **re-verify every contrast pair** — a ratio that passes on white routinely fails on dark, so it needs its own [`accessibility`](../accessibility/SKILL.md) pass.
- **Follow OS by default (`prefers-color-scheme`), let the user override, persist it.** `next-themes` with `defaultTheme="system"` does exactly this and stamps the class, so no `prefers-color-scheme` block is written beside it.
- **Stamp the class before first paint.** `next-themes` injects a tiny pre-hydration script and you set `suppressHydrationWarning` on `<html>` — this is what prevents the light→dark flash. Don't hand-roll it.
- **Zero component changes.** Because everything reads tokens, dark mode needs no per-component CSS — if a component needs a dark-specific rule, its color escaped into a literal. Fix the token.
- **With a library, drive dark mode from its color-mode toggle** (MUI `useColorScheme`, Mantine `useMantineColorScheme`, Chakra via `next-themes`) and keep the `.dark` attribute in sync so your modules and the library agree.

## Responsive (the CSS authority only)

This skill owns only the CSS *authority* rules responsive design rides on: **mobile-first** (base styles for narrow, `min-width` media queries to add for wider), no fixed pixel heights on content regions, respect `prefers-reduced-motion`. The responsive *strategy* — the breakpoint contract, grids (library vs CSS Grid/Flexbox), cross-breakpoint alignment, container queries, patterns — is owned by [`responsive-design`](../responsive-design/SKILL.md).

## Rules

The standards this skill's output must meet are the fe-react rule file `react-styling.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

Beyond the rule files, this skill's own rules:

- **Tokens are sourced** from `design/visual-identity` (primary) or `design/theme-presets` (quick-start); functional tokens stay distinct from brand tokens.
- **Type as a system**: headings carry hierarchy globally; two to three weights.
- **Dark mode**: desaturated accents, no pure black; stamped before paint by `next-themes` (no hand-rolled flash guard); the user's override persisted and winning.
- **The breakpoint contract itself** → [`responsive-design`](../responsive-design/SKILL.md).

## Validation

- The project's own build and typecheck scripts (run with the package manager `packageManager` names) clean; `globals.css` holds only the theme, the dark values and `@layer base`.
- `git ls-files '*tailwind.config*'` is empty in an app on Tailwind 4.
- `git grep -nE '#[0-9a-fA-F]{3,8}\b' -- '*.module.css'` finds nothing, and neither does the same search over `sx` props and class names: every colour is a token.
- `package.json` has one styling authority (no Tailwind beside a CSS-in-JS library).
- Every colour in `.dark` exists in `@theme`, and each text and surface pair has its contrast ratio computed from the token values, in both modes.
- How it looks, the theme flash and the reflow at narrow widths are **unverified** unless an end-to-end or visual test covers them.
