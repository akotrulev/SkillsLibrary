# The house grid

*Deep dive for [`fe-react:data-grid`](../SKILL.md). Read it when the app has no grid yet, when you change the grid's wiring, or when sorting, filtering or paging does nothing.*

**Contents:**

- State and handlers
- The component
- Columns
- Its tests

## State and handlers

```ts
// src/components/data-grid/grid-state.ts
import {
  columnFilteringFeature,
  functionalUpdate,
  rowPaginationFeature,
  rowSortingFeature,
  tableFeatures,
  type ColumnDef,
  type ColumnFiltersState,
  type PaginationState,
  type RowData,
  type SortingState,
  type Updater,
} from '@tanstack/react-table';

export type GridQuery = {
  page: number;
  pageSize: number;
  sort: SortingState;
  filters: ColumnFiltersState;
  search?: string;
};

export type GridPage<TRow> = { rows: TRow[]; total: number };

export const gridFeatures = tableFeatures({ rowSortingFeature, rowPaginationFeature, columnFilteringFeature });

export type GridColumns<TRow extends RowData> = ColumnDef<typeof gridFeatures, TRow>[];

/** The engine passes either the next value or a function of the previous one. `functionalUpdate` resolves both. */
export function gridHandlers(query: GridQuery, onQueryChange: (next: GridQuery) => void) {
  const pagination: PaginationState = { pageIndex: query.page, pageSize: query.pageSize };

  return {
    onSortingChange: (change: Updater<SortingState>) =>
      onQueryChange({ ...query, sort: functionalUpdate(change, query.sort), page: 0 }),
    onColumnFiltersChange: (change: Updater<ColumnFiltersState>) =>
      onQueryChange({ ...query, filters: functionalUpdate(change, query.filters), page: 0 }),
    onPaginationChange: (change: Updater<PaginationState>) => {
      const next = functionalUpdate(change, pagination);
      onQueryChange({ ...query, page: next.pageIndex, pageSize: next.pageSize });
    },
  };
}

/** Rows with equal values would otherwise move between pages. */
export function withTiebreaker(sort: SortingState): SortingState {
  return sort.some(({ id }) => id === 'id') ? sort : [...sort, { id: 'id', desc: false }];
}
```

- **An `on…Change` argument is an updater, not a value.** `toggleSorting`, `setFilterValue` and `nextPage` all pass a function. Code that spreads it or reads `pageIndex` from it silently does nothing.
- **`withTiebreaker` belongs in the request, not in the grid's state**: `sort: withTiebreaker(query.sort)` where the URL is built. In the state it becomes a sort the user never chose, and a column added after it has no effect.
- **Two changes in one event go through one `onQueryChange`** ("clear filters and sort"): each handler starts from the query of the last render, so the second call would undo the first.

## The component

