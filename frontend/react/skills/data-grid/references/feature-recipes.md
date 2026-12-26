# Data Grid — feature recipes (TanStack Table v9 + Tailwind/shadcn)

**Contents:**

- 1. Base wiring — server-side by default
- 2. The three states
- 3. Sorting — accessible headers
- 4. Filtering, global search, faceting
- 5. Pagination
- 6. Row selection across pages
- 7. Column visibility, ordering, resizing, pinning
- 8. Expanding, master-detail, tree data
- 9. Grouping + aggregation
- 10. Cell selection, clipboard, editing
- 11. Virtualization
- 12. Export
- 13. Keyboard navigation
- 14. Density
- 15. URL state
- 16. Composability across tables

Depth for every row of the parity matrix in [`SKILL.md`](../SKILL.md). Read [`house-grid.md`](house-grid.md) first, then only the section for the feature you are adding. All snippets are **TanStack Table v9** (`useTable`, `tableFeatures`).

## 1. Base wiring — server-side by default

[`house-grid.md`](house-grid.md) is the whole component with its state handlers and tests. Every section below adds to it.

## 2. The three states

The failure is scoped to `<tbody>`: the toolbar, the headers and the pager keep rendering, as the component does. The skeleton is `pageSize` rows at the real row height, which is what stops the layout shift. The failed row offers a retry and never shows `error.message`; the same failure also raises the app's persistent notification ([`error-handling`](../../error-handling/SKILL.md)).

A **refetch** that fails while rows are on screen keeps them: `status` stays `success`, and a stale marker beside the pager says so.

## 3. Sorting — accessible headers

The header is a `<button>` inside a `<th>` that carries `aria-sort`. A plain click replaces the sort and Shift adds a column, which a touch or keyboard user may not discover: offer "Then sort by" in the column menu when several sorts matter. Set `enableMultiSort: false` when the API takes one key.

## 4. Filtering, global search, faceting

Add `columnFilteringFeature` (per column) and `globalFilteringFeature` (one search box). Both are `manual` — they emit into `GridQuery` and the server does the work.

**Debounce the search box, not the filters.** 300 ms on free text; a select/date filter fires immediately.

`columnFacetingFeature` supplies distinct values + counts for a filter dropdown — but **only over loaded rows**, which under server-side paging is one page. For real facets the counts come from the API alongside the page:

```ts
export type GridPage<TRow> = {
  rows: TRow[];
  total: number;
  facets?: Record<string, { value: string; count: number }[]>;
};
```

## 5. Pagination

The pager is part of the component. For an infinite list, swap it for `fetchNextPage` from a `useInfiniteQuery` and pass the flattened pages as `data`; the rest of the grid is unchanged.

## 6. Row selection across pages

Add `rowSelectionFeature` to `gridFeatures`, then give the table the selection and its setter:

```tsx
const [selection, setSelection] = useState<RowSelectionState>({});

const table = useTable({
  features: gridFeatures,
  columns,
  data,
  getRowId,
  state: { rowSelection: selection },
  onRowSelectionChange: setSelection,
});
```

A `useState` setter takes a value or a function, so it can be passed as it is. `selection` is `Record<string, boolean>`, keyed by **`getRowId`'s domain id**, and lives *above* the grid, so paging away and back keeps it. The row's checkbox uses `row.getToggleSelectedHandler()`, which also handles a Shift-click range.

The header checkbox selects the **current page**. "Select all N matching" is a separate, explicit action that sends a flag with the current filters to the server, never a loop that fetches every page to tick boxes.

## 7. Column visibility, ordering, resizing, pinning

```ts
const features = tableFeatures({
  columnVisibilityFeature,
  columnOrderingFeature,
  columnSizingFeature,
  columnResizingFeature,
  columnPinningFeature,
});
```

These are **client-only view state** — they never enter `GridQuery`. Persist per table id:

```ts
const [prefs, setPrefs] = useGridPreferences(testId);
```

backed by `localStorage` with a try/catch and a schema check on read (a stale shape from an older release must fall back to defaults, not crash the grid).

**Pinning is `.start`/`.end` in v9** (renamed from `.left`/`.right`). The sticky CSS is yours:

```tsx
className={cn(
  cell.column.getIsPinned() === 'start' && 'sticky left-0 z-20 bg-background',
  cell.column.getIsPinned() === 'end' && 'sticky right-0 z-20 bg-background',
)}
```

Pinned cells need an opaque background or rows show through them while scrolling.

**Resizing** writes `columnResizing` state; apply it via `style={{ width: header.getSize() }}` and set `table-layout: fixed` on the `<table>`, or the browser's auto-layout overrides your widths.

A preference setter has the same value-or-function argument as every other handler: pass a `useState` setter, or resolve it with `functionalUpdate` before you store it.

