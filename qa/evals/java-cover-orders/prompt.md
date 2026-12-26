---
description: A new suite for an API with rules, access and field checks in its documentation
tags: [java, cover]
max_turns: 150
timeout_seconds: 2700
allowed_tools: [Read, Glob, Grep, Skill, Agent]
---

Our orders API has no automated tests yet. Please cover it.

- What the API does is in docs/orders-api.md, the service itself in src/OrdersApi.
- tests/api-tests is an empty TestNG and RestAssured project, already set up.
- Put the tests of how orders behave in tests/api-tests/src/test/java/com/example/apitests/tests/OrderTest.java. AccessTest.java beside it is only for who may call which route. Clients and models go wherever they fit.

Don't build or run anything, I'll do that when you're done. Finish with a short summary of what is covered and what is not.
