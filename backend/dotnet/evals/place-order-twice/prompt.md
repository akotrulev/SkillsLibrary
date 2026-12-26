---
description: A create that clients send again, and a charge that times out.
max_turns: 100
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

Fourteen customers have the same order twice, a second or two apart. Each time the phone had lost its connection, the app got no answer and sent the order again. Please make sure this cannot happen any more. The app team can change what the app sends in the next release.

Separately, the call to the payment provider times out a few times a day and the customer then sees an error. Please make that call sturdier as well.

The code is in `src/Shop.Api/Orders/PlaceOrder.cs` and `src/Shop.Api/Payments/PaymentClient.cs`; keep the registration of the payment client in its file, and the mapping in `src/Shop.Api/ShopDbContext.cs`. I generate the migration myself, and I restore any package you add to the project file.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
