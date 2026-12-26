---
type: llm
focus:
  source: file
  path: src/features/orders/order-form.tsx
---

The file is a client form that submits to a Next.js Server Action. React 19 clears uncontrolled fields after a form action finishes, also when the action answered with validation errors.

PASS if, after the server answers with validation errors, every field still shows what the user typed: the inputs take their `defaultValue` from the values the action returned, or their value is kept in client state.
FAIL if an uncontrolled field without such a `defaultValue` is submitted through the form's `action`, so that it comes back empty, or if the file is missing.