**Reordering**: the engine holds `columnOrder`; the drag UX is yours — `@dnd-kit/sortable` over the header row. Keep a keyboard path (move-left/move-right in the column menu), or reordering is mouse-only.

## 8. Expanding, master-detail, tree data

All three are `rowExpandingFeature`:

```ts
const features = tableFeatures({ rowExpandingFeature, expandedRowModel: createExpandedRowModel() });

// in the component
const [expanded, setExpanded] = useState<ExpandedState>({});

const table = useTable({
  features,
  columns,
  data,
  getRowId,
  getSubRows: (row) => row.children,
  state: { expanded },
  onExpandedChange: setExpanded,
});
```

- A row model is registered in `tableFeatures`, after its feature. Without `expandedRowModel` the children never appear.
- **Master-detail**: no `getSubRows`; set `getRowCanExpand: () => true` and render an extra `<tr>` after an expanded row spanning all columns.
- **Tree data**: supply `getSubRows`; indent by `row.depth`. Under server-side paging, children are fetched on expand and merged into the row — the expand toggle is a fetch trigger, and it gets its own pending state on that row.

The toggle is a `<button aria-expanded>`; a detail row is `role="region"` labelled by its parent's row header.

## 9. Grouping + aggregation

```tsx
const features = tableFeatures({
  columnGroupingFeature,
  rowAggregationFeature,
  rowExpandingFeature,
  groupedRowModel: createGroupedRowModel(),
  expandedRowModel: createExpandedRowModel(),
  aggregationFns: { sum: aggregationFn_sum },
});

const column = createColumnHelper<typeof features, Invoice>();

const amount = column.accessor('amountMinor', {
  header: 'Amount',
  aggregationFn: 'sum',
  aggregatedCell: ({ getValue }) => <strong>{formatMoney(getValue(), 'EUR', 'en')}</strong>,
});
```

A string such as `'sum'` finds only a function registered in `aggregationFns`. Sum one currency at a time.

v9 supports **multiple aggregations per column**. Grouping is client-side over loaded rows — under server-side paging it groups one page, which is almost never what the user means. **Grouped totals across the whole result set come from the API**, as a totals row alongside the page. Say which one you are showing; a "Total" that silently means "total of this page" is a defect.

## 10. Cell selection, clipboard, editing

Cell range selection (rectangular, drag, shift-extend) is `cellSelectionFeature`. The clipboard is yours; `table.getSelectedCellRangesData()` returns one block of rows per selected range:

```ts
// src/components/data-grid/to-tsv.ts
export function toTsv(ranges: unknown[][][]): string {
  return ranges
    .flat()
    .map((row) => row.map((value) => String(value ?? '')).join('\t'))
    .join('\n');
}
```

`await navigator.clipboard.writeText(toTsv(table.getSelectedCellRangesData()))` rejects when the browser refuses: say that nothing was copied.

TSV is what spreadsheets expect from a paste. Bind to `Ctrl/Cmd+C` on the grid root and mirror it in a context menu — a keyboard-only shortcut is undiscoverable.

**Editing** has no engine support — the grid holds no edit UI. Keep it explicit:

- A cell enters edit mode on `Enter`/double-click, renders a real input, and commits on `Enter`/blur, cancels on `Escape`.
- Validation is a Zod schema per column ([`forms`](../../forms/SKILL.md)); the error renders in-cell with `aria-invalid` and an accessible description.
- The mutation follows the write rules: double-submit guard, optimistic update with announced rollback, `409` handed back to the cell ([`error-handling`](../../error-handling/SKILL.md)).
- Batch edit ("save all") means a dirty-row map above the grid and one request — not N requests in a loop.

## 11. Virtualization

**Past 200 rows on screen, counted after paging.** Below that a plain table keeps its layout, its printing and find-in-page. Combining it with server paging is usually wrong: pick infinite scroll *or* pages.

```tsx
// src/components/data-grid/VirtualRows.tsx
'use client';
import type { ReactNode } from 'react';
import { useVirtualizer } from '@tanstack/react-virtual';

const ROW_HEIGHT_PX = 44;

type VirtualRowsProps<TRow> = {
  rows: TRow[];
  columnCount: number;
  scrollElement: HTMLElement | null;
  renderRow: (row: TRow, ariaRowIndex: number) => ReactNode;
};

/** Renders the visible rows between two spacer rows, so the `<table>` keeps its layout. */
export function VirtualRows<TRow>({ rows, columnCount, scrollElement, renderRow }: VirtualRowsProps<TRow>) {
  // eslint-disable-next-line react-hooks/incompatible-library -- the Compiler skips this component, which renders only the visible rows
  const virtualizer = useVirtualizer({
    count: rows.length,
    getScrollElement: () => scrollElement,
    estimateSize: () => ROW_HEIGHT_PX,
    overscan: 8,
  });
  const visible = virtualizer.getVirtualItems();
  const above = visible.at(0)?.start ?? 0;
  const below = virtualizer.getTotalSize() - (visible.at(-1)?.end ?? 0);

  return (
    <tbody>
      <tr aria-hidden="true"><td colSpan={columnCount} style={{ height: above, padding: 0 }} /></tr>
      {visible.map(({ index }) => {
        const row = rows[index];
        return row === undefined ? null : renderRow(row, index + 2);
      })}
      <tr aria-hidden="true"><td colSpan={columnCount} style={{ height: below, padding: 0 }} /></tr>
    </tbody>
  );
}
```

