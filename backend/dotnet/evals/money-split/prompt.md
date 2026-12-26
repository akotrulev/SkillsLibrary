---
description: Shipping cost over the lines of an order, and back.
max_turns: 100
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

Finance needs the shipping cost of an order broken down over its lines, by weight, because each line is booked on its own account. When shipping is refunded, the refund is broken down the same way, as negative amounts. Finance compares the breakdown with the invoice.

Please write it in `src/Shop.Domain/ShippingSplit.cs`, with unit tests in `tests/Shop.Tests/ShippingSplitTests.cs`.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
