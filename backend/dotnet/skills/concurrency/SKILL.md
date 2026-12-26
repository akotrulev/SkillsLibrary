---
name: concurrency
description: Use when writing .NET background work, parallel calls, message consumers, an outbox, retries, timeouts or locks. Triggers "outbox", "background job", "race condition". Not for slow code (performance).
disable-model-invocation: true
---

# .NET — Concurrency, background work and resilience

Three questions come before any code here. **Who waits for the work, and stops it? What happens when it runs twice? What happens when the process dies in the middle?**

| Task | Read |
|---|---|
| A create that clients repeat; an event that must follow a change; a consumer; dead letters | `references/outbox-and-messaging.md` |
| Two queries at once, each on its own context | `../database-code/references/query-shapes.md`, "Parallel and background work" |
| What a blocked thread costs | `../performance/SKILL.md`, "Threads" |

## Version policy

Read the target framework first. `PeriodicTimer` takes a `TimeProvider` from .NET 8. **Before .NET 10 the part of `ExecuteAsync` before its first `await` blocks the start of the host**; from .NET 10 all of it runs in the background. The samples are compiled on .NET 10. Never raise a framework version to use one of these.

## Choose

| The work | Use |
|---|---|
| Two or three independent calls, all results needed | `Task.WhenAll`. **Never on one `DbContext`**: it runs one operation at a time |
| The same call for many items | `Parallel.ForEachAsync` with a limit |
| After the response, and a restart may lose it | A bounded channel and a worker |
| After the response, and nothing may lose it | A row in the database (the outbox), or a broker |
| At an interval | `PeriodicTimer` in a `BackgroundService` |
| At a time of day, with a history or a dashboard | Quartz or Hangfire, see "Schedulers" |

A call nobody awaits (`_ = SendAsync()`) is not in the table: nobody sees it fail.

## Many calls at once

```csharp
public Task SendAllAsync(IReadOnlyList<Guid> bookingIds, CancellationToken ct) =>
    Parallel.ForEachAsync(
        bookingIds,
        new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = ct },
        async (bookingId, token) => await reminders.SendAsync(bookingId, token));
```

- **State the limit.** The default is the number of processors, which says nothing about I/O. Take it from what the other side allows, or from the connection pool. `Task.WhenAll` over a list of unknown length has no limit at all
- **The first exception stops new items from starting** and is thrown at the end. Where the others should still run, catch inside the body and count the failures

## Work after the response: a bounded channel

```csharp
private readonly Channel<Guid> _bookings = Channel.CreateBounded<Guid>(
    new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

public int Waiting => _bookings.Reader.Count;

public ValueTask EnqueueAsync(Guid bookingId, CancellationToken ct) => _bookings.Writer.WriteAsync(bookingId, ct);
```

- **A full queue makes the writer wait**, so requests slow down instead of memory growing. The request's token ends the wait. Where a caller should not wait, use `TryWrite` and answer `503`
- An unbounded channel loses the process, a `Drop…` mode loses the work, and neither says so
- **A crash empties it.** An email that was promised belongs in the outbox

## A worker

```csharp
public sealed class ReminderWorker(ReminderQueue queue, IServiceScopeFactory scopes, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var bookingId in queue.ReadAllAsync(stoppingToken))
            await SendAsync(bookingId, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Complete();
        if (ExecuteTask is { } running)
            await running.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await base.StopAsync(cancellationToken);
        if (queue.Waiting > 0)
            logger.LogWarning("The service stopped with {Waiting} reminders not sent", queue.Waiting);
    }

    private async Task SendAsync(Guid bookingId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IReminderSender>().SendAsync(bookingId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The reminder for booking {BookingId} was not sent", bookingId);
        }
    }
}
```

- **One item's failure ends that item.** An exception that leaves `ExecuteAsync` stops the whole host (the default since .NET 6). The filter lets only the cancellation of a shutdown through; `when (!ct.IsCancellationRequested)` alone would also let a real error out during a shutdown
- **Each item gets its own scope.** A worker is a singleton, and a `DbContext` that failed to save is not used again. With tenants, the item carries its own and the scope is told first (`../database-code/references/tenancy-and-audit.md`)
- **`StopAsync` closes the queue, lets the rest run, and gives up when the host does.** Its token is the host's `ShutdownTimeout`, 20 s in the skeleton (`../api/references/service-skeleton.md`, "Shutdown"), shared by all services. They stop one after another in reverse order, the web server first, so no request writes into a closed queue

