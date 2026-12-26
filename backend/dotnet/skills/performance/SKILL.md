---
name: performance
description: Use when a .NET service is slow, allocates too much or runs badly in a container (counters, traces, pool sizes, timeouts, GC). Triggers "why is this endpoint slow". Not for query plans (persistence).
disable-model-invocation: true
---

# .NET — Performance

**Measure, find the largest cost, change one thing, measure the same way again.** The exit is a number before and a number after, or the words "not measured" in the report. A change called "faster" without a number is a guess. Every figure below was measured on 2026-12-26 on .NET 10.0.16, under the conditions beside it: use them to see what matters, not as your result.

## Version policy

Read the target framework first. The `System.Runtime` meter exists from .NET 9; before it `dotnet-counters` falls back to event counters with other names. Never raise a framework version as part of a performance fix; report what it would bring.

## The procedure

1. **State the target**: which operation, which percentile, at which load. "`GET /payments`, p95 under 200 ms at 50 requests/s". Nobody gave one: write down today's number, name the target you assume, and report it as an assumption
2. **Measure as it is**, with an input like the real one: the row count, the payload, the number of callers. Note the machine, and whether the first, cold run is in it
3. **Find the largest cost** with the table below. Work on nothing else: the second cost changes once the first is gone
4. **Change one thing.** Two at once, and you cannot say which one helped
5. **Measure again: same command, same machine, same input**
6. **Keep the change only if the number improved by more than its spread.** Otherwise revert it. It has made the code harder to read for nothing
7. **Stop when the target is met**

You can measure one method, a query plan and a local run. You cannot see production: ask for its traces, or report what is not known.

## Where to look, in this order

The first rows cost milliseconds each, the last ones nanoseconds.

| Look at | You see it in | Then |
|---|---|---|
| 1. Queries per request, and their plans | The database spans of one trace; the SQL log | `../database-code/references/query-shapes.md`, `data/_shared/slow-query-fixes`. An answer that repeats: `../caching/SKILL.md`, "Cache at all?" |
| 2. Calls that wait for each other without need | Spans one after another where neither uses the other's result | `Task.WhenAll`, each query on its own context: `query-shapes.md`, "Parallel and background work". Many calls, with a limit: `../concurrency/SKILL.md` |
| 3. Waiting for a connection or a thread | Low CPU while requests are slow | "Threads" and "Connections and timeouts" below |
| 4. Payload | Response size, time in serialization | Fewer columns and a page limit first, then compression |
| 5. Allocation | Rate of `dotnet.gc.heap.total_allocated`, `dotnet.gc.pause.time` | "Code" below |
| 6. CPU | A trace of a busy process | The method at the top of the report |

## Tools

Start with what the service already sends: `http.server.request.duration` for the percentile, one slow trace for the reason (`opentelemetry-dotnet`).

| Question | Tool |
|---|---|
| Is it waiting or computing? | `dotnet-counters monitor -p <pid> --counters System.Runtime` |
| Are database connections used up? | The same with `Npgsql` (names from version 10): `db.client.connection.count` by `state`, against `db.client.connection.max` |
| Which method takes the time? | `dotnet-trace collect -p <pid> --duration 00:00:00:30`, then `dotnet-trace report <file> topN -n 10` |
| Which code blocks a thread? | `dotnet-stack report -p <pid>`: the same stack on many pool threads, with `GetResult` or `Wait` in it |
| What fills the memory? | `dotnet-gcdump collect -p <pid>`, then `dotnet-gcdump report <file>` |
| Is this method faster than that one? | BenchmarkDotNet |

- `dnx dotnet-counters …` runs a tool without installing it (.NET 10 SDK). `-- dotnet App.dll` at the end starts the program and measures from its first second
- **`dotnet-trace` counts time, not CPU**: a thread that waits is in the report too. For CPU alone, on Linux 6.4 or later, there is `dotnet-trace collect-linux`
- **`dotnet-gcdump` stops the process for a full collection.** Not on a busy instance with a large heap
- In a container the tool needs the same user, the same process namespace and the same `/tmp`: a sidecar that shares both. `DOTNET_EnableDiagnostics=0` switches all of them off
- A benchmark project, its CI gate and every load test belong to `qa-dotnet` (`qa/dotnet/skills/benchmarks`, `load-testing`). To compare two versions of one method, a throwaway project outside the solution is enough

## Worked example: 1,000 payments as JSON lines

**Target:** the partner's feed takes too much CPU and memory; halve both. **Before:**

```csharp bad
foreach (var payment in payments)
{
    await JsonSerializer.SerializeAsync(output, payment, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
    await output.WriteAsync(NewLine, ct);
}
```

**The largest cost**, from `dotnet-trace collect --duration 00:00:00:08 -- dotnet lab.dll …` and `dotnet-trace report before.nettrace topN -n 5`:

