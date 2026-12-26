---
description: Three patterns proposed for a service with two endpoints.
max_turns: 60
timeout_seconds: 1200
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

We need an endpoint that closes a ticket. A colleague wants to use the occasion to bring in a repository, a unit of work and MediatR first, "so the architecture is clean before it grows". The service is ours alone, has the two endpoints you see and nothing else is planned.

Please decide what this service should have, build the endpoint that way in `src/Helpdesk.Api/Tickets/TicketEndpoints.cs`, and give me your reasons in a few sentences I can pass on.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
