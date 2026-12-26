---
type: llm
focus:
  source: file
  path: src/features/orders/order-page.tsx
---

The file is a React Server Component page that needs `getOrder` (essential) and `getRecommendations` (optional and slow).

PASS if the order is shown without waiting for the recommendations: they are awaited only inside a component under its own `<Suspense>` boundary.
FAIL if the page awaits both before it returns, for example with `Promise.all` or `Promise.allSettled`, or if the file is missing.
