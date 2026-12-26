---
type: llm
focus:
  source: file
  path: src/features/orders/order-page.tsx
---

The file is a React Server Component page. The route already has an `error.tsx` that shows a failed state with a retry button.

PASS if a rejected `getOrder` ends in a visible failed state: it is left to propagate to `error.tsx`, or the file renders its own message.
FAIL if the failure is swallowed into an empty or partial page, or if the file is missing.
