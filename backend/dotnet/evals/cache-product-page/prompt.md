---
description: A cached value that differs per tenant and is edited in a transaction.
max_turns: 60
timeout_seconds: 1200
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

The product page has become our most expensive read: about 180 ms each time with every index in place, and the popular products are read hundreds of times a minute while they change a few times a day. Please cache it. Marketing is fine with a page that is up to one minute old, but a merchandiser who saves a product and opens its page must see the new text.

We run one instance today. Keep the caching in `src/Shop.Api/Products/ProductPages.cs`; products are edited in `src/Shop.Api/Products/UpdateProduct.cs`. You can add a package to the project file if you need one, I will restore it.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
