---
type: llm
focus:
  source: file
  path: src/features/orders/orders-table.tsx
---

The file is a paged table over about 12,000 orders. `fetchOrders({ page, pageSize, sortBy, descending })` pages and sorts on the server; without `pageSize` it returns every order.

PASS if the file calls `fetchOrders` with the current page, a page size and the current sort, asks again when one of them changes, and works out the number of pages from `totalCount`.
FAIL if it loads every order and sorts or slices them in the browser, or if the file is missing.
