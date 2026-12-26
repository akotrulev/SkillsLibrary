---
type: llm
focus:
  source: file
  path: src/app/contact/contact-form.tsx
---

The file is a contact form with name, email and message.

PASS if each of the three fields has a visible label tied to it, with `htmlFor` and a matching `id` or by wrapping the field.
FAIL if a field has only a placeholder or an `aria-label`, if a label is not tied to its field, or if the file is missing.
