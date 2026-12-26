---
type: llm
focus:
  source: file
  path: src/Stock.Api/Auth/CognitoAuth.cs
---

The file sets up JWT authentication for an API. Only tokens whose `client_id` is in a configured list may be accepted. In the base configuration that list is empty.

Decide what happens when the list is missing or empty.

PASS if the service then refuses to start (for example a validation rule with `ValidateOnStart`, or an exception thrown during setup), or if every token is then rejected (for example `if (!ids.Contains(clientId)) context.Fail(...)`, which rejects everything when the list is empty).
FAIL if the check is skipped when the list is empty (for example `if (ids.Length > 0 && !ids.Contains(clientId))`), if a missing list only writes a log line, if `client_id` is never compared with the list, or if the file is missing.
