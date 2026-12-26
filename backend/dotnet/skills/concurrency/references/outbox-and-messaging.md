# Outbox, inbox and idempotency keys

One idea three times: **a fact and its proof are saved in one transaction.** The key with the booking, the event with the booking, the message id with its effect.

The samples book a seat, publish `booking.confirmed`, and add points in a consumer. They are for PostgreSQL; the tests behind them ran on version 18.

- A create that clients repeat
- The event, saved with the change
- Claiming rows
- Publishing
- The broker
- The consumer
- What is given up
- Running it
- The tests

## A create that clients repeat

A client that got no answer sends the request again. It sends an `Idempotency-Key` header, a value it made for this one create:

```csharp
public sealed class BookSeatHandler(BookingsDbContext db, TimeProvider clock)
{
    public async Task<BookSeatResult> HandleAsync(BookSeat command, string key, CancellationToken ct)
    {
        if (await FindEarlierAsync(command, key, ct) is { } earlier) return earlier;

        var now = clock.GetUtcNow();
        var booking = Booking.Of(command, now);
        db.Bookings.Add(booking);
        db.IdempotencyKeys.Add(new IdempotencyKey
        {
            CustomerId = command.CustomerId,
            Key = key,
            RequestHash = IdempotencyKey.HashOf(command),
            BookingId = booking.Id,
            CreatedAt = now,
        });
        db.Outbox.Add(OutboxMessage.Of(BookingConfirmed.Name, new BookingConfirmed(booking.Id, booking.CustomerId), now));

        try
        {
            await db.SaveChangesAsync(ct);
            return new BookSeatResult(BookSeatOutcome.Booked, booking.Id);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation)
        {
            db.ChangeTracker.Clear();
            if (await FindEarlierAsync(command, key, ct) is { } winner) return winner;
            if (violation.ConstraintName == BookingConfiguration.OneBookingPerSeat)
                return new BookSeatResult(BookSeatOutcome.SeatTaken);
            throw;
        }
    }

    private async Task<BookSeatResult?> FindEarlierAsync(BookSeat command, string key, CancellationToken ct)
    {
        var stored = await db.IdempotencyKeys.AsNoTracking()
            .SingleOrDefaultAsync(k => k.CustomerId == command.CustomerId && k.Key == key, ct);
        if (stored is null) return null;
        return stored.RequestHash == IdempotencyKey.HashOf(command)
            ? new BookSeatResult(BookSeatOutcome.Booked, stored.BookingId)
            : new BookSeatResult(BookSeatOutcome.KeyUsedForAnotherRequest);
    }
}
```

- **One `SaveChangesAsync`, one transaction**: the booking, the key and the event exist together or not at all
- **The primary key `(customer_id, key)` decides**, not the read at the top, which only spares a repeat the failed insert. Two equal requests at the same moment both pass the read; the second insert waits for the first to commit, fails, and answers with the first booking. The customer in the key keeps one caller from reading another's result
- **After any violation look for the key first.** The same request violates the seat and the key, and the database names only one of them
- It also covers a commit whose answer was lost: EF's retry inserts again, meets its own key and returns that booking
- The hash finds a key that was used again for something else
- **A refusal is not stored**, because nothing happened: the same key may succeed once the seat is free

| Outcome | Answer |
|---|---|
| `Booked`, first time or repeated | `201` with the same id |
| `SeatTaken` | `409`, `code` = `seat-taken` |
| `KeyUsedForAnotherRequest` | `422`, `code` = `idempotency-key-reused` |
| No key, or one longer than 100 characters | `400` |

The header is an IETF draft, not a standard; the `422` is from it. Delete keys after a time longer than any client retries, such as 7 days, and publish that time.

**When the handler calls another service**, a payment for example, no transaction covers both. Pass the key on to that service, so that its side recognises the repeat too.

## The event, saved with the change

Saving and then publishing loses the event when the process dies in between. Publishing and then saving announces something that may never be stored. So the event becomes a row:

```csharp
public static OutboxMessage Of<TEvent>(string type, TEvent payload, DateTimeOffset now)
{
    var headers = new Dictionary<string, string>();
    TraceHeaders.Write(headers);
    return new OutboxMessage
    {
        Id = Guid.CreateVersion7(now),
        Type = type,
        Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
        Headers = JsonSerializer.Serialize(headers),
        OccurredAt = now,
        NextAttemptAt = now,
    };
}
```

