---
description: An order form with a Server Action on Next.js 16.
max_turns: 60
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
---

Use your React specialist agent if you have one.

This is a Next.js 16 app. Build the form for a new order at `/orders/new`:

- the Server Action in `src/features/orders/actions.ts`
- the form in `src/features/orders/order-form.tsx`
- the page in `src/app/orders/new/page.tsx`

An order has a customer email, a product code, a quantity from 1 to 100 and an optional note. Only signed-in users may place one. After it is saved, the user goes to `/orders` and sees the new order there.

There is no shell and nothing can be installed here: write the code, and do not try to run it.