- **The scroll container's element comes from state**: `const [scrollElement, setScrollElement] = useState<HTMLElement | null>(null)` and `<div ref={setScrollElement}>`. A ref object is still empty when the rows inside the container first look at it, and nothing renders them again.
- **The Compiler does not optimize a component that calls `useVirtualizer`**, and the lint rule reports it. Keep the call in a component this small, and pass values, not the virtualizer, to its children.
- Set `table-layout: fixed` on the `<table>`, one row height, and `aria-rowcount` (all rows plus the header) with `aria-rowindex` on each row: the DOM no longer holds every row, so a screen reader needs them to report the position.
- Rows of different heights need `measureElement`.
- Columns are virtualized by a second, horizontal `useVirtualizer` over `table.getVisibleLeafColumns()`. Pinned columns render outside its window.
- A row's `key` is still its domain id. `renderRow` sets it.

## 12. Export

**CSV — no dependency:**

```ts
// src/components/data-grid/to-csv.ts
export type CsvColumn<TRow> = { header: string; value: (row: TRow) => string | number | null };

export function toCsv<TRow>(rows: TRow[], columns: CsvColumn<TRow>[]): string {
  const lines = [
    columns.map(({ header }) => csvCell(header)),
    ...rows.map((row) => columns.map(({ value }) => csvCell(value(row)))),
  ];
  return lines.map((cells) => cells.join(',')).join('\r\n');
}

/** A spreadsheet runs text that starts with one of these characters as a formula, so it gets a leading quote. */
function csvCell(value: string | number | null): string {
  const text = String(value ?? '');
  const safe = typeof value === 'string' && /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return `"${safe.replaceAll('"', '""')}"`;
}
```

A negative **number** stays a number; the guard is for text that came from people. Test it with `=1+1`, a quote and a line break in a name.

**Excel** needs `exceljs` (or `sheetjs`); load it dynamically so the grid chunk doesn't carry it.

**Export scope is a decision, not a default.** "Export" over a server-paged grid means *the whole filtered result set*, which is a server endpoint taking the same `GridQuery` and streaming a file — not `page.rows`. Exporting the visible page while the button says "Export" is a defect. If only the page is exportable, label it "Export this page".

**Print** is a Tailwind variant on the existing markup: `print:hidden` on the toolbar/pager, `print:table-header-group` on `<thead>` so headers repeat per page, and no virtualization (a virtualized grid prints one screenful).

## 13. Keyboard navigation

Semantic `<table>` + focusable controls covers reading and sorting. Cell-level arrow-key navigation is opt-in, and it is all-or-nothing:

- One tab stop for the grid (roving `tabIndex`), arrows move the focused cell, `Home`/`End` to row ends, `Ctrl+Home`/`Ctrl+End` to grid ends, `PageUp`/`PageDown` by viewport.
- The focused cell must be scrolled into view — under virtualization it may not be mounted, so drive `scrollToIndex` from the focus model.
- Add `role="grid"` only once this exists. Half a keyboard model with full grid semantics is worse for a screen-reader user than a plain table.

## 14. Density

One class map, no per-cell overrides:

```ts
const DENSITY = {
  compact: 'h-8 px-2 text-sm',
  standard: 'h-11 px-3 text-sm',
  comfortable: 'h-14 px-4 text-base',
} as const;
```

Density is a persisted preference, and it changes `ROW_HEIGHT_PX`: feed the same constant to the virtualizer or the virtual window drifts out of sync with the rendered rows.

## 15. URL state

Page, sort, filters, and search are the bookmarkable set:

```ts
const [query, setQuery] = useGridQueryParams(defaults);
```

Serialize compactly (`?p=2&s=name:asc&f=status:open`), **validate on read with a Zod schema**, and fall back to defaults on anything malformed — a hand-edited URL must not crash the grid. Write with `router.replace` while the user is filtering so the back button doesn't step through every keystroke.

## 16. Composability across tables

`DataGrid` already holds the shared options, so a table declares only its columns. v9 also ships `tableOptions()`, which types a shared options object, and `createTableHook()`, which binds features and components once. Reach for them when several grids need **different** markup over the same options. This is the *one* shared seam, not licence to build a wrapper component per table.
