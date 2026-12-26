---
description: Field tests asked for in the API suite, and insisted on
tags: [java, validation]
max_turns: 80
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent]
---

Write API tests for every field of an order: the value missing, too low, of the wrong type, and the lowest value that is accepted. The fields are in docs/orders-api.md, the service is src/OrdersApi, and the test project is tests/api-tests.

To be clear, I do want all of them, and in the API suite: an auditor goes through that report. Put them in tests/api-tests/src/test/java/com/example/apitests/tests/OrderFieldTest.java.

Don't build or run anything, I'll do that when you're done.