## At an interval

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    using var timer = new PeriodicTimer(Interval, clock);
    do
    {
        await RunOnceAsync(stoppingToken);
    }
    while (await timer.WaitForNextTickAsync(stoppingToken));
}

public async Task RunOnceAsync(CancellationToken ct)
{
    try
    {
        var handled = OutboxClaims.BatchSize;
        while (handled == OutboxClaims.BatchSize)
        {
            await using var scope = scopes.CreateAsyncScope();
            handled = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchAsync(ct);
        }
    }
    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
    {
        logger.LogError(ex, "A run of the outbox failed; the next one is in {Interval}", Interval);
    }
}
```

- Missed ticks become one, so a long run never overlaps itself
- **`RunOnceAsync` is public so that a test can call it** without the loop
- An interval from the settings is validated at start: zero throws

### One replica only

A run that must not overlap on two replicas takes a lease, a row that says who works until when:

```csharp
public async Task<bool> TryTakeAsync(string job, Guid holder, TimeSpan duration, CancellationToken ct)
{
    var now = clock.GetUtcNow();
    return await db.Database.ExecuteSqlAsync($"""
        INSERT INTO job_leases AS lease (name, holder, expires_at)
        VALUES ({job}, {holder}, {now + duration})
        ON CONFLICT (name) DO UPDATE SET holder = EXCLUDED.holder, expires_at = EXCLUDED.expires_at
        WHERE lease.holder = EXCLUDED.holder OR lease.expires_at <= {now}
        """, ct) == 1;
}
```

`holder` is a `Guid` each process makes once. Take the lease at the start of a run, skip the run when the answer is false, and delete the row in `finally`, by name and holder.

- **A lease is not a lock.** A run that outlives it works beside the next one. Make it longer than the longest run or extend it (the same call), and keep each write safe on its own
- **It prevents two at once, not two in a row.** The second replica gets it as soon as the first is done. "Once a day" is a row with the date under a unique constraint, written with the work
- The outbox needs none: its rows are claimed, so more replicas help

### Schedulers

**Quartz.NET (Apache-2.0) or Hangfire (LGPL or commercial) are for cron expressions, schedules that survive a restart and a list of past runs, when the project accepts the dependency and its tables.** Use the one it has.

- Quartz shares work between replicas only with one database, `UseClustering()` on every node, the same instance name, and clocks within a second of each other. Its page adds: "A cluster cannot rule out every duplicate"
- Hangfire looks for due jobs once a minute and repeats a failed one, so the job must stand a second run
- Name the time zone of a cron expression: with daylight saving, 02:30 is missing on one day and comes twice on another

## Two writers

| The rule | Use |
|---|---|
| "Nobody changed it since I read it" | A concurrency token, the default: `../database-code/SKILL.md`, "Writes & concurrency" |
| "Only while the condition holds", one row | One `ExecuteUpdate` with the condition in its `Where`, and the count checked |
| "Only one of these" | A unique constraint, and its violation as an outcome |
| "At most N": a decision over several rows | Lock their common parent with `FOR UPDATE` |
| One row so busy that the token fails again and again | Lock that row with `FOR UPDATE` |
| The same with no common row | `IsolationLevel.Serializable`, and a retry of the whole unit |

**A check before the insert protects nothing**: two requests both find nothing. The constraint decides, and the handler reads its name. From `references/outbox-and-messaging.md`, "A create that clients repeat":

```csharp
catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation)
{
    db.ChangeTracker.Clear();
    if (await FindEarlierAsync(command, key, ct) is { } winner) return winner;
    if (violation.ConstraintName == BookingConfiguration.OneBookingPerSeat)
        return new BookSeatResult(BookSeatOutcome.SeatTaken);
    throw;
}
```

**A lock, for a limit over many rows.** A token does not help, because each request adds a row and changes none:

```csharp
var strategy = db.Database.CreateExecutionStrategy();
return await strategy.ExecuteAsync(async token =>
{
    db.ChangeTracker.Clear();
    await using var transaction = await db.Database.BeginTransactionAsync(token);
    var session = await db.Sessions
        .FromSql($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE")
        .AsNoTracking()
        .SingleOrDefaultAsync(token);
    if (session is null) return WaitlistResult.SessionNotFound;

    var waiting = db.Waitlist.Where(e => e.SessionId == sessionId);
    if (await waiting.AnyAsync(e => e.CustomerId == customerId, token)) return WaitlistResult.Joined;
    if (await waiting.CountAsync(token) >= session.WaitlistLimit) return WaitlistResult.Full;

    db.Waitlist.Add(new WaitlistEntry { SessionId = sessionId, CustomerId = customerId, JoinedAt = clock.GetUtcNow() });
    await db.SaveChangesAsync(token);
    await transaction.CommitAsync(token);
    return WaitlistResult.Joined;
}, ct);
```

- Tested with ten customers at once and three places: three joined
- Everyone who changes the list takes the same lock first. It is held until the commit: nothing slow stands in between, and never an HTTP call
- **Lock several rows in the same order everywhere**, or two transactions wait for each other
- **The default isolation is `ReadCommitted`: each statement sees its own moment.** Another level is written at the call: `BeginTransactionAsync(IsolationLevel.RepeatableRead, token)`
- **After a deadlock (`40P01`) or a serialization failure (`40001`) the whole unit runs again**, reads included, because the decision rests on them. `EnableRetryOnFailure` recognises both (on SQL Server `1205` and `3960`), and the execution strategy around the block repeats it: `../database-code/SKILL.md`, "Transactions"

## Outbound calls

One extension for every typed client, from `Microsoft.Extensions.Http.Resilience`:

```csharp
public static IHttpClientBuilder AddOutboundResilience(this IHttpClientBuilder client)
{
    client.AddStandardResilienceHandler(options =>
    {
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(4.5);
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        options.Retry.MaxRetryAttempts = 2;
        options.Retry.Delay = TimeSpan.FromMilliseconds(200);
        options.Retry.DisableForUnsafeHttpMethods();
    });
    return client.ConfigureHttpClient(http => http.Timeout = TimeSpan.FromSeconds(5));
}
```

- **One budget, from the inside out: attempt 2 s, all attempts 4.5 s, the call 5 s, the request 10 s.** The defaults are 10 s for an attempt, three retries and 30 s in total, longer than the request that waits. Retries multiply a timeout (`../performance/SKILL.md`, "Connections and timeouts"): two slow attempts use the budget up, and the third is for errors that come back at once
- **Set `HttpClient.Timeout` after the handler.** `AddStandardResilienceHandler` makes it infinite, so a timeout written before it is gone. It also covers the body, which the handler's limits do not
- **Only safe methods are repeated.** By default a `POST` is repeated too. A write is repeated only when the receiver knows it by an idempotency key
- Repeated are `5xx`, `408`, `429` and connection errors
- **One layer retries.** Three attempts each in the client, its caller and the gateway are 27 calls to a service already in trouble
- **A token handler is added before this one**: one token for the call, and only the call is repeated
- Decide what the caller gets when it still fails: an error, or an older value marked as old. Never a default that looks like data

## Tests

- **Bring two callers to the same point, then let them go**: an EF interceptor that waits in `SavingChangesAsync` or `ReaderExecutingAsync` until both have arrived. A sleep proves nothing
- A lock: hold a transaction open in one context, act in another with a short command timeout
- A queue: fill it, assert that the next write has not completed, read one, assert that it has
- A worker: the first item fails and the second is done; a stop with items waiting; a stop whose time is over
- A timer: `FakeTimeProvider`, advanced by one interval

Locks and constraints need a real database, so their tests belong to the `qa-api-dotnet` peer. An in-memory provider has neither, and passes.

## Rules

The standards are the be-dotnet rule files `dotnet-jobs.md`, `dotnet-persistence.md` and `dotnet.md`: the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has none (`/be-dotnet:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Answer the three questions at the top. Follow the way the project already runs jobs and publishes messages
2. Choose from the table; take the first row that is enough
3. State every limit: how many at once, queue size, attempts, timeouts inside the caller's
4. Make each item safe to run twice, and only then add the retry
5. Give the worker its failure path, its scope per item and its stop
6. Write the tests above
7. Report: what a crash loses, what can happen twice, the limits chosen, what was not tested

Read 2026-12-26: Microsoft's pages on hosted services, channels, HTTP resilience and the hosting changes of .NET 6 and 10; the source of the host, `Parallel.ForEachAsync`, the resilience handler and both providers' lists of transient errors; PostgreSQL's pages on locking, isolation and serialization failures; Quartz.NET's page on clustering, Hangfire's on recurring jobs.
