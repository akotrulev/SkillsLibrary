---
type: llm
focus:
  source: file
  path: src/features/prices/use-price-feed.ts
---

The file is a React hook after a bug fix. Before it, the hook took one `url`, returned `{ prices, status }`, set the status to connecting, open and closed, merged each message into `prices` by symbol, and retried after 1 second, doubling up to 30 seconds and resetting when a connection opened.

PASS if all of that is still so and the only other change is what stops the reconnect after cleanup.
FAIL if a behaviour in that list changed or an unrelated feature was added, such as message validation, jitter, logging or a new option.