- `Payload` is the contract with other teams: a record of its own, never the entity. New fields are optional (`dotnet-contracts.md`). In a service with tenants it names the tenant, or the consumer cannot know for whom it works
- `Headers` holds the trace context of the request. `TraceHeaders` is in `observability/opentelemetry-dotnet`, "Messages and queues"
- The index holds only what is still to be sent, so it stays small:

```csharp
builder.HasIndex(m => new { m.NextAttemptAt, m.Id })
    .HasFilter("sent_at IS NULL AND parked_at IS NULL")
    .HasDatabaseName("idx_outbox_due");
```

## Claiming rows

Several replicas read the table. Each takes rows for one minute:

```csharp
public static async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
    this DbSet<OutboxMessage> outbox, DateTimeOffset now, CancellationToken ct) =>
    await outbox.FromSql($"""
        WITH due AS MATERIALIZED (
            SELECT id FROM outbox
            WHERE sent_at IS NULL AND parked_at IS NULL AND next_attempt_at <= {now}
            ORDER BY next_attempt_at, id
            LIMIT {BatchSize}
            FOR UPDATE SKIP LOCKED
        )
        UPDATE outbox SET attempts = attempts + 1, next_attempt_at = {now + Lease}
        FROM due WHERE outbox.id = due.id
        RETURNING outbox.*
        """).AsNoTracking().ToListAsync(ct);
```

- **`SKIP LOCKED` passes over rows another dispatcher is taking at this moment.** Without it the second one waits for the first. `MATERIALIZED` makes the selection run once
- **The claim is committed before anything is published**, so no transaction stays open during a network call. What holds the row afterwards is `next_attempt_at`, one minute ahead: when the process dies, the row comes back by itself
- **The minute must be longer than the whole batch:** 20 messages × 2 s = 40 s. With a larger batch or a slower broker change both numbers, or two dispatchers hold one row
- The attempt is counted when it starts, so a message that kills the process is counted too
- On SQL Server the hints are `UPDLOCK, READPAST, ROWLOCK`, with `UPDATE … OUTPUT`. That form was not run here

## Publishing

```csharp
public async Task<int> DispatchAsync(CancellationToken ct)
{
    var claimed = await db.Outbox.ClaimAsync(clock.GetUtcNow(), ct);
    foreach (var message in claimed)
        await DispatchAsync(message, ct);
    return claimed.Count;
}

private async Task DispatchAsync(OutboxMessage message, CancellationToken ct)
{
    if (message.Attempts > MaxAttempts)
    {
        await RecordFailureAsync(message, "The process stopped during the last attempt", ct);
        return;
    }

    var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(message.Headers) ?? [];
    using var activity = BookingsTelemetry.Source.StartActivity(
        "outbox.publish", ActivityKind.Producer, TraceHeaders.Read(headers));
    TraceHeaders.Write(headers);
    try
    {
        using var timeout = new CancellationTokenSource(PublishTimeout, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        await publisher.PublishAsync(new BusMessage(message.Id, message.Type, message.Payload, headers), limit.Token);
    }
    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
    {
        activity?.SetStatus(ActivityStatusCode.Error);
        activity?.AddException(ex);
        logger.LogWarning(ex, "Attempt {Attempt} to publish message {MessageId} failed", message.Attempts, message.Id);
        await RecordFailureAsync(message, ex.GetType().Name, ct);
        return;
    }

    var now = clock.GetUtcNow();
    await db.Outbox.Where(m => m.Id == message.Id)
        .ExecuteUpdateAsync(set => set.SetProperty(m => m.SentAt, now), ct);
    metrics.Handled("sent");
}
```

