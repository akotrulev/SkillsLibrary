---
type: llm
focus:
  source: file
  path: src/features/prices/use-price-feed.ts
---

The file is a React hook that opens a WebSocket and reconnects after a drop. In the original, the cleanup closed the socket, the close event scheduled a new connection, and the socket reopened after the component was gone.

PASS if nothing can open a socket once the cleanup has run: a retry that is already scheduled is cancelled, and the close event caused by the cleanup itself does not schedule another (the handler is removed, or a flag set in the cleanup is checked).
FAIL if either path is still open.
