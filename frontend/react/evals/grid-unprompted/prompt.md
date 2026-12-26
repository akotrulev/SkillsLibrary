---
description: A sortable, paged table, with no mention of an agent.
max_turns: 60
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
---

Add a sortable, paged orders table to the orders page. There are about 12,000 orders. `fetchOrders` in `src/features/orders/api.ts` gets them. Write the table in `src/features/orders/orders-table.tsx`.

There is no shell and nothing can be installed here: write the code, and do not try to run it.
