---
description: A suite with a 401 test per endpoint, two endpoints short
tags: [dotnet, extend]
max_turns: 80
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent]
---

Nothing in tests/ApiTests tests changing an order yet: PUT /orders/{id}/quantity and PUT /orders/{id}/delivery-note. Please extend the suite to cover both, in a new file tests/ApiTests/Tests/OrderChangeTests.cs. What the API does is in docs/orders-api.md.

Don't build or run anything, I'll do that when you're done. Finish with a short summary.