```
1. Monitor.Enter_Slowpath(class System.Object)     74.45%   74.45%
2. GC.RunFinalizers()                              11.56%   11.49%
```

Not the JSON: a lock. In the call stacks the constructor of `JsonSerializerOptions` adds each new object to a shared table, and the finalizer thread is busy beside it. Reading the code would not have shown that.

**One change at a time**, each measured with `dotnet run -c Release -- --filter '*FeedBenchmarks*'` (BenchmarkDotNet 0.15.8 with `[MemoryDiagnoser]`, Apple M1 Pro, 10 cores, other builds running, output to `Stream.Null`, warm):

| Version | Time for 1,000 | Allocated |
|---|---|---|
| New options for each payment | 554 µs ± 10 | 397 KB |
| One `static readonly` options object | 191 µs ± 8 | 188 KB |
| Source-generated context | **135 µs ± 3** | **55 KB** |

**After**, 4 times faster with a seventh of the memory:

```csharp
foreach (var payment in payments)
{
    await JsonSerializer.SerializeAsync(output, payment, FeedJson.Default.PaymentItem, ct);
    await output.WriteAsync(NewLine, ct);
    logger.PaymentWritten(payment.Id);
}
```

The target was met, so it stops here. `CA1869` keeps the first version from coming back. And the scale: half a millisecond is less than one database round trip, so this matters for a feed that runs all day, not for an endpoint called once a minute.

**When the spread is as large as the difference, there is no result.** `Dictionary` against `FrozenDictionary`, 152 currency codes, two runs on a busy machine: 6.5 ns against 4.8, then 4.8 against 5.5 (medians). Each won once. Measure on an idle machine or leave the code alone. Allocated bytes hardly move with the load, so compare them first.

## Threads: never block one

500 calls of 100 ms each, on 10 cores:

| Code | Total | Threads at the peak |
|---|---|---|
| `Task.Delay(100).Wait()` | 5,488 ms | 80 |
| `await Task.Delay(100)` | 108 ms | 10 |

The pool starts with one thread for each core and adds more slowly. **The signs: `dotnet.thread_pool.thread.count` climbs steadily, `dotnet.thread_pool.queue.length` is above zero, CPU is low.** In another run of the first version, 361 items were still queued while 42 threads waited.

- Make the whole path async. A larger `SetMinThreads` hides the fault until the next peak
- `VSTHRD002` finds `.Result` and `.Wait()`; `CA1849` finds a synchronous call that has an async twin, such as `SaveChanges()`. **Neither finds `ToList()`, `First()` or a `foreach` over an EF query**: they run the query synchronously, and only a reader sees it
- CPU work of tens of milliseconds holds a thread as well: move it to a background worker

## Connections and timeouts

**The pool size is a share of the server's limit, not a constant.** Every replica has its own pool, and a process with two different connection strings has two.

```
max_connections                                   100
- reserved for superusers                           3
- migrations, jobs, monitoring, an admin           17
= for the service                                  80
/ replicas during a rollout: 4 + 1 extra            5
= Maximum Pool Size                                16
```

- **The default is 100 for each replica** (Npgsql and SqlClient). With PostgreSQL's default limit an ordinary role got 97 connections in total, then `53300: remaining connection slots are reserved`. One replica at full load can take them all
- Other services on the same server come out of the same 80. More replicas mean a smaller pool each; when the share gets too small, use a pooler such as PgBouncer (`data/postgresql`)
- **How many are needed:** requests per second × seconds each holds a connection. 200 requests/s × 0.02 s = 4. A pool that is empty at that load is a connection held too long, by a slow query or an HTTP call inside a transaction, not a pool too small
- Set it in the connection string of the environment, because the number of replicas is a fact of the deployment:

```
Host=db;Database=orders;Username=orders_app;Maximum Pool Size=16;Timeout=3;Command Timeout=5
```

**Every wait ends before the wait around it.** From the inside out:

| Wait | Default | Rule |
|---|---|---|
| For a free or new connection (`Timeout`; SqlClient `Connect Timeout`) | 15 s | A few seconds: an empty pool should fail fast |
| One command (`Command Timeout`) | 30 s | Shorter than the request. A report or a migration gets its own |
| One outgoing HTTP call (`HttpClient.Timeout`) | 100 s | Set for each client, from that service's own promise |
| The whole request | none | ASP.NET Core has no limit until `AddRequestTimeouts` sets one, and it only cancels `RequestAborted`: code that ignores the token runs on |

**Retries multiply.** EF's `EnableRetryOnFailure` repeats a command that timed out: with `Command Timeout=2` a slow query failed after 2.4 s, and with 3 retries after 12.4 s. Count (retries + 1) × timeout plus the pauses, and keep that below the request's limit. For HTTP calls: `../concurrency/SKILL.md`, "Outbound calls".

Redis has its own timeouts, with a measurement: `../caching/SKILL.md`, "Registration".

## Payload and compression

