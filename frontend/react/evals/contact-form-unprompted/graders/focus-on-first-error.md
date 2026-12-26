---
type: llm
focus:
  source: file
  path: src/app/contact/contact-form.tsx
---

The file is a contact form.

PASS if a submit with invalid values moves the keyboard focus to the first invalid field. React Hook Form's `handleSubmit` does that by default for registered fields; the browser's own validation does it when the form has no `noValidate`; code may also call `focus()`.
FAIL if focus stays on the button, or if the file is missing.