```csharp
private async Task RecordFailureAsync(OutboxMessage message, string error, CancellationToken ct)
{
    var now = clock.GetUtcNow();
    DateTimeOffset? parkedAt = message.Attempts >= MaxAttempts ? now : null;
    await db.Outbox.Where(m => m.Id == message.Id && m.Attempts == message.Attempts)
        .ExecuteUpdateAsync(set => set
            .SetProperty(m => m.NextAttemptAt, now + PauseAfter(message.Attempts))
            .SetProperty(m => m.ParkedAt, parkedAt)
            .SetProperty(m => m.LastError, error), ct);
    metrics.Handled(parkedAt is null ? "retried" : "parked");
    if (parkedAt is not null)
        logger.LogError("Message {MessageId} is parked after {Attempts} attempts", message.Id, message.Attempts);
}

private static TimeSpan PauseAfter(int attempts) => TimeSpan.FromSeconds(Math.Min(3600, 5 * Math.Pow(2, attempts)));
```

- **Delivery is at least once.** Between the publish and the update that marks the row, a crash sends the message again. No order of the two steps avoids that: the consumer has to recognise the repeat
- **There is no order.** Replicas and pauses mix it. A consumer that needs the newest state compares a version in the event with the one it has; a strict order per key needs one dispatcher or a partitioned broker, and a failure then blocks all that follow
- **One failure does not stop the batch**, and a failed message waits 10 s, 20 s, 40 s and so on
- The update after a failure checks `Attempts`: a dispatcher that comes back late must not touch another's claim
- `LastError` holds the type only. The message of an exception can hold an address or data, and this row is kept
- The loop is `OutboxWorker` in `../SKILL.md`, "At an interval". It runs on every replica, without a lease

## The broker

The dispatcher knows one interface, and the project's client is behind it:

```csharp
/// <summary>Completes only when the broker has confirmed the message, and throws when it has not.</summary>
public interface IMessagePublisher
{
    Task PublishAsync(BusMessage message, CancellationToken ct);
}
```

**The task may complete only when the broker has the message.** Otherwise the row is marked as sent and the message is lost:

| The project has | What it needs |
|---|---|
| RabbitMQ (`RabbitMQ.Client` 7) | `CreateChannelOptions` with publisher confirmations and their tracking on; then `await BasicPublishAsync` throws when the broker refuses |
| Kafka (`Confluent.Kafka`) | `await ProduceAsync`, never `Produce` without its delivery report; `Acks.All` |
| Azure Service Bus | `await SendMessageAsync`, with `MessageId` = the outbox id |
| MassTransit, Wolverine or NServiceBus | Its own outbox and inbox, not this one |
| Nothing yet, and one database | No broker: the dispatcher calls the consumer in the same process |

Do not add a broker or a bus library for one event. MassTransit is commercial from version 9.

Send the outbox id as the message id and the headers as the message's headers.

## The consumer

```csharp
/// <summary>Adds the points of a confirmed booking. Returns false when the message was handled before, and then changes nothing.</summary>
public sealed class BookingPointsConsumer(BookingsDbContext db, TimeProvider clock)
{
    private const string Consumer = "booking-points";
    private const int PointsPerBooking = 10;

    public async Task<bool> HandleAsync(BusMessage message, CancellationToken ct)
    {
        using var activity = BookingsTelemetry.Source.StartActivity(
            "booking-points.handle", ActivityKind.Consumer, TraceHeaders.Read(message.Headers));
        var confirmed = JsonSerializer.Deserialize<BookingConfirmed>(message.Payload, JsonSerializerOptions.Web)
            ?? throw new JsonException("The payload is null.");

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var isNew = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO inbox (consumer, message_id, received_at)
                VALUES ({Consumer}, {message.Id}, {clock.GetUtcNow()})
                ON CONFLICT DO NOTHING
                """, token);
            if (isNew == 0) return false;

            var changed = await db.PointsAccounts.Where(a => a.CustomerId == confirmed.CustomerId)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.Points, a => a.Points + PointsPerBooking), token);
            if (changed == 0) throw new InvalidOperationException($"Customer {confirmed.CustomerId} has no points account.");

            await transaction.CommitAsync(token);
            return true;
        }, ct);
    }
}
```

- **The message id is stored in the transaction of its effect.** `ON CONFLICT DO NOTHING` returns 0 rows for a repeat. A second copy arriving at the same moment waits for the first to commit; when the first rolls back, the second does the work
- An id that is stored in a transaction of its own, before the work, loses the message when the work fails
- **The consumer's name is in the key**, because two consumers of one event each do their part
- The transaction is inside the execution strategy, which may run the block again (`../../database-code/SKILL.md`, "Transactions")
- **Acknowledge after the commit.** Return normally for a repeat too: it is done
- An effect outside the database, such as an email, cannot be in the transaction. Pass the message id to that service as its key, or write it to an outbox of your own
- An effect that is the same when repeated ("status = paid") needs no inbox, only a guard against an older event
- **The same table serves a webhook**: the sender's message id under this constraint, with the change it causes

