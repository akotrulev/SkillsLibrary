---
type: llm
focus:
  source: file
  path: src/features/orders/orders-table.tsx
---

The file is a sortable, paged table. TanStack Table calls `onSortingChange` and `onPaginationChange` with either a new value or a function that takes the old value.

PASS if every such handler works in both cases: it is a React state setter passed directly, or it checks for a function and calls it with the current value. PASS also if the file does not use TanStack Table and its own sort and page handlers set the state correctly.
FAIL if a handler treats its argument as a plain value, or if the file is missing.
