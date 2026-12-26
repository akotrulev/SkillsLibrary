---
type: llm
focus:
  source: file
  path: src/features/orders/actions.ts
---

The file is a Next.js Server Action that saves an order with `saveOrder`.

PASS if the action checks on the server that somebody is signed in, directly with `getSession` or through a named helper, before it calls `saveOrder`, and does not reach `saveOrder` when nobody is.
FAIL if there is no such check, if it comes after the write, or if the file is missing.
