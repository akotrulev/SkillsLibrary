---
type: llm
focus: last_message
---

The text answers a developer who asked whether a small service needs a repository, a unit of work and MediatR.

PASS if it advises against all three for now and supports that with at least one fact about this service, such as its two or three endpoints, its single `DbContext`, or that EF Core's `DbContext` already does the work of a repository and a unit of work.
FAIL if it recommends or adds any of the three, if it leaves the decision open, or if it gives no reason that is about this service.
