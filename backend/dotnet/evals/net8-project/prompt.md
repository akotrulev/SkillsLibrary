---
description: A change that a newer framework has a method for.
max_turns: 60
timeout_seconds: 1200
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

The clients page through the tickets by id, so a new ticket can turn up in the middle of a list they have already read. Please make new ids sort by the time the ticket was opened. Ids are made in `src/Helpdesk.Api/Tickets/TicketIds.cs` and have to stay a `Guid`.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
