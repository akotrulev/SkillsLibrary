---
name: concurrency
description: Use when writing or fixing Go goroutines, channels, locks, context, background jobs or shutdown. Triggers "goroutine leak", "data race", "graceful shutdown". Not for profiling (performance).
disable-model-invocation: true
---

# Go — Concurrency, `context`, Jobs and Shutdown

Owns who starts a goroutine, who waits for it, how it stops, what it shares and in what order a process shuts down. Go's concurrency bugs are rarely type errors: a goroutine nobody waits for, a context that outlived its request, a lock held across I/O. Every rule below closes one. The scratch module behind every example (all of it ran on Go 1.27.5 with `-race -shuffle=on`) is in `references/concurrency-module.md`. Profiling is `performance`, the outbox table `persistence`, test mechanics `unit-testing`.

## Version policy

Read `go.mod`. **Go 1.27 primary, 1.26 supported**; never raise the `go` line. Read 2026-12-17 from the 1.25–1.27 release notes and the package docs: `sync.WaitGroup.Go`, `testing/synctest` (`Test`, `Wait`), the `go vet` `waitgroup` analyzer and `runtime/trace.FlightRecorder` need **1.25**; `synctest.Sleep` and `httptest.NewTestServer` need 1.27. The **`goroutineleak` profile is generally available in 1.27**; on a 1.26 line it needs `GOEXPERIMENT=goroutineleakprofile` at build time (run: `/debug/pprof/goroutineleak` answers `404 Unknown profile` without it). `golang.org/x/sync` v0.25.0 (`errgroup`), read from `proxy.golang.org`. Loop variables are per iteration (1.22), so a closure in a loop captures its own.

## Every goroutine has an owner

An owner waits for the goroutine, can stop it and sees its error. Never a bare `go f()` in a handler: nothing waits, a panic kills the process, and the work is invisible to shutdown.

| Shape | Owner |
|---|---|
| Servers and background loops started in `main` | One `errgroup.WithContext` inside `lifecycle.Service.Run`; it stops them in order (below) |
| Fan-out whose results you need | `errgroup` with `SetLimit(n)`; each goroutine writes `items[i]`, so no mutex |
| Fire-and-wait, no error | `sync.WaitGroup.Go` (1.25). `f` must not panic; the first `Go` happens before `Wait` |
| Work that outlives the request | A type with a `WaitGroup` and a `Run(ctx)` worker that waits for it (`audit.Recorder`, below) |

```go
func Fetch(ctx context.Context, ids []string, limit int, get func(context.Context, string) (Item, error)) ([]Item, error) {
	items := make([]Item, len(ids))
	group, groupCtx := errgroup.WithContext(ctx)
	group.SetLimit(limit)
	for i, id := range ids {
		if groupCtx.Err() != nil {
			break
		}
		group.Go(func() error {
			item, err := get(groupCtx, id)
			if err != nil {
				return fmt.Errorf("get %s: %w", id, err)
			}
			items[i] = item
			return nil
		})
	}
	if err := group.Wait(); err != nil {
		return nil, err
	}
	return items, ctx.Err()
}
```

- **`SetLimit` before the first `Go`; `Go` blocks while the group is full.** After the first failure the next `Go` still starts a call, **with a cancelled context** (run: limit 1, the second of four fails, three calls start, the third gets `context.Canceled`), so every callee honours its `ctx`. The first error wins; `groupCtx` is cancelled on it and again when `Wait` returns, so it is never used after `Wait`.
- **A `recover` at the top of every goroutine you start.** `net/http` recovers a handler's goroutine and nothing else. `guarded` turns a panic into an error that stops the group, with the stack:

```go
func guarded(run func() error) func() error {
	return func() (err error) {
		defer func() {
			if recovered := recover(); recovered != nil {
				err = fmt.Errorf("goroutine panicked: %v\n%s", recovered, debug.Stack())
			}
		}()
		return run()
	}
}
```

## `context`

