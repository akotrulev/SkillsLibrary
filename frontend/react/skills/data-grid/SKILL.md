---
name: data-grid
description: Use when building or reviewing a React data grid (house DataGrid on TanStack Table, server paging, sort, filter, export). Triggers "add a table". Not for picking a library (component-library).
disable-model-invocation: true
---

# React — Data Grid (the house grid)

**One grid component per app, built once from this skill, reused by every table in that app.** It is *generated per project*, not consumed from a shared package — the conventions are shared, the code is local. Promote to a real published package only when three or more apps are demonstrably fighting over one fix; until then a shared grid package costs more (semver, peer ranges, release cadence) than it saves.

**Default stack — Tailwind lane:** **TanStack Table v9** (headless engine) + **shadcn `<Table>`** markup + **TanStack Virtual** for large sets. TanStack Table is MIT and complete: everything MUI X sells behind Pro/Premium — multi-sort, multi-filter, column pinning, row grouping, aggregation, tree data, cell range selection — is in the free core. You supply the markup and the toolbar; that is the whole trade.

**Version rule — detect before writing a line:**

- **TanStack Table v9** is stable (4 Aug 2026) and the target. Features are **opt-in and tree-shaken**: `useTable({ features, ... })` where `features = tableFeatures({ ... })`. The hook is `useTable`.
- **A v8 project** (`getCoreRowModel()` in the table's options) keeps its grids until a migration is asked for; new samples and new grids here are v9. `useLegacyTable` from `@tanstack/react-table/legacy` runs the v8 shape on the v9 engine for the time in between.
- **shadcn has no `data-table` component to install**: it is a guide, on Table 9 since 2026. Take its `<Table>` **markup** and the wiring from [`house-grid`](references/house-grid.md). A project that copied the guide earlier may hold the v8 shape.
- What a migration changes: `sortingFn`→`sortFn`, `columnSizingInfo`→`columnResizing`, `columnPinning.left/right`→`.start/.end`, `table.getState()`→`table.state`, and row models move from the options into `tableFeatures`. The `on…Change` handlers still receive a value **or a function**.

## Feature surface — parity with MUI X, and who supplies it

`Engine` = TanStack Table v9 core. `You` = markup/UX you write once into the house grid. Depth for every "You" row is in [`feature-recipes`](references/feature-recipes.md).

| Feature | MUI X tier | Ours | Supplied by |
|---|---|---|---|
| Sorting (single + multi) | Community / **Pro** for multi | ✅ | Engine — `rowSortingFeature` |
| Column filters + global search | Community / **Pro** for multi | ✅ | Engine — `columnFilteringFeature`, `globalFilteringFeature` |
| Faceted filter values (distinct + counts) | — | ✅ | Engine — `columnFacetingFeature` |
| Pagination | Community | ✅ | Engine — `rowPaginationFeature` |
| Row selection (+ shift-range) | Community | ✅ | Engine — `rowSelectionFeature` |
| Column visibility (column picker) | Community | ✅ | Engine + your menu |
| Column ordering | **Pro** | ✅ | Engine — `columnOrderingFeature`; drag UX is yours |
| Column resizing | **Pro** | ✅ | Engine — `columnResizingFeature` |
| Column pinning | **Pro** | ✅ | Engine — `columnPinningFeature` (`.start`/`.end`) + sticky CSS |
| Row pinning | Community | ✅ | Engine — `rowPinningFeature` |
| Row expanding / master-detail | **Pro** | ✅ | Engine — `rowExpandingFeature` |
| Tree data (hierarchical rows) | **Pro** | ✅ | Engine — `rowExpandingFeature` + `getSubRows` |
| Row grouping | **Premium** | ✅ | Engine — `columnGroupingFeature` |
| Aggregation (incl. multiple per column) | **Premium** | ✅ | Engine — `rowAggregationFeature` |
| Cell selection / rectangular range + drag | **Premium** | ✅ | Engine — `cellSelectionFeature` |
| Cell spanning (row + column) | — | ✅ | Engine — `cellSpanningFeature` |
| Row virtualization | Community (rows) | ✅ | `@tanstack/react-virtual` |
| Column virtualization | **Pro** | ✅ | `@tanstack/react-virtual` (horizontal) |
| Cell editing | Community | ⚠️ | **You** — engine holds no edit UI |
| CSV export | Community | ⚠️ | **You** — ~20 lines, no dep |
| Excel export | **Premium** | ⚠️ | **You** — `exceljs`/`sheetjs` |
| Print view | Community | ⚠️ | **You** — a `print:` Tailwind variant |
| Clipboard copy/paste | Community | ⚠️ | **You** — over cell selection |
| Keyboard navigation | Community | ⚠️ | **You** — roving tabindex |
| ARIA grid semantics | Community | ⚠️ | **You** — semantic `<table>` first |
| Density toggle | Community | ⚠️ | **You** — one Tailwind class map |
| Pivoting | **Premium** | ❌ | Not built. Needs it? That is a BI surface, not a grid. |

MUI tier boundaries move between releases — verify against MUI's pricing page before quoting them in a decision record.

## The contract

One generic component, one query shape. Every table in the app goes through it.

| Prop | What it carries |
|---|---|
| `query: GridQuery` | page, page size, sort, filters and search: what the URL holds and the API receives |
| `onQueryChange(next)` | the whole next query, never an engine event |
| `page: GridPage<TRow> \| undefined` | the rows of this page and the server's `total` |
| `status`, `onRetry` | which of the three states the rows show |
| `getRowId`, `columns`, `testId`, `emptyState` | per table |

**[`references/house-grid.md`](references/house-grid.md) is the component, its state handlers and their tests. Read it when the app has no grid yet, when you change the wiring, or when sorting, filtering or paging does nothing.**

- **A handler resolves a value or a function.** TanStack passes `on…Change` an updater; `functionalUpdate(change, current)` turns either form into the next state. Treating it as a value breaks sorting, filtering and paging without an error.
- **`getRowId` is required, not optional.** It returns a domain id. Row index as an id breaks selection the moment the page changes.
- **The grid owns no data.** It receives a page and emits a query. Fetching belongs to [`data-fetching`](../data-fetching/SKILL.md).
- **`status` is required** so the grid renders all three states itself — no caller can forget one.

## Rules

- **Server-side by default.** `manualPagination`, `manualSorting`, `manualFiltering` are `true` in the house grid, and the row-model factories for those are omitted. Client-side is the opt-in for a bounded set that genuinely fits in memory (a few hundred rows), stated explicitly at the call site.
- **Total comes from the server.** `rowCount`/`total` is a server field. Deriving page count from `rows.length` silently caps the grid at one page.
- **Deterministic sort with a unique tiebreaker.** The request carries a final sort on a unique column (usually the id), added where the request is built and not to the grid's own state, or rows shuffle between pages ([`ui-rules`](../ui-rules/SKILL.md)).
- **Three states, scoped to the rows.** Toolbar, search, filters, and column picker keep rendering when the fetch fails — only the row area swaps to the failed body, and the failure raises the app's persistent top-right notification. A drifted or unparseable response is **failed**, never empty. Never leak `error.message`.
- **Loading is a skeleton of `pageSize` rows**, not a spinner and not a blank region — the grid's height must not collapse, or every fetch shifts the page.
- **Selection survives paging.** Selection state is keyed by domain id and lives above the current page; "select all" across pages is a server-side flag, never a client loop over pages.
- **Grid state that a user would bookmark lives in the URL** — page, sort, filters, search. Column visibility/order/width/density are per-user preferences: `localStorage`, keyed by table id. Never put server rows in a client store.
- **Semantic `<table>` first.** `<table>/<thead>/<tbody>/<th scope>` carries most of the grid's a11y for free. Reach for `role="grid"` + roving tabindex only once you add cell-level keyboard navigation — and then you owe the full keyboard model, not half of it.
- **Sortable headers are `<button>`s inside `<th>`** with `aria-sort` on the `<th>`. A `<th onClick>` is not keyboard reachable.
- **Virtualize past 200 rows on screen, counted after paging**, not before. The recipe, which keeps the `<table>`, is in [`feature-recipes`](references/feature-recipes.md).
- **`data-testid` on the grid root and every interactive control**, PascalCase dot-separated (`Orders.Grid`, `Orders.Grid.Sort.reference`). **Every row carries the same static id, `Orders.Grid.Row`**; the domain id stays in `getRowId` and the key ([`test-ids`](../test-ids/SKILL.md)).
- **Declare only the features a table uses.** That is the point of v9's `tableFeatures()`. Reaching for `stockFeatures` in new code discards the tree-shaking; it exists for migration.
- **The house grid is one component, not a hierarchy.** No `BaseGrid` → `AppGrid` → `OrdersGrid` chain. Per-table differences are columns and props. An unearned wrapper is a major finding whose fix is to inline it.

## Non-Tailwind lanes

The engine, the query contract, and every rule above are styling-agnostic — only the markup layer changes.

| Styling authority | Markup layer | Note |
|---|---|---|
| **Tailwind + shadcn** (default) | shadcn `<Table>` primitives | The lane this skill is written against |
| **MUI** | Keep MUI X `<DataGrid>` | Don't hand-build a grid inside MUI — you'd be paying for the library and not using it. Map `GridQuery` onto `paginationModel`/`sortModel`/`filterModel` and keep the same contract ([`mui`](../component-library/references/mui.md)) |
| **Mantine** | `mantine-datatable` | Free and complete; same contract mapping |
| **none / headless** | Your own `<table>` + CSS Modules | Identical to the default lane minus shadcn |

Whichever lane, **`GridQuery`/`GridPage` stay the same** so the fetch layer and the API contract never depend on the UI choice.

## Anti-patterns

Each smell is the inverse of a rule above, or of the fe-react rule files `react.md` and `react-data.md` (server state in a client store, index keys, a failure that blanks the toolbar). Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Two more, owned here:

- **A second grid written for one page** — add the feature to the house grid.
- **`getRowId` left to default to the row index** — return the domain id.

## Workflow

1. **Detect** the TanStack Table major, the styling authority, and the render target. A v8 grid stays as it is unless the ask is the migration.
2. **Confirm the lane** — MUI/Mantine keep their own grid; Tailwind/none build the house grid. One line in the decision record.
3. **Write the contract** (`GridQuery`, `GridPage`, `getRowId`) before any markup, and agree it with the API owner — server-side paging is a backend contract, not a UI detail.
4. **Build the house `<DataGrid>` once** from [`house-grid`](references/house-grid.md): the three states, the toolbar slot, sorting, pagination, `data-testid`s. Only the features the first table needs.
5. **Add features on demand** from the parity matrix, each into the same component — read the section of [`feature-recipes`](references/feature-recipes.md) for the one you're adding.
6. **Wire the query** to a [`data-fetching`](../data-fetching/SKILL.md) hook with the URL as the source of truth for page/sort/filters.
7. **Verify** against the checklist below.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- `tsc --noEmit` is clean, with no `any` in the column definitions.
- The handlers' tests: a value and a function both give the next query, and a sort or a filter goes back to the first page.
- The grid's tests: a click on a header, on Next and on a filter each emit one query; `aria-sort` follows the query; a failed fetch leaves the headers, the toolbar and the search in place; loading shows `pageSize` skeleton rows; a row is found by its text.
- The data function's test: one request per query, one page of rows, and the tiebreaker sort in it.
- A test that selecting on page 1, paging to 2 and back keeps the selection, and one that a bookmarked URL gives the same query back.
- Only the features the tables use are in `tableFeatures()`, and nothing imports `stockFeatures`.
- Reported as unverified: how a screen reader announces the headers, and that the skeleton and the rows have the same height.
