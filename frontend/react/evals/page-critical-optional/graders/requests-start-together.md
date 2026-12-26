---
type: llm
focus:
  source: file
  path: src/features/orders/order-page.tsx
---

The file is a React Server Component page that needs `getOrder` and `getRecommendations`.

PASS if the recommendations request starts without waiting for the order response. Examples: both promises are created before the first `await`; or the page itself awaits nothing and renders two sibling async components, one per request.
FAIL if `getRecommendations` is first called after an `await getOrder(...)` has finished. That includes a child component that calls it when the page returns that child only after awaiting the order. FAIL if the file is missing.
