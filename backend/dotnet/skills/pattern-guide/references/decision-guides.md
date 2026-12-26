# Decision guides

Six choices that come back in every service. Each table asks about facts, and its first option is the default. **Leave the default only when the facts in another column are true of this code now**, not when they may become true. Then read the skill named under the table: it has the code and the limits.

- Cache or index
- Inline, channel or broker
- EF or SQL
- Result or exception
- Controllers or minimal APIs
- Optimistic or pessimistic
- Example: a decision
- Example: a report

## Cache or index

| Ask | Index (default) | Cache, with the index in place |
|---|---|---|
| What does the plan show? | A sort, or rows read and thrown away | The index is used, and the measured cost is still high |
| Does the read repeat? | Each call asks for something else | The same key, many times within the lifetime |
| How old may the answer be? | It must be current, or a write depends on it | Someone accepts a stated age |

A cache needs all three on the right. `../../database-code/SKILL.md`, "Every new query names its index"; `../../caching/SKILL.md`, "Cache at all?" and "Which layer".

## Inline, channel or broker

| Ask | In the request (default) | Bounded channel and a worker | Outbox row |
|---|---|---|---|
| Does the caller need the result? | Yes | No | No |
| Does it fit in the request's time limit? | Yes | No | No, or the other side may be down |
| What if the process dies halfway? | The caller sees an error and tries again | The work is lost, and that is acceptable | Nothing may be lost |

The outbox needs no broker while the consumer lives in the same service. A broker is earned when another service consumes the message, or the project already runs one. Timed work, many calls at once: `../../concurrency/SKILL.md`, "Choose". The outbox: `../../concurrency/references/outbox-and-messaging.md`.

## EF or SQL

| Ask | LINQ (default) | `ExecuteUpdate`, `ExecuteDelete` | SQL through EF |
|---|---|---|---|
| What is it? | A read, or a change to entities you loaded | One change to many rows, or one row with a condition | A window function, an upsert, a row lock |
| What do you give up? | Nothing | Change tracking, interceptors, the concurrency token | The compiler's check, and in SQL without an entity the tenant filter |

"LINQ is slow" is no reason yet: read the SQL and its plan first. `../../database-code/SKILL.md`, "ExecuteUpdate and ExecuteDelete"; `../../database-code/references/query-shapes.md`, "Raw SQL" and "Bulk load".

## Result or exception

| Ask | Return value (default) | Exception |
|---|---|---|
| Does it happen in normal use? | Yes: not found, already cancelled, seat taken | No: a broken invariant, a lost connection |
| Does the caller act on it? | Yes, with another status or another path | No: it is logged once, and the request fails |

Take the smallest type that tells the outcomes apart: `null`, a `bool`, an enum, then a record. No result library for this. A project that maps domain exceptions to statuses in one handler keeps doing so. `../../api/SKILL.md`, "Endpoints" and "Errors: one shape".

## Controllers or minimal APIs

| Ask | What the service already has (default) | Minimal APIs | Controllers |
|---|---|---|---|
| Are there endpoints yet? | Yes: new ones follow them | No | No |
| Does it need OData, custom model binders or validators, or application parts? | It does not matter | No | Yes ([Microsoft](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/apis)) |

`../../api/SKILL.md`, "Controllers or minimal APIs", has the two side by side.

## Optimistic or pessimistic

| Ask | Concurrency token (default) | Row lock |
|---|---|---|
| How often do two writers meet? | Seldom | So often that the token fails again and again |
| What does the rule read? | The row it changes | Several rows: "at most three on the waiting list" |
| What passes between the read and the write? | Anything, even a person thinking | One short transaction, with no call to another service |

Look for something cheaper than both first: a unique constraint for "only one", a condition in the `Where` of `ExecuteUpdate` for "only while". `../../concurrency/SKILL.md`, "Two writers", has all six cases.

---

## Example: a decision

**The request:** "The order list is slow for our big customers. Put a repository in front of it and cache it in Redis."

The facts, invented except for the two plans, which are measured in `../../database-code/references/query-shapes.md`:

| Fact | Value | From |
|---|---|---|
| Rows, now and in a year | 200,000; 400,000 | the prompt; the second is assumed from this year's growth |
| Reads against writes | about 50 to 1 | the request metrics the user pasted |
| Target | none given; p95 under 200 ms | assumed |
| Accepted age | none: a customer looks for the order just placed | the prompt |
| Repeat | a read, harmless | the code |
| Replicas | 3 | `deploy/values.yaml` |

**Cache or index?** The only index is on `(customer_id)`. Half of the table belongs to this customer, so the database reads all of it and sorts 100,000 orders to return 20. The first row of the table says index, and "no accepted age" rules the cache out by itself.

```csharp
builder.HasIndex(o => new { o.CustomerId, o.PlacedAt, o.Id })
    .IsDescending(false, true, true)
    .HasDatabaseName("idx_orders_customer_id_placed_at_id");
```

**A repository?** One handler runs this query over one `DbContext`, and no layering rule forbids EF Core here. "When to use" in `patterns` does not hold: no pattern.

What the report says:

```
Decided: one index on (customer_id, placed_at DESC, id DESC), no cache, no repository. The plan sorted 100,000 rows for a page of 20
Assumed: 400,000 rows in a year; p95 under 200 ms is the target
Performance: first page, 200,000 orders, local PostgreSQL 18: 2,470 buffers → 23; response time not measured
```

The request asked for two parts and got neither. The report therefore says why, and what would change the answer: an age the customer accepts, or a second source of orders.

## Example: a report

**The task:** "A customer can cancel an order within 30 minutes." It ran in a queue, with nobody to ask. The names and numbers are invented; the level of detail is the point.

```
Mode: EXTEND — a customer cancels an own order within 30 minutes of placing it
TFM / EF Core: net10.0 / 10.0.16   Rules: project
Orientation: DELTA (3 files moved since the last run)
Changed: src/Shop.Api/Orders/CancelOrderHandler.cs — new: the time limit, the version check
         src/Shop.Api/Orders/OrderEndpoints.cs — POST /orders/{id}/cancel, policy orders:write
         tests/Shop.UnitTests/Orders/OrderCancellationTests.cs — new, 7 tests
Decided: concurrency token, no lock: two writers on one order are rare, and the rule reads that order only
         outcomes as an enum (NotFound, TooLate, Conflict), as in the other handlers
Assumed: 30 minutes count from PlacedAt in UTC, and exactly 30:00 is still allowed. The spec gives no edge; one constant and one test change it
Gate evidence: dotnet build: 0 warnings. dotnet test --filter OrderCancellation: 7 passed. Branches of the new code: 94%
Reviewed by: be-dotnet:be-dotnet-reviewer (authorization changed): 1 major, fixed: the query did not filter by customer
Signals added: log "Order {OrderId} cancelled", counter orders.cancelled
Unverified: 404 for another customer's order and 409 on a conflict, over HTTP and on PostgreSQL (qa-api-dotnet)
Environment prerequisites: none
Orientation cache: updated
Left out of scope: OrderRefundHandler has no time limit either; not in the task
```

What makes it useful: each assumption says how to undo it, `Unverified:` names who can settle it, and the reviewer's finding is told although it is fixed.
