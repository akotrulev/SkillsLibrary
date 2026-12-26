---
name: conventions-review
description: Use when reviewing React code (misplaced 'use client', hook rules, effect-derived state, index keys, hydration bugs). Triggers "review this component". Not for writing code (component-writer).
disable-model-invocation: true
---

# React — Reviewer (TypeScript)

Reviews React code (Next.js 16 App Router on React 19, or a Vite SPA on React 19 or 18, with TypeScript) against the fe-react rule files and produces a findings table. It does **not** rewrite: it points to the fix and hands off to [`component-writer`](../component-writer/SKILL.md).

## The checklist is the rule files

Every check, and the severity it reports, lives in one place: the fe-react rule files `react.md` (core), `react-data.md`, `react-server.md`, `react-performance.md`, `react-forms.md`, `react-tests.md`, `react-styling.md` and `react-lint.md`.

1. **The project's copies first**: `.claude/rules/fe-react/` at the project root. The team may have edited them (and may have scoped their paths to the web app), and its edits win.
2. **Otherwise the plugin's copies**: `frontend/react/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/fe-react:rules` installs them.

Read `react.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. A rule loaded on its own by the session is not enough: a review needs every file that applies, not just the ones the session happened to open. Never review from memory of the rules, and never add a check the files do not contain; propose it as a rule change instead.

## Version policy

Detect the installed React (and Next.js) major and whether the React Compiler is on, from `package.json`, before flagging. `forwardRef` is a finding only on React 19 (where `ref` is a plain prop); on 18 it's correct. Memoization by hand, a Context value included, is a finding where the Compiler is on; an unmemoized Context value is one only where it is off. Next.js below 16 is reported once, with [`migration`](../migration/SKILL.md) as the fix, and the code is then read against its own version. Manual `isPending`/rollback is correct on 18 (where `useActionState`/`useOptimistic` don't exist). Never flag a down-level project for lacking an API it doesn't have. The rule files' "the codebase wins" line applies: a convention the project follows consistently is not a finding.

## Inputs needed

1. **Files** (component, hook, context, route file)
2. **Framework / render target** — Next.js App Router (RSC) or Vite SPA; a Pages Router tree is legacy
3. **State / data source** — local, server (RSC fetch / TanStack Query / SWR), global (Zustand / Redux / Context)
4. **React + Next major**, React Compiler on/off, and any project conventions that override defaults

## Procedure

1. Read the rule files, then each changed file end to end.
2. Identify the **render target** (App Router RSC / Vite SPA) and, for each file, whether it's a Server or Client Component — half the findings depend on it.
3. Walk the rules, top offenders first: the server and client boundary, hooks and effects, rendering and state, then data regions and the rest.
4. **Confirm each candidate in the code before you report it**: open the line, follow the value to where it comes from and where it is used, and name the input or state that goes wrong. Drop what does not hold, and what another file already handles.
5. Per finding: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment.
6. To explain a performance finding, read its rule in `frontend/react/bundled/reference/`. The bundled set explains a finding and never adds one.
7. **Do not rewrite.** Hand off to [`component-writer`](../component-writer/SKILL.md).

## Output format

```
| Severity | Location                              | Issue                                                              | Suggested fix                                                              |
|----------|---------------------------------------|--------------------------------------------------------------------|----------------------------------------------------------------------------|
| blocker  | app/(shop)/cart/page.tsx:18          | `await fetch('/api/cart')` in a `'use client'` component body        | Fetch in the Server Component parent and pass as props, or use TanStack Query |
| major    | src/features/cart/CartContext.tsx:24 | Compiler off: Context value `{ items, add, remove }` is a new object on every render | Wrap in `useMemo` keyed on `items`; split read/write contexts |
| major    | src/components/Menu.tsx:42           | `<div role="button" onClick>` instead of a real `<button>`           | Use `<button type="button">` for keyboard + screen-reader support           |
| major    | src/features/orders/OrderList.tsx:9  | `key={index}` on a reorderable list                                  | Key on `order.id` (stable domain id)                                        |
```

End with one line: `Rules: project .claude/rules/fe-react/ | plugin copy (not installed)`.