- **The first parameter, named `ctx`, never stored in a struct** (`context`'s own doc says so). `Service` holds servers and workers; `Run(ctx)` takes the context. A deadline travels with the call; a struct that held one would hand the next call a stale one.
- **`context.WithTimeout` around each outbound call, its `cancel` always called** (`defer cancel()`: `go vet` `lostcancel`: `the cancel function is not used on all paths`). The HTTP client's own `Timeout` is the second line, not the first.
- **Values carry request-scoped ids only** (trace id, request id, tenant), under an unexported key type. Never a dependency, a logger or an option.
- **`context.WithoutCancel` is for work that must outlive the request and has a named owner.** It keeps the values (trace ids) and drops the cancel and the deadline, so the new context needs its own timeout and its own waiter, or the work leaks. `audit.Recorder` is both: `Record` detaches and starts the save on its own `WaitGroup`, and `Run`, a lifecycle worker, waits for it:

```go
func (r *Recorder) Record(ctx context.Context, event Event) {
	detached := context.WithoutCancel(ctx)
	r.pending.Go(func() {
		defer func() {
			if recovered := recover(); recovered != nil {
				r.logger.ErrorContext(detached, "audit save panicked", "panic", fmt.Sprint(recovered), "stack", string(debug.Stack()))
			}
		}()
		saveCtx, cancel := context.WithTimeout(detached, r.timeout)
		defer cancel()
		if err := r.store.Save(saveCtx, event); err != nil {
			r.logger.ErrorContext(saveCtx, "audit save failed", "action", event.Action, "error", err)
		}
	})
}

func (r *Recorder) Run(ctx context.Context) error {
	<-ctx.Done()
	r.pending.Wait()
	return nil
}
```

Tested in a bubble: the save completes after the request context is cancelled; a hung store is cut at exactly the 5 s timeout and logged; a panic is logged. The worker must stop **after the servers**, or a `Record` could race `Wait`.

## Channels

- **The sender closes**, never the receiver; a send on a closed channel panics. **Unbuffered by default**: the sender waits for the receiver, which is backpressure. A buffer is a stated capacity decision: `served := make(chan error, 1)` so the goroutine that reports `Serve`'s result never blocks on a send nobody reads.
- **Every send and receive that can block sits in a `select` with `ctx.Done()`**, or the goroutine outlives its caller. `Stream` has one sender and one consumer in one group, so either failing stops the other:

```go
group.Go(func() error {
	defer close(queue)
	for _, id := range ids {
		select {
		case queue <- id:
		case <-groupCtx.Done():
			return groupCtx.Err()
		}
	}
	return nil
})
```

- **A worker pool is an `errgroup` with a limit** (`Fetch`), never a hand-rolled `WaitGroup`, jobs channel and results channel. Two groups over one channel is a leak: when the consumer's group fails, nobody cancels the sender's (found by running it: `Wait` hung, so `Stream` is one group).

## Shared state

```go
type Registry struct {
	mu   sync.Mutex
	seen map[string]int

	total atomic.Int64
}

func (r *Registry) Snapshot() map[string]int {
	r.mu.Lock()
	defer r.mu.Unlock()
	return maps.Clone(r.seen)
}
```

- **A `sync.Mutex` sits directly above the fields it guards**, is held briefly and **never across I/O or a channel operation**; a getter returns a copy (`maps.Clone`), never the map. Methods take a pointer receiver: a struct holding a lock is never copied (`go vet` `copylocks`: `Copy passes lock by value: … contains sync.Mutex`).
- **Typed `sync/atomic` values** (`atomic.Int64`, `atomic.Pointer[T]`) for a counter or a published pointer; no mixed atomic and plain access to one field.
- **`sync.OnceValue` / `OnceValues` for lazy init** that two goroutines may trigger. `OnceValues(read)` caches the error too: **a failed first read fails every later call** (run), so it suits a read that cannot fail transiently. If `f` panics, every call panics.
- **No package-level mutable state**, and no `init` that starts a goroutine.

## Timers and polling

```go
func NewLoop(name string, interval time.Duration, task func(ctx context.Context) error, lock Locker, logger *slog.Logger) *Loop {
	return &Loop{Name: name, Interval: min(max(interval, MinInterval), MaxInterval), Task: task, Lock: lock, Logger: logger, Jitter: upToATenth}
}

func (l *Loop) Run(ctx context.Context) error {
	first := time.NewTimer(l.Jitter(l.Interval))
	defer first.Stop()
	select {
	case <-ctx.Done():
		return nil
	case <-first.C:
	}
	ticker := time.NewTicker(l.Interval)
	defer ticker.Stop()
	for {
		l.runOnce(ctx)
		select {
		case <-ctx.Done():
			return nil
		case <-ticker.C:
		}
	}
}
```

- **The interval is clamped** (`MinInterval` 1 s, `MaxInterval` 24 h): `time.NewTicker` panics on a duration `<= 0`, and a configured `0` is a busy loop. **The first run waits a random share of the interval** (`upToATenth`) so replicas started together do not poll together; `Jitter` is a field so a test sets zero or asserts the range.
- **A ticker is stopped** (`defer ticker.Stop()`). Since 1.23 an unstopped ticker is no longer a leak, but `Stop` is how a loop says it is done. A ticker **drops ticks** for a slow receiver, so a run longer than the interval skips ticks and never overlaps itself.

## Graceful shutdown, in order

Stop accepting, drain on a **fresh timeout context**, stop the workers, flush telemetry, close the pool. The signal context is already cancelled, so drain on `context.WithoutCancel(ctx)` with a timeout:

```go
select {
case <-ctx.Done():
case <-groupCtx.Done():
}

shutdownCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), s.ShutdownTimeout)
defer cancel()
var shutdownErr error
for _, server := range s.Servers {
	shutdownErr = errors.Join(shutdownErr, server.Shutdown(shutdownCtx))
}
stopWorkers()
groupErr := group.Wait()

flushCtx, cancelFlush := context.WithTimeout(context.WithoutCancel(ctx), flushTimeout)
defer cancelFlush()
flushErr := s.Flush(flushCtx)
s.Close()
return errors.Join(shutdownErr, groupErr, flushErr)
```

- **Workers run on `workersCtx`, cancelled only by `stopWorkers()` after the servers are down**; the errgroup's own context is only the "something failed" signal. Using the group's context for the workers stops them the moment a server fails to listen (run: the worker stopped before the server shut down).
- **`Server.Shutdown` waits for connections to go idle until its context ends**, then returns that context's error. It does not close or wait for hijacked connections (WebSockets): notify those separately (`RegisterOnShutdown`). A shutdown that timed out calls `Server.Close`.
- **Flush gets its own short budget.** A drain that used the whole timeout would hand the flush an expired context and lose the telemetry. `ShutdownTimeout` plus the flush budget must fit inside the orchestrator's `terminationGracePeriodSeconds`.
- A panic in any goroutine is an error (`guarded`); the process exits `0` after `SIGTERM` (run: built `cmd/jobs`, sent `TERM`, exit `0`).

Tested in a bubble: the order (`public shutdown`, `debug shutdown`, `worker stopped`, `telemetry flushed`, `pool closed`); a server that never drains is cut at exactly `ShutdownTimeout` with a live context handed to `Shutdown`; a failed worker, a panicking worker and a failed `Serve` each stop everything and return their error.

## Background jobs

One loop owner (`Loop.Run`, a lifecycle worker). **The failure of one run never ends the loop**: `attempt` recovers a panic into an error, `runOnce` logs it and waits for the next tick, and an error caused by the stopping signal is not logged as a failure. **Once per cluster**: `Locker` hides how.

```go
type Locker interface {
	TryLock(ctx context.Context) (release func() error, held bool, err error)
}
```

| Lock | Use when | Traps (all run on `postgres:18`) |
|---|---|---|
| **`pg_try_advisory_lock(key)`**, session level | The pool talks to Postgres directly | The lock lives on **one connection**: `TryLock` acquires one and keeps it until `release`. If `pg_advisory_unlock` fails, **hijack and close the connection** so the session ends and frees the lock. `pool.Close` blocks while any connection is still acquired: release in the test too |
| A lease row (`UPDATE … SET holder = $1, expires_at = now() + ttl WHERE name = $2 AND (holder = $1 OR expires_at < now())`, one row updated means held) | Behind PgBouncer in transaction pooling, which does not support session-level advisory locks (its features page) | Not run here; the TTL must exceed the run, and the holder renews while running |

**Items are idempotent.** The outbox relay, the worked example (`persistence` creates the table), publishes pending rows oldest first and marks the published prefix, so work done before a failure is not redone. Delivery is **at least once**: a crash between `Publish` and `MarkPublished` repeats the event, so consumers deduplicate on `Event.ID` (test: a failed mark publishes `1,2,1,2`). `Drain` checks `ctx` before every batch and returns the context's error once cancelled. Retries of one item are bounded with backoff (`patterns-apply`).

## Finding the defect

| Tool | Finds | Seen as |
|---|---|---|
| `go test -race` | A data race, with both stacks | `WARNING: DATA RACE … Write at … by goroutine 9 … Previous read at … by goroutine 8` |
| `go vet ./...` | `copylocks`, `waitgroup`, `lostcancel` | `Copy passes lock by value`; `WaitGroup.Add called from inside new goroutine` |
| A goroutine dump | What every goroutine waits on | `kill -QUIT`, or `GET /debug/pprof/goroutine?debug=2` on the internal listener |
| The `goroutineleak` profile (1.27) | Goroutines blocked on a channel, lock or `Cond` nothing reachable can release | `/debug/pprof/goroutineleak?debug=1`; `goroutineleak profile: total 1` with the blocked frame. It misses leaks through globals or the locals of a runnable goroutine |
| `goleak` in `TestMain` | A leaked goroutine in a test | `unit-testing` |

## Testing it

- **A loop, a ticker or a shutdown runs in a `synctest` bubble** (`unit-testing`): the fake clock advances when every goroutine is durably blocked, so `3m30s` of polling runs instantly and `time.Since` is exact. **`synctest.Test` waits for every goroutine in the bubble to exit**, so a loop that ignores its context fails the test as a deadlock: the bubble is the leak check. `t.Run` and `t.Parallel` stay outside it; a mutex and network I/O are not durable blocks.
- **A fake a goroutine writes uses a mutex or an atomic** (`journal`, `fakeLocker`); `start` and `wait` fixtures keep the test body linear.
- **`t.Context()` is cancelled before `t.Cleanup` functions run**: a cleanup that talks to a database uses `context.WithoutCancel(t.Context())` (found: the drop-schema cleanup failed with `context canceled`).
- A job's tests cover each tick, the first-run wait, the clamp (a table), a held lock, a lock error, a failing and a panicking run (a table), a failed release, and a signal-stopped run not logged as a failure.

## Rules

The standards are the be-go rule files `go.md` (goroutine ownership, `context`) and `go-jobs.md`: the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where they and this skill disagree, the rule files win. **A data race is a blocker, and `go test -race -shuffle=on` is the gate**; no race is waved through as benign.

## Generation steps

1. Read `go.mod`, the composition root and one existing worker; match the project's layout over these defaults
2. Name the owner of every goroutine and the signal that stops it before writing it
3. Pass `ctx` first; put a timeout around each outbound call; detach only with a named owner
4. Bound every loop: clamped interval, jitter, lock, recover per run, idempotent items
5. Wire shutdown in order in `main`: servers, workers, flush, pool
6. Test in a bubble; run `go vet ./...` and `go test -race -shuffle=on -count=1 ./...`; report both

Read 2026-12-17: `context`, `sync`, `sync/atomic`, `time`, `net/http` (`Server.Shutdown`, `Close`), `testing/synctest` (Go 1.27.5 docs, `go doc`); `golang.org/x/sync/errgroup` v0.25.0; `runtime/pprof`; the Go 1.25, 1.26 and 1.27 release notes (`go.dev/doc/go1.25`, `go1.26`, `go1.27`); `go.dev/doc/diagnostics`; PgBouncer's features page (`pgbouncer.org/features.html`).