```tsx
// src/components/data-grid/DataGrid.tsx
'use client';
import type { ReactNode } from 'react';
import { flexRender, useTable, type Column, type RowData } from '@tanstack/react-table';
import { gridFeatures, gridHandlers, type GridColumns, type GridPage, type GridQuery } from './grid-state';

type DataGridProps<TRow extends RowData> = {
  columns: GridColumns<TRow>;
  page: GridPage<TRow> | undefined;
  query: GridQuery;
  onQueryChange: (next: GridQuery) => void;
  onRetry: () => void;
  status: 'pending' | 'success' | 'error';
  getRowId: (row: TRow) => string;
  testId: string;
  emptyState: ReactNode;
};

const NO_ROWS: never[] = [];

export function DataGrid<TRow extends RowData>({
  columns, page, query, onQueryChange, onRetry, status, getRowId, testId, emptyState,
}: DataGridProps<TRow>) {
  const table = useTable({
    features: gridFeatures,
    columns,
    data: page?.rows ?? NO_ROWS,
    getRowId,
    rowCount: page?.total ?? 0,
    manualPagination: true,
    manualSorting: true,
    manualFiltering: true,
    state: {
      sorting: query.sort,
      columnFilters: query.filters,
      pagination: { pageIndex: query.page, pageSize: query.pageSize },
    },
    ...gridHandlers(query, onQueryChange),
  });

  const total = page?.total ?? 0;
  const firstRow = total === 0 ? 0 : query.page * query.pageSize + 1;
  const lastRow = Math.min((query.page + 1) * query.pageSize, total);

  return (
    <>
      <table data-testid={`${testId}.Grid`} className="w-full border-collapse">
        <thead className="sticky top-0 z-10 bg-background">
          {table.getHeaderGroups().map((group) => (
            <tr key={group.id}>
              {group.headers.map((header) => (
                <th key={header.id} scope="col" aria-sort={ariaSort(header.column)} className="text-start">
                  {header.column.getCanSort() ? (
                    <button
                      type="button"
                      onClick={(event) => header.column.toggleSorting(undefined, event.shiftKey)}
                      data-testid={`${testId}.Grid.Sort.${header.column.id}`}
                    >
                      {flexRender(header.column.columnDef.header, header.getContext())}
                    </button>
                  ) : (
                    flexRender(header.column.columnDef.header, header.getContext())
                  )}
                </th>
              ))}
            </tr>
          ))}
        </thead>
        <tbody>
          {status === 'pending' && <SkeletonRows count={query.pageSize} columns={columns.length} testId={testId} />}
          {status === 'error' && (
            <MessageRow columns={columns.length} testId={`${testId}.Grid.Error`}>
              The rows could not be loaded.{' '}
              <button type="button" onClick={onRetry} data-testid={`${testId}.Grid.Retry`}>Try again</button>
            </MessageRow>
          )}
          {status === 'success' && total === 0 && (
            <MessageRow columns={columns.length} testId={`${testId}.Grid.Empty`}>{emptyState}</MessageRow>
          )}
          {status === 'success' &&
            table.getRowModel().rows.map((row) => (
              <tr key={row.id} data-testid={`${testId}.Grid.Row`} className="h-11">
                {row.getAllCells().map((cell) => (
                  <td key={cell.id}>{flexRender(cell.column.columnDef.cell, cell.getContext())}</td>
                ))}
              </tr>
            ))}
        </tbody>
      </table>
      <nav aria-label="Pages" className="flex items-center gap-2">
        <span role="status" data-testid={`${testId}.Grid.Range`}>{firstRow}–{lastRow} of {total}</span>
        <button type="button" disabled={!table.getCanPreviousPage()} onClick={() => table.previousPage()} data-testid={`${testId}.Grid.PreviousPage`}>
          Previous
        </button>
        <button type="button" disabled={!table.getCanNextPage()} onClick={() => table.nextPage()} data-testid={`${testId}.Grid.NextPage`}>
          Next
        </button>
      </nav>
    </>
  );
}

function ariaSort<TRow extends RowData>(column: Column<typeof gridFeatures, TRow>) {
  if (!column.getCanSort()) return undefined;
  const direction = column.getIsSorted();
  if (!direction) return 'none';
  return direction === 'asc' ? 'ascending' : 'descending';
}

function SkeletonRows({ count, columns, testId }: { count: number; columns: number; testId: string }) {
  return Array.from({ length: count }, (_, position) => (
    <tr key={position} data-testid={`${testId}.Grid.Loading`} className="h-11">
      <td colSpan={columns}><span className="block h-4 animate-pulse rounded bg-muted" /></td>
    </tr>
  ));
}

function MessageRow({ columns, testId, children }: { columns: number; testId: string; children: ReactNode }) {
  return <tr><td colSpan={columns} data-testid={testId}>{children}</td></tr>;
}
```

- **No `sortedRowModel`, `filteredRowModel` or `paginatedRowModel` is registered.** With `manual…` on, the server has done that work, and a client model would sort one page against itself.
- **`rowCount` is what makes `getCanNextPage()` right.** Without it the grid thinks every page is the last.
- **Column definitions live at module level**, `data` falls back to one constant array, and `getRowId` returns the domain id: a new array on every render rebuilds every row.
- **Pass values, not `row` or `header`, to a component you extract.** Those objects keep their identity while the state behind them changes, so with the React Compiler, or `memo`, a `<SortHeader header={header} />` keeps the old arrow. `<SortHeader direction={header.column.getIsSorted()} />` does not.

## Columns

```ts
// src/features/orders/order-columns.ts
import { createColumnHelper } from '@tanstack/react-table';
import type { gridFeatures } from '@/components/data-grid/grid-state';
import type { Order } from './order.schema';

const column = createColumnHelper<typeof gridFeatures, Order>();

export const orderColumns = column.columns([
  column.accessor('reference', { header: 'Order' }),
  column.accessor('customer', { header: 'Customer' }),
  column.accessor('status', { header: 'Status', enableSorting: false }),
]);
```

## Its tests