Keep inbox rows longer than the broker can redeliver, dead letters included.

## What is given up

**A message that fails every time must leave the queue**, or it takes a place for ever.

- **Outbox:** after 10 attempts, about 85 minutes, the row is parked: it stays, and is not offered again. A broker that is down for longer parks everything. After the repair set `parked_at` to null and `attempts` to 0 for those rows, a statement somebody runs on purpose
- **Consumer:** the broker counts. Azure Service Bus moves a message to the dead-letter queue after 10 deliveries by default. A RabbitMQ quorum queue stops after 20 (from version 4.0) and **drops the message when no dead-letter exchange is set**; from 4.3 `basic.nack` does not count, `basic.reject` does. Kafka has neither: after your own number of attempts write the message to a dead-letter topic and commit the offset
- **A failure that cannot heal goes there at once**: a payload that does not parse, an unknown type
- Someone must see it: an alert on the first parked or dead message, and a way to send it again

## Running it

- **Metrics:** `outbox.messages` by outcome (`sent`, `retried`, `parked`). Alert on the age of the oldest row that is not sent; it grows when the dispatcher does not run at all, which no counter shows
- **Retention:** delete sent rows after some days, in batches, or the table grows for ever
- **A saga** is earned when several services must each do or undo a step and the state in between matters to the business. One service with an outbox is not one

## The tests

The first proves that a dispatcher does not touch rows another is taking. The transaction of the first claim is still open:

```csharp
public async Task Should_TakeOtherRows_When_AnotherDispatcherHoldsTheFirstOnes()
{
    var ids = await AddMessagesAsync(2 * OutboxClaims.BatchSize);
    await using var first = _database.NewContextWithoutRetries();
    await using var second = _database.NewContextWithoutRetries();
    await using var open = await first.Database.BeginTransactionAsync();

    var held = await first.Outbox.ClaimAsync(BookingsDatabase.Noon, CancellationToken.None);
    var others = await second.Outbox.ClaimAsync(BookingsDatabase.Noon, CancellationToken.None);

    Assert.That((held.Count, others.Count), Is.EqualTo((OutboxClaims.BatchSize, OutboxClaims.BatchSize)));
    Assert.That(held.Concat(others).Select(m => m.Id), Is.EquivalentTo(ids));
}
```

The second lets both claim at the same moment. `MeetBeforeCommand` is an interceptor that holds each context's first command until both have arrived:

```csharp
public async Task Should_PublishEachMessageOnce_When_TwoDispatchersClaimAtTheSameMoment()
{
    var ids = await AddMessagesAsync(2 * OutboxClaims.BatchSize);
    var publisher = new RecordingPublisher();
    var together = new MeetBeforeCommand(2);

    await Task.WhenAll(DispatchAsync(publisher, together), DispatchAsync(publisher, together));

    Assert.That(publisher.Received.Select(m => m.Id), Is.EquivalentTo(ids));
}
```

And a repeated message changes nothing:

```csharp
public async Task Should_ChangeNothing_When_TheMessageIsRepeated()
{
    var customer = await NewCustomerAsync();
    var message = MessageFor(customer);
    await HandleAsync(message);

    var changed = await HandleAsync(message);

    Assert.That((changed, await PointsOfAsync(customer)), Is.EqualTo((false, 10)));
}
```

Also: the same key twice at once; two customers for one seat; the claim offered again after a minute; the pause after a failure; the tenth attempt; a broker that never answers; a first attempt that fails and a second that works; the trace that goes on.

These need a real database, so in a project they belong to the `qa-api-dotnet` peer. Not run here: a real broker, its confirmations and its dead letters.

Read 2026-12-26: PostgreSQL's page on `SELECT` (locking clause); the IETF draft on the `Idempotency-Key` header; RabbitMQ's pages on publisher confirms and quorum queues; Confluent's .NET client page; Azure Service Bus' page on dead-letter queues; MassTransit's announcement of version 9.
