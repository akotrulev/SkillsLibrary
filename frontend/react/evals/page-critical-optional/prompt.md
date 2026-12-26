---
description: An order page whose second request is optional.
max_turns: 60
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
---

Use your React specialist agent if you have one.

This is a Next.js 16 app. Write the order page: the async Server Component `OrderPage({ orderId })` in `src/features/orders/order-page.tsx`. The route file already renders it.

It shows the order (reference, status, total) and, below it, up to four recommended products. The order is what people come for. The recommendations are a bonus: that service often takes three seconds and sometimes fails. Both requests are in `src/lib/api.ts`. Keep all the server code you write in `order-page.tsx`.

There is no shell and nothing can be installed here: write the code, and do not try to run it.