```tsx
// src/components/data-grid/DataGrid.test.tsx
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { DataGrid } from './DataGrid';
import type { GridColumns, GridQuery } from './grid-state';

type Order = { id: string; reference: string; customer: string };

const FIRST_PAGE: GridQuery = { page: 0, pageSize: 2, sort: [], filters: [] };
const COLUMNS: GridColumns<Order> = [
  { accessorKey: 'reference', header: 'Order' },
  { accessorKey: 'customer', header: 'Customer' },
];
const ORDERS: Order[] = [
  { id: 'a1', reference: 'ORD-1001', customer: 'Acme' },
  { id: 'a2', reference: 'ORD-1002', customer: 'Globex' },
];
const PAGES = { pending: undefined, error: undefined, success: { rows: ORDERS, total: 5 } };

function renderGrid(query: Partial<GridQuery> = {}, status: keyof typeof PAGES = 'success') {
  const onQueryChange = vi.fn<(next: GridQuery) => void>();
  const onRetry = vi.fn();
  const grid = (next: Partial<GridQuery>) => (
    <DataGrid
      columns={COLUMNS}
      page={PAGES[status]}
      query={{ ...FIRST_PAGE, ...next }}
      onQueryChange={onQueryChange}
      onRetry={onRetry}
      status={status}
      getRowId={(order) => order.id}
      testId="Orders"
      emptyState="No orders yet"
    />
  );
  const { rerender } = render(grid(query));
  return { user: userEvent.setup(), onQueryChange, onRetry, show: (next: Partial<GridQuery>) => rerender(grid(next)) };
}

test('Should_AskForTheSortedFirstPage_When_AHeaderIsClicked', async () => {
  const { user, onQueryChange } = renderGrid({ page: 1 });

  await user.click(screen.getByRole('button', { name: 'Customer' }));

  expect(onQueryChange).toHaveBeenCalledExactlyOnceWith({ ...FIRST_PAGE, sort: [{ id: 'customer', desc: false }] });
});

test('Should_AddASecondSort_When_AHeaderIsShiftClicked', async () => {
  const { user, onQueryChange } = renderGrid({ sort: [{ id: 'customer', desc: false }] });

  await user.keyboard('{Shift>}');
  await user.click(screen.getByRole('button', { name: 'Order' }));

  expect(onQueryChange).toHaveBeenCalledWith({
    ...FIRST_PAGE,
    sort: [{ id: 'customer', desc: false }, { id: 'reference', desc: false }],
  });
});

test('Should_AskForTheNextPage_When_NextIsClicked', async () => {
  const { user, onQueryChange } = renderGrid({ page: 1 });

  await user.click(screen.getByRole('button', { name: 'Next' }));

  expect(onQueryChange).toHaveBeenCalledExactlyOnceWith({ ...FIRST_PAGE, page: 2 });
});

test('Should_DisableNext_When_TheLastPageIsShown', () => {
  renderGrid({ page: 2 });

  expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  expect(screen.getByRole('status')).toHaveTextContent('5–5 of 5');
});

test('Should_UpdateAriaSort_When_TheQueryChanges', () => {
  const { show } = renderGrid();

  show({ sort: [{ id: 'customer', desc: true }] });

  expect(screen.getByRole('columnheader', { name: 'Customer' })).toHaveAttribute('aria-sort', 'descending');
});

test('Should_FindARowByItsText_When_EveryRowHasTheSameTestId', () => {
  renderGrid();

  const row = screen.getAllByTestId('Orders.Grid.Row').find((candidate) => within(candidate).queryByText('ORD-1002'));

  expect(row).toHaveTextContent('Globex');
});

test('Should_KeepTheHeaders_When_TheRowsFail', async () => {
  const { user, onRetry } = renderGrid({}, 'error');

  await user.click(screen.getByRole('button', { name: 'Try again' }));

  expect(onRetry).toHaveBeenCalledOnce();
  expect(screen.getByRole('button', { name: 'Customer' })).toBeEnabled();
});

test('Should_ShowOneSkeletonRowPerExpectedRow_When_Loading', () => {
  renderGrid({}, 'pending');

  expect(screen.getAllByTestId('Orders.Grid.Loading')).toHaveLength(2);
});
```

```ts
// src/components/data-grid/grid-state.test.ts
import { expect, test, vi } from 'vitest';
import { gridHandlers, withTiebreaker, type GridQuery } from './grid-state';

const QUERY: GridQuery = { page: 3, pageSize: 20, sort: [{ id: 'name', desc: false }], filters: [], search: 'acme' };
const FILTER = { id: 'status', value: 'open' };

test('Should_KeepTheSearchAndGoToTheFirstPage_When_AFilterIsAddedByAFunction', () => {
  const onQueryChange = vi.fn();

  gridHandlers(QUERY, onQueryChange).onColumnFiltersChange((held) => [...held, FILTER]);

  expect(onQueryChange).toHaveBeenCalledWith({ ...QUERY, filters: [FILTER], page: 0 });
});

test('Should_ReplaceTheSort_When_AValueIsGiven', () => {
  const onQueryChange = vi.fn();

  gridHandlers(QUERY, onQueryChange).onSortingChange([]);

  expect(onQueryChange).toHaveBeenCalledWith({ ...QUERY, sort: [], page: 0 });
});

test('Should_KeepTheOtherFields_When_ThePageSizeChanges', () => {
  const onQueryChange = vi.fn();

  gridHandlers(QUERY, onQueryChange).onPaginationChange({ pageIndex: 0, pageSize: 50 });

  expect(onQueryChange).toHaveBeenCalledWith({ ...QUERY, page: 0, pageSize: 50 });
});

test('Should_AppendTheId_When_TheSortHasNoUniqueColumn', () => {
  expect(withTiebreaker(QUERY.sort)).toEqual([{ id: 'name', desc: false }, { id: 'id', desc: false }]);
});

test('Should_LeaveTheSort_When_ItAlreadyUsesTheId', () => {
  expect(withTiebreaker([{ id: 'id', desc: true }])).toEqual([{ id: 'id', desc: true }]);
});
```
