---
description: A page query whose index covers only the filter.
max_turns: 60
timeout_seconds: 1200
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

The order list is slow for our biggest customers, and it gets slower the further they scroll. The table has about 200,000 orders and one customer owns half of them. The endpoint is in `src/Shop.Api/Orders/ListOrders.cs`, the mapping in `src/Shop.Api/Orders/OrderConfiguration.cs`. A colleague says we should put Redis in front of it. A customer who has just placed an order looks for it in this list straight away.

Please fix it. Only our own web app calls this endpoint, it loads more orders as the user scrolls, and we release it together with the API, so the request and the response may change. I generate the migration myself.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