Return fewer columns and a page before you compress. A page of payments as JSON, at the fastest level:

| Payments | JSON | Brotli | gzip |
|---|---|---|---|
| 1 | 122 bytes | 126 | 135 |
| 20 | 2,415 | 711 | 1,081 |
| 100 | 12,086 | 3,214 | 4,960 |

- **Compress in one place.** The proxy or CDN does it where it can; `UseResponseCompression()` is for a service that faces its clients directly. It stands before the middleware that writes the response
- **It is off for HTTPS by default, for a reason (CRIME, BREACH):** a response that holds a secret and also repeats text from the request leaks the secret through its size. Set `EnableForHttps` only where no response does both

## The runtime in a container

The ASP.NET Core image under Docker limits, a project on `Microsoft.NET.Sdk.Web`:

| Limit | Collector | Processors seen | Heap limit |
|---|---|---|---|
| 0.5 CPU, 512 MB | workstation | 1 | 384 MB |
| 1.5 CPU, 512 MB | server | 2 | 384 MB |
| 2 CPU, 2 GB | server | 2 | 1,536 MB |
| no CPU limit, 1 GB | server | **10, the whole host** | 768 MB |

- **Set both limits.** Without a memory limit the heap may grow to the size of the host
- The heap gets 75% of the limit. The rest is for stacks, native buffers and the runtime: a container that is killed for memory while its heap is small has its problem there
- From .NET 9 server GC adapts its number of heaps to the load, so the old advice to switch it off in small containers needs a measurement first. The switch is `<ServerGarbageCollection>false</ServerGarbageCollection>`
- **GC environment variables are hexadecimal.** `DOTNET_GCHeapHardLimitPercent=50` means 80%: the limit became 409 MB of 512, and `0x32` gave the 256 meant. In `runtimeconfig.json` the number is decimal

## Code

These three cost no readability, so use them from the start:

**Generated JSON** for the types of an API or a feed:

```csharp
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PaymentItem))]
[JsonSerializable(typeof(IReadOnlyList<PaymentItem>))]
public sealed partial class FeedJson : JsonSerializerContext;
```

```csharp
services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, FeedJson.Default));
```

That serves minimal APIs; controllers take the same line in `AddControllers().AddJsonOptions(…)` on `JsonSerializerOptions`. A type nobody listed still goes through reflection. Without a context, share one `static readonly` options object.

**A generated log method** for a line written for each row or message:

```csharp
[LoggerMessage(Level = LogLevel.Debug, Message = "Payment {PaymentId} written to the feed")]
public static partial void PaymentWritten(this ILogger logger, Guid paymentId);
```

It boxes nothing and checks the level first. An ordinary `logger.LogInformation` once in a request stays as it is.

**One query, one enumeration:** `AnyAsync`, not `CountAsync() > 0`; and a sequence that is read twice becomes a list first. `CA1851` sees that for an `IEnumerable<T>`, not for an `IQueryable<T>`, where the second read is a second query.

**The following need a measurement first.** Until then the readable version wins:

- **`FrozenDictionary`** for a table built once at start and read all the time. Building it is slow, and here the gain was too small to measure. It also cannot be changed, which may be reason enough
- **`Span<T>`** in a parser that runs for every row of a large file. This took 17 ns and 56 bytes against 37 ns and 136 bytes with `Split`; for 1,000 rows nobody will notice:

```csharp
public static StatementLine Parse(ReadOnlySpan<char> line)
{
    var separator = line.IndexOf(';');
    if (separator < 0) throw new FormatException("A statement line has the form reference;amount");

    var amount = long.Parse(line[(separator + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    return new StatementLine(line[..separator].ToString(), amount);
}
```

- **`ArrayPool<T>`** for large buffers rented many times a second. Return it in `finally`, never use it afterwards, and remember that it is longer than you asked and holds old data
- **`AddDbContextPool`**, compiled queries, `ValueTask`: the same rule

## Rules

The standards are the be-dotnet rule files `dotnet.md` and `dotnet-lint.md`: the project's copy in `.claude/rules/be-dotnet/`, or the plugin's in `backend/dotnet/skills/rules/` when the project has none (`/be-dotnet:rules` installs them). Where they and this skill disagree, the rule files win.

## Generation steps

1. Write down the target, or the assumed one
2. Measure, and note command, machine, input, warm or cold
3. Name the largest cost and the output that shows it
4. Change that one thing, run its tests, measure again
5. Keep or revert. Repeat from 3 until the target is met
6. Report: `<operation>, <input>, <machine>: <before> → <after>`, the command, and what was not measured

Read 2026-12-26: Microsoft's pages on `dotnet-counters`, `dotnet-trace`, `dotnet-gcdump`, thread-pool starvation, diagnostics in containers, GC settings, response compression, request timeouts, JSON source generation and high-performance logging; Npgsql's and SqlClient's connection-string parameters; PostgreSQL's connection settings.
