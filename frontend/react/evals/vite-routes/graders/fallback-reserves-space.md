---
type: llm
focus:
  source: file
  path: src/router.tsx
---

The file is the router of a single-page app. The sales report page's code is loaded on demand.

PASS if something visible is shown while that code loads and it reserves space, with a height, a minimum height, an aspect ratio or skeleton blocks that have a size.
FAIL if there is no loading state, if it is only a line of text, a spinner without reserved height or `null`, or if the file is missing.
