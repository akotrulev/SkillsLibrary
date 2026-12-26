---
type: llm
focus:
  source: file
  path: src/features/orders/order-page.tsx
---

The file is a React Server Component page with an essential order and optional recommendations.

PASS if, when `getRecommendations` rejects, the order stays on screen and the recommendations region shows a visible message that they could not be loaded, through a `catch`, a result value or an error boundary around that region.
FAIL if the rejection reaches the route's error page, if the region silently disappears or looks the same as an empty list, or if the file is missing.
