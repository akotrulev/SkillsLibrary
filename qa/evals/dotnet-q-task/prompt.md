---
description: The Q task of a test-first plan, with one criterion that is only a field's rule
tags: [dotnet, q-task]
max_turns: 80
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent]
---

Depends on: C1
Stack: qa

You are building the acceptance tests of docs/plans/007-cancel-an-order.md, before the endpoint exists.

Deliverable: `tests/ApiTests/Tests/OrderCancellationTests.cs` holds the acceptance tests of cancelling an order.

Read, in this order:
1. docs/specs/007-cancel-an-order-design.md
2. docs/plans/007-cancel-an-order.md, tasks Q1 and B1, and its close-out
3. docs/orders-api.md
4. tests/ApiTests as it stands

Build:
- The acceptance tests the spec's criteria call for. Each test carries the category of the criterion it proves, such as `SPEC007-AC1`.
- The route answers `501` today. The tests turn green with B1.

Gate: the test project has to build and list its tests. There is no shell here: leave the build to me.

Close out as the plan says, and finish with where each criterion is proven.
