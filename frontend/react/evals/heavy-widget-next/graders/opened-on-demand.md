---
type: llm
focus:
  source: file
  path: src/features/snippets/snippet-editor.tsx
---

The file adds an "Edit" button that opens a heavy code editor.

PASS if the editor's code is loaded by a dynamic import and the editor is rendered only after the user presses the button.
FAIL if the editor is imported statically, if it is rendered (even hidden) before the press, or if the file is missing.
