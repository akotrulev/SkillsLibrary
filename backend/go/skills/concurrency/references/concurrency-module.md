# Concurrency module — the files behind `concurrency`

Module `example.com/jobs` (Go 1.27.5, `golang:1.27`), with `golang.org/x/sync` v0.25.0, pgx v5.13.0 and testify v1.12.1. Every file ran on 2026-12-17. The gate is `go vet ./... && go test -race -shuffle=on -count=1 ./...`; the files marked integration run with `-tags integration` and `DATABASE_URL` pointing at `postgres:18` (18.7). `internal/pprofserver` and `internal/outbox/render*.go` are in `performance-module.md`. `loop_test.go` moves the bubble's clock with `synctest.Sleep`, which needs a `go 1.27` line; on `go 1.26` each is `time.Sleep` then `synctest.Wait()` under `//nolint:forbidigo` (`go-tests.md`).

Contents:

- go.mod
- internal/lifecycle/lifecycle.go
- internal/lifecycle/lifecycle_test.go
- internal/job/loop.go
- internal/job/loop_test.go
- internal/outbox/relay.go
- internal/outbox/relay_test.go
- internal/outbox/postgres.go
- internal/outbox/postgres_integration_test.go
- internal/pglock/pglock.go
- internal/pglock/pglock_integration_test.go
- internal/pgfixture/pgfixture.go
- internal/fanout/fanout.go
- internal/fanout/fanout_test.go
- internal/audit/recorder.go
- internal/audit/recorder_test.go
- internal/stats/stats.go
- internal/stats/stats_test.go
- cmd/jobs/main.go

## go.mod

```
module example.com/jobs

go 1.27

require (
	github.com/jackc/pgx/v5 v5.13.0
	github.com/stretchr/testify v1.12.1
	golang.org/x/sync v0.25.0
)

require (
	github.com/jackc/pgpassfile v1.0.0 // indirect
	github.com/jackc/pgservicefile v0.0.0-20240606120523-5a60cdf6a761 // indirect
	github.com/jackc/puddle/v2 v2.2.3 // indirect
	go.yaml.in/yaml/v3 v3.0.5 // indirect
	golang.org/x/text v0.41.0 // indirect
)
```

## internal/lifecycle/lifecycle.go

```go
package lifecycle

import (
	"context"
	"errors"
	"fmt"
	"net"
	"net/http"
	"runtime/debug"
	"time"

	"golang.org/x/sync/errgroup"
)

const flushTimeout = 5 * time.Second

type Server interface {
	Serve() error
	Shutdown(ctx context.Context) error
}

type Worker interface {
	Run(ctx context.Context) error
}

type HTTP struct {
	Server   *http.Server
	Listener net.Listener
}

func (h HTTP) Serve() error {
	return h.Server.Serve(h.Listener)
}

func (h HTTP) Shutdown(ctx context.Context) error {
	return h.Server.Shutdown(ctx)
}

// Service owns every long-lived goroutine of the process. Servers are listed in the order they stop;
// ShutdownTimeout plus the flush budget must fit inside the orchestrator's termination grace period.
type Service struct {
	Servers         []Server
	Workers         []Worker
	Flush           func(ctx context.Context) error
	Close           func()
	ShutdownTimeout time.Duration
}

// Run blocks until ctx is cancelled or a server or worker fails, then stops in order: servers drain,
// workers stop, telemetry flushes, the pool closes. Workers are cancelled only after the servers are down,
// so a worker that owns work started by requests never sees one begin after it has stopped.
func (s Service) Run(ctx context.Context) error {
	workersCtx, stopWorkers := context.WithCancel(context.WithoutCancel(ctx))
	defer stopWorkers()
	group, groupCtx := errgroup.WithContext(context.WithoutCancel(ctx))
	for _, server := range s.Servers {
		group.Go(guarded(func() error { return ignoreClosed(server.Serve()) }))
	}
	for _, worker := range s.Workers {
		group.Go(guarded(func() error { return worker.Run(workersCtx) }))
	}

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
}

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

func ignoreClosed(err error) error {
	if errors.Is(err, http.ErrServerClosed) {
		return nil
	}
	return err
}
```

## internal/lifecycle/lifecycle_test.go

```go
package lifecycle_test

import (
	"context"
	"errors"
	"net/http"
	"sync"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/lifecycle"
)

var (
	errListen = errors.New("listen failed")
	errBoom   = errors.New("boom")
)

type journal struct {
	mu      sync.Mutex
	entries []string
}

func (j *journal) add(entry string) {
	j.mu.Lock()
	defer j.mu.Unlock()
	j.entries = append(j.entries, entry)
}

func (j *journal) all() []string {
	j.mu.Lock()
	defer j.mu.Unlock()
	return append([]string(nil), j.entries...)
}

type fakeServer struct {
	name           string
	journal        *journal
	stopped        chan struct{}
	serveErr       error
	drainsSlowly   bool
	sawLiveContext bool
}

func newServer(name string, journal *journal) *fakeServer {
	return &fakeServer{name: name, journal: journal, stopped: make(chan struct{})}
}

func (f *fakeServer) Serve() error {
	if f.serveErr != nil {
		return f.serveErr
	}
	<-f.stopped
	return http.ErrServerClosed
}

func (f *fakeServer) Shutdown(ctx context.Context) error {
	f.journal.add(f.name + " shutdown")
	f.sawLiveContext = ctx.Err() == nil
	close(f.stopped)
	if f.drainsSlowly {
		<-ctx.Done()
		return ctx.Err()
	}
	return nil
}

type fakeWorker struct {
	journal *journal
	fail    func() error
}

func (f fakeWorker) Run(ctx context.Context) error {
	if f.fail != nil {
		return f.fail()
	}
	<-ctx.Done()
	f.journal.add("worker stopped")
	return nil
}

type running struct {
	group sync.WaitGroup
	err   error
}

func start(ctx context.Context, service lifecycle.Service) *running {
	r := &running{}
	r.group.Go(func() { r.err = service.Run(ctx) })
	return r
}

func (r *running) wait() error {
	r.group.Wait()
	return r.err
}

func serviceOf(journal *journal, servers []lifecycle.Server, workers ...lifecycle.Worker) lifecycle.Service {
	return lifecycle.Service{
		Servers: servers,
		Workers: workers,
		Flush: func(context.Context) error {
			journal.add("telemetry flushed")
			return nil
		},
		Close:           func() { journal.add("pool closed") },
		ShutdownTimeout: 20 * time.Second,
	}
}

func TestService_Run_StopsInOrderWhenTheSignalArrives(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		journal := &journal{}
		public, debug := newServer("public", journal), newServer("debug", journal)
		ctx, signal := context.WithCancel(t.Context())
		run := start(ctx, serviceOf(journal, []lifecycle.Server{public, debug}, fakeWorker{journal: journal}))
		synctest.Wait()

		signal()
		err := run.wait()

		require.NoError(t, err)
		assert.Equal(t,
			[]string{"public shutdown", "debug shutdown", "worker stopped", "telemetry flushed", "pool closed"},
			journal.all())
	})
}

func TestService_Run_DrainsOnAFreshContextBoundedByTheTimeout(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		journal := &journal{}
		public := newServer("public", journal)
		public.drainsSlowly = true
		ctx, signal := context.WithCancel(t.Context())
		run := start(ctx, serviceOf(journal, []lifecycle.Server{public}, fakeWorker{journal: journal}))
		synctest.Wait()
		signal()
		stoppedAt := time.Now()

		err := run.wait()

		require.ErrorIs(t, err, context.DeadlineExceeded)
		assert.True(t, public.sawLiveContext)
		assert.Equal(t, 20*time.Second, time.Since(stoppedAt))
		assert.Equal(t, []string{"public shutdown", "worker stopped", "telemetry flushed", "pool closed"}, journal.all())
	})
}

func TestService_Run_StopsEverythingWhenAWorkerFails(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		journal := &journal{}
		public := newServer("public", journal)
		failing := fakeWorker{journal: journal, fail: func() error { return errBoom }}

		err := start(t.Context(), serviceOf(journal, []lifecycle.Server{public}, failing, fakeWorker{journal: journal})).wait()

		require.ErrorIs(t, err, errBoom)
		assert.Equal(t, []string{"public shutdown", "worker stopped", "telemetry flushed", "pool closed"}, journal.all())
	})
}

func TestService_Run_TurnsAWorkerPanicIntoAnError(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		journal := &journal{}
		panicking := fakeWorker{journal: journal, fail: func() error { panic("bad state") }}

		err := start(t.Context(), serviceOf(journal, []lifecycle.Server{newServer("public", journal)}, panicking)).wait()

		require.ErrorContains(t, err, "goroutine panicked: bad state")
		assert.Contains(t, journal.all(), "pool closed")
	})
}

func TestService_Run_StopsTheWorkersWhenAServerFailsToServe(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		journal := &journal{}
		public := newServer("public", journal)
		public.serveErr = errListen

		err := start(t.Context(), serviceOf(journal, []lifecycle.Server{public}, fakeWorker{journal: journal})).wait()

		require.ErrorIs(t, err, errListen)
		assert.Equal(t, []string{"public shutdown", "worker stopped", "telemetry flushed", "pool closed"}, journal.all())
	})
}
```

## internal/job/loop.go

```go
package job

import (
	"context"
	"fmt"
	"log/slog"
	"math/rand/v2"
	"runtime/debug"
	"time"
)

const (
	MinInterval = time.Second
	MaxInterval = 24 * time.Hour
)

// Locker lets one instance in the cluster run a job at a time. release must be called once, after the run.
type Locker interface {
	TryLock(ctx context.Context) (release func() error, held bool, err error)
}

// Loop runs Task every Interval. Interval is clamped by NewLoop; Jitter returns the wait before the first run.
type Loop struct {
	Name     string
	Interval time.Duration
	Task     func(ctx context.Context) error
	Lock     Locker
	Logger   *slog.Logger
	Jitter   func(interval time.Duration) time.Duration
}

func NewLoop(name string, interval time.Duration, task func(ctx context.Context) error, lock Locker, logger *slog.Logger) *Loop {
	return &Loop{
		Name:     name,
		Interval: min(max(interval, MinInterval), MaxInterval),
		Task:     task,
		Lock:     lock,
		Logger:   logger,
		Jitter:   upToATenth,
	}
}

func upToATenth(interval time.Duration) time.Duration {
	return rand.N(interval / 10) //nolint:gosec // G404: a jitter spreads replicas apart and guards no secret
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

func (l *Loop) runOnce(ctx context.Context) {
	release, held, err := l.Lock.TryLock(ctx)
	if err != nil {
		l.Logger.ErrorContext(ctx, "job lock failed", "job", l.Name, "error", err)
		return
	}
	if !held {
		l.Logger.DebugContext(ctx, "job held by another instance", "job", l.Name)
		return
	}
	if err := l.attempt(ctx); err != nil && ctx.Err() == nil {
		l.Logger.ErrorContext(ctx, "job run failed", "job", l.Name, "error", err)
	}
	if err := release(); err != nil {
		l.Logger.ErrorContext(ctx, "job lock release failed", "job", l.Name, "error", err)
	}
}

func (l *Loop) attempt(ctx context.Context) (err error) {
	defer func() {
		if recovered := recover(); recovered != nil {
			err = fmt.Errorf("job panicked: %v\n%s", recovered, debug.Stack())
		}
	}()
	return l.Task(ctx)
}
```

## internal/job/loop_test.go

```go
package job_test

import (
	"bytes"
	"context"
	"errors"
	"log/slog"
	"sync"
	"sync/atomic"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/job"
)

var errBoom = errors.New("boom")

type lockedBuffer struct {
	mu     sync.Mutex
	buffer bytes.Buffer
}

func (b *lockedBuffer) Write(p []byte) (int, error) {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buffer.Write(p)
}

func (b *lockedBuffer) String() string {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buffer.String()
}

type fakeLocker struct {
	held      bool
	lockErr   error
	attempts  atomic.Int64
	releases  atomic.Int64
	releaseOK error
}

func (f *fakeLocker) TryLock(context.Context) (func() error, bool, error) {
	f.attempts.Add(1)
	return func() error {
		f.releases.Add(1)
		return f.releaseOK
	}, f.held, f.lockErr
}

type scriptedTask struct {
	first func() error
	runs  atomic.Int64
}

func (s *scriptedTask) Run(context.Context) error {
	if s.runs.Add(1) == 1 && s.first != nil {
		return s.first()
	}
	return nil
}

type looping struct {
	group sync.WaitGroup
	err   error
	stop  context.CancelFunc
}

func startLoop(t *testing.T, loop *job.Loop) *looping {
	t.Helper()
	ctx, stop := context.WithCancel(t.Context())
	l := &looping{stop: stop}
	l.group.Go(func() { l.err = loop.Run(ctx) })
	return l
}

func (l *looping) stopAndWait() error {
	l.stop()
	l.group.Wait()
	return l.err
}

func newLoop(task func(context.Context) error, lock job.Locker, log *lockedBuffer) *job.Loop {
	loop := job.NewLoop("relay", time.Minute, task, lock, slog.New(slog.NewJSONHandler(log, &slog.HandlerOptions{Level: slog.LevelDebug})))
	loop.Jitter = func(time.Duration) time.Duration { return 0 }
	return loop
}

func TestNewLoop_ClampsTheInterval(t *testing.T) {
	cases := []struct {
		name string
		in   time.Duration
		want time.Duration
	}{
		{"zero", 0, job.MinInterval},
		{"negative", -5 * time.Minute, job.MinInterval},
		{"below the minimum", 500 * time.Millisecond, job.MinInterval},
		{"inside the range", 5 * time.Minute, 5 * time.Minute},
		{"above the maximum", 48 * time.Hour, job.MaxInterval},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			loop := job.NewLoop("relay", c.in, nil, nil, nil)

			assert.Equal(t, c.want, loop.Interval)
		})
	}
}

func TestLoop_Run_RunsOnEveryTickAfterTheFirstWait(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		task, lock := &scriptedTask{}, &fakeLocker{held: true}
		running := startLoop(t, newLoop(task.Run, lock, &lockedBuffer{}))

		synctest.Sleep(3*time.Minute + 30*time.Second)
		err := running.stopAndWait()

		require.NoError(t, err)
		assert.EqualValues(t, 4, task.runs.Load())
		assert.EqualValues(t, 4, lock.releases.Load())
	})
}

func TestLoop_Run_WaitsTheJitterBeforeTheFirstRun(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		task := &scriptedTask{}
		loop := newLoop(task.Run, &fakeLocker{held: true}, &lockedBuffer{})
		loop.Jitter = func(time.Duration) time.Duration { return 7 * time.Second }
		running := startLoop(t, loop)

		synctest.Sleep(6 * time.Second)
		runsBefore := task.runs.Load()
		synctest.Sleep(2 * time.Second)
		runsAfter := task.runs.Load()
		stopped := running.stopAndWait()

		require.NoError(t, stopped)
		assert.EqualValues(t, 0, runsBefore)
		assert.EqualValues(t, 1, runsAfter)
	})
}

func TestLoop_Run_TheDefaultJitterStaysWithinATenthOfTheInterval(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start := time.Now()
		var firstRunAfter time.Duration
		loop := job.NewLoop("relay", time.Minute, func(context.Context) error {
			firstRunAfter = time.Since(start)
			return nil
		}, &fakeLocker{held: true}, slog.New(slog.DiscardHandler))
		running := startLoop(t, loop)

		synctest.Sleep(time.Minute)
		stopped := running.stopAndWait()

		require.NoError(t, stopped)
		assert.Less(t, firstRunAfter, 6*time.Second)
	})
}

func TestLoop_Run_SkipsTheRunWhenAnotherInstanceHoldsTheLock(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		task, lock := &scriptedTask{}, &fakeLocker{held: false}
		running := startLoop(t, newLoop(task.Run, lock, &lockedBuffer{}))

		synctest.Sleep(2*time.Minute + time.Second)
		stopped := running.stopAndWait()

		require.NoError(t, stopped)
		assert.EqualValues(t, 0, task.runs.Load())
		assert.EqualValues(t, 3, lock.attempts.Load())
	})
}

func TestLoop_Run_LogsAndKeepsLoopingWhenTheLockFails(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		task, lock, log := &scriptedTask{}, &fakeLocker{lockErr: errBoom}, &lockedBuffer{}
		running := startLoop(t, newLoop(task.Run, lock, log))

		synctest.Sleep(time.Minute + time.Second)
		stopped := running.stopAndWait()

		require.NoError(t, stopped)
		assert.EqualValues(t, 0, task.runs.Load())
		assert.EqualValues(t, 2, lock.attempts.Load())
		assert.Contains(t, log.String(), "job lock failed")
	})
}

func TestLoop_Run_ALostRunNeverEndsTheLoop(t *testing.T) {
	cases := []struct {
		name string
		fail func() error
		logs string
	}{
		{"an error", func() error { return errBoom }, `"error":"boom"`},
		{"a panic", func() error { panic("bad state") }, "job panicked: bad state"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			synctest.Test(t, func(t *testing.T) {
				task, lock, log := &scriptedTask{first: c.fail}, &fakeLocker{held: true}, &lockedBuffer{}
				running := startLoop(t, newLoop(task.Run, lock, log))

				synctest.Sleep(time.Minute + time.Second)
				stopped := running.stopAndWait()

				require.NoError(t, stopped)
				assert.EqualValues(t, 2, task.runs.Load())
				assert.EqualValues(t, 2, lock.releases.Load())
				assert.Contains(t, log.String(), c.logs)
			})
		})
	}
}

func TestLoop_Run_LogsAFailedRelease(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		lock, log := &fakeLocker{held: true, releaseOK: errBoom}, &lockedBuffer{}
		running := startLoop(t, newLoop((&scriptedTask{}).Run, lock, log))

		synctest.Wait()
		stopped := running.stopAndWait()

		require.NoError(t, stopped)
		assert.Contains(t, log.String(), "job lock release failed")
	})
}

func TestLoop_Run_ARunStoppedByTheSignalIsNotLoggedAsAFailure(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		log := &lockedBuffer{}
		started := make(chan struct{})
		task := func(ctx context.Context) error {
			close(started)
			<-ctx.Done()
			return ctx.Err()
		}
		running := startLoop(t, newLoop(task, &fakeLocker{held: true}, log))
		<-started

		err := running.stopAndWait()

		require.NoError(t, err)
		assert.NotContains(t, log.String(), "job run failed")
	})
}
```

## internal/outbox/relay.go

```go
package outbox

import (
	"context"
	"errors"
	"fmt"
	"time"
)

type Event struct {
	ID      int64
	Topic   string
	Payload []byte
}

type Store interface {
	Pending(ctx context.Context, limit int) ([]Event, error)
	MarkPublished(ctx context.Context, ids []int64, at time.Time) error
}

type Publisher interface {
	Publish(ctx context.Context, event Event) error
}

type Relay struct {
	store     Store
	publisher Publisher
	batchSize int
}

func NewRelay(store Store, publisher Publisher, batchSize int) *Relay {
	return &Relay{store: store, publisher: publisher, batchSize: batchSize}
}

// Drain publishes every pending event, oldest first, and marks each published. Delivery is at least once:
// a crash between Publish and MarkPublished repeats the event, so consumers deduplicate on Event.ID.
func (r *Relay) Drain(ctx context.Context, now time.Time) error {
	for {
		if err := ctx.Err(); err != nil {
			return err
		}
		events, err := r.store.Pending(ctx, r.batchSize)
		if err != nil {
			return fmt.Errorf("read pending outbox events: %w", err)
		}
		published, publishErr := r.publishAll(ctx, events)
		if err := r.store.MarkPublished(ctx, published, now); err != nil {
			return errors.Join(publishErr, fmt.Errorf("mark %d outbox events published: %w", len(published), err))
		}
		if len(events) < r.batchSize || publishErr != nil {
			return publishErr
		}
	}
}

func (r *Relay) publishAll(ctx context.Context, events []Event) ([]int64, error) {
	published := make([]int64, 0, len(events))
	for _, event := range events {
		if err := r.publisher.Publish(ctx, event); err != nil {
			return published, fmt.Errorf("publish outbox event %d: %w", event.ID, err)
		}
		published = append(published, event.ID)
	}
	return published, nil
}
```

## internal/outbox/relay_test.go

```go
package outbox_test

import (
	"context"
	"errors"
	"sync"
	"testing"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/outbox"
)

var (
	errBroker = errors.New("broker down")
	errStore  = errors.New("store down")
	noon      = time.Date(2026, 12, 17, 12, 0, 0, 0, time.UTC)
)

type fakeStore struct {
	mu        sync.Mutex
	events    []outbox.Event
	published map[int64]time.Time
	markErr   error
	reads     int
}

func newStore(count int) *fakeStore {
	store := &fakeStore{published: map[int64]time.Time{}}
	for id := range count {
		store.events = append(store.events, outbox.Event{ID: int64(id + 1), Topic: "orders.placed", Payload: []byte(`{}`)})
	}
	return store
}

func (f *fakeStore) Pending(_ context.Context, limit int) ([]outbox.Event, error) {
	f.mu.Lock()
	defer f.mu.Unlock()
	f.reads++
	var pending []outbox.Event
	for _, event := range f.events {
		if _, done := f.published[event.ID]; !done && len(pending) < limit {
			pending = append(pending, event)
		}
	}
	return pending, nil
}

func (f *fakeStore) MarkPublished(_ context.Context, ids []int64, at time.Time) error {
	f.mu.Lock()
	defer f.mu.Unlock()
	if f.markErr != nil {
		return f.markErr
	}
	for _, id := range ids {
		f.published[id] = at
	}
	return nil
}

func (f *fakeStore) publishedIDs() []int64 {
	f.mu.Lock()
	defer f.mu.Unlock()
	var ids []int64
	for _, event := range f.events {
		if _, done := f.published[event.ID]; done {
			ids = append(ids, event.ID)
		}
	}
	return ids
}

type fakePublisher struct {
	failOn int64
	seen   []int64
}

func (f *fakePublisher) Publish(_ context.Context, event outbox.Event) error {
	f.seen = append(f.seen, event.ID)
	if event.ID == f.failOn {
		return errBroker
	}
	return nil
}

func TestRelay_Drain_PublishesEveryPendingEventOldestFirstAndMarksThemPublished(t *testing.T) {
	store, publisher := newStore(5), &fakePublisher{}

	err := outbox.NewRelay(store, publisher, 2).Drain(t.Context(), noon)

	require.NoError(t, err)
	assert.Equal(t, []int64{1, 2, 3, 4, 5}, publisher.seen)
	assert.Equal(t, []int64{1, 2, 3, 4, 5}, store.publishedIDs())
	assert.Equal(t, noon, store.published[3])
}

func TestRelay_Drain_ReadsOnceMoreWhenTheLastBatchIsFull(t *testing.T) {
	store := newStore(4)

	err := outbox.NewRelay(store, &fakePublisher{}, 2).Drain(t.Context(), noon)

	require.NoError(t, err)
	assert.Equal(t, 3, store.reads)
}

func TestRelay_Drain_MarksWhatWasPublishedBeforeAFailureAndLeavesTheRest(t *testing.T) {
	store, publisher := newStore(4), &fakePublisher{failOn: 3}

	err := outbox.NewRelay(store, publisher, 10).Drain(t.Context(), noon)

	require.ErrorIs(t, err, errBroker)
	require.ErrorContains(t, err, "publish outbox event 3")
	assert.Equal(t, []int64{1, 2}, store.publishedIDs())
}

func TestRelay_Drain_RepeatsAnEventWhenMarkingFailsSoConsumersMustDeduplicate(t *testing.T) {
	store, publisher := newStore(2), &fakePublisher{}
	relay := outbox.NewRelay(store, publisher, 10)
	store.markErr = errStore

	failed := relay.Drain(t.Context(), noon)
	store.markErr = nil
	recovered := relay.Drain(t.Context(), noon)

	require.ErrorIs(t, failed, errStore)
	require.NoError(t, recovered)
	assert.Equal(t, []int64{1, 2, 1, 2}, publisher.seen)
}

func TestRelay_Drain_ReturnsTheContextErrorWithoutPublishingOnceCancelled(t *testing.T) {
	store, publisher := newStore(2), &fakePublisher{}
	ctx, cancel := context.WithCancel(t.Context())
	cancel()

	err := outbox.NewRelay(store, publisher, 10).Drain(ctx, noon)

	require.ErrorIs(t, err, context.Canceled)
	assert.Empty(t, publisher.seen)
}
```

## internal/outbox/postgres.go

```go
package outbox

import (
	"context"
	"fmt"
	"time"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

type PostgresStore struct {
	pool *pgxpool.Pool
}

func NewPostgresStore(pool *pgxpool.Pool) *PostgresStore {
	return &PostgresStore{pool: pool}
}

func (s *PostgresStore) Pending(ctx context.Context, limit int) ([]Event, error) {
	rows, err := s.pool.Query(ctx, `SELECT id, topic, payload FROM outbox WHERE published_at IS NULL ORDER BY id LIMIT $1`, limit)
	if err != nil {
		return nil, fmt.Errorf("query pending outbox: %w", err)
	}
	events, err := pgx.CollectRows(rows, pgx.RowToStructByName[Event])
	if err != nil {
		return nil, fmt.Errorf("read pending outbox: %w", err)
	}
	return events, nil
}

func (s *PostgresStore) MarkPublished(ctx context.Context, ids []int64, at time.Time) error {
	if _, err := s.pool.Exec(ctx, `UPDATE outbox SET published_at = $2 WHERE id = ANY($1)`, ids, at); err != nil {
		return fmt.Errorf("mark outbox published: %w", err)
	}
	return nil
}
```

## internal/outbox/postgres_integration_test.go

```go
//go:build integration

package outbox_test

import (
	"testing"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/outbox"
	"example.com/jobs/internal/pgfixture"
)

const outboxDDL = `CREATE TABLE outbox (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	topic text NOT NULL,
	payload jsonb NOT NULL,
	created_at timestamptz NOT NULL DEFAULT now(),
	published_at timestamptz)`

func TestPostgresStore_RelayPublishesEachRowOnceAndLeavesNoneBehind(t *testing.T) {
	pool := pgfixture.Pool(t, outboxDDL,
		`INSERT INTO outbox (topic, payload) VALUES ('orders.placed', '{"n":1}'), ('orders.placed', '{"n":2}'), ('orders.placed', '{"n":3}')`)
	publisher := &fakePublisher{}
	relay := outbox.NewRelay(outbox.NewPostgresStore(pool), publisher, 2)

	err := relay.Drain(t.Context(), time.Date(2026, 12, 17, 12, 0, 0, 0, time.UTC))
	second := relay.Drain(t.Context(), time.Now())

	require.NoError(t, err)
	require.NoError(t, second)
	assert.Equal(t, []int64{1, 2, 3}, publisher.seen)
	var unpublished int
	require.NoError(t, pool.QueryRow(t.Context(), "SELECT count(*) FROM outbox WHERE published_at IS NULL").Scan(&unpublished))
	assert.Zero(t, unpublished)
}
```

## internal/pglock/pglock.go

```go
package pglock

import (
	"context"
	"errors"
	"fmt"
	"time"

	"github.com/jackc/pgx/v5/pgxpool"
)

const unlockTimeout = 5 * time.Second

// Locker takes a session-level advisory lock on one pooled connection and holds that connection until release.
type Locker struct {
	pool *pgxpool.Pool
	key  int64
}

func New(pool *pgxpool.Pool, key int64) *Locker {
	return &Locker{pool: pool, key: key}
}

func (l *Locker) TryLock(ctx context.Context) (func() error, bool, error) {
	conn, err := l.pool.Acquire(ctx)
	if err != nil {
		return nil, false, fmt.Errorf("acquire a connection for advisory lock %d: %w", l.key, err)
	}
	var held bool
	if err := conn.QueryRow(ctx, "SELECT pg_try_advisory_lock($1)", l.key).Scan(&held); err != nil {
		conn.Release()
		return nil, false, fmt.Errorf("try advisory lock %d: %w", l.key, err)
	}
	if !held {
		conn.Release()
		return nil, false, nil
	}
	release := func() error {
		unlockCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), unlockTimeout)
		defer cancel()
		if _, err := conn.Exec(unlockCtx, "SELECT pg_advisory_unlock($1)", l.key); err != nil {
			closeErr := conn.Hijack().Close(unlockCtx)
			return errors.Join(fmt.Errorf("unlock advisory lock %d, connection dropped: %w", l.key, err), closeErr)
		}
		conn.Release()
		return nil
	}
	return release, true, nil
}
```

## internal/pglock/pglock_integration_test.go

```go
//go:build integration

package pglock_test

import (
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/pgfixture"
	"example.com/jobs/internal/pglock"
)

func TestLocker_TryLock_OnlyOneHolderPerKey(t *testing.T) {
	pool := pgfixture.Pool(t)
	first, second, other := pglock.New(pool, 1), pglock.New(pool, 1), pglock.New(pool, 2)

	release, held, err := first.TryLock(t.Context())
	require.NoError(t, err)
	require.True(t, held)
	_, secondHeld, secondErr := second.TryLock(t.Context())
	otherRelease, otherHeld, otherErr := other.TryLock(t.Context())

	require.NoError(t, secondErr)
	require.NoError(t, otherErr)
	assert.False(t, secondHeld)
	assert.True(t, otherHeld)
	require.NoError(t, otherRelease())
	require.NoError(t, release())
	secondRelease, afterRelease, afterErr := second.TryLock(t.Context())
	require.NoError(t, afterErr)
	assert.True(t, afterRelease)
	require.NoError(t, secondRelease())
}

func TestLocker_Release_DropsTheConnectionWhenTheUnlockFailsSoTheLockIsNotLeaked(t *testing.T) {
	pool := pgfixture.Pool(t)
	locker, contender := pglock.New(pool, 7), pglock.New(pool, 7)
	release, held, err := locker.TryLock(t.Context())
	require.NoError(t, err)
	require.True(t, held)
	_, err = pool.Exec(t.Context(), "SELECT pg_terminate_backend(pid) FROM pg_locks WHERE locktype = 'advisory' AND objid = 7 AND pid <> pg_backend_pid()")
	require.NoError(t, err)

	releaseErr := release()

	require.ErrorContains(t, releaseErr, "connection dropped")
	contenderRelease, afterDrop, afterErr := contender.TryLock(t.Context())
	require.NoError(t, afterErr)
	assert.True(t, afterDrop)
	require.NoError(t, contenderRelease())
}
```

## internal/pgfixture/pgfixture.go

```go
package pgfixture

import (
	"context"
	"fmt"
	"os"
	"strings"
	"testing"
	"unicode"

	"github.com/jackc/pgx/v5/pgxpool"
)

// Pool connects to DATABASE_URL in a schema of its own, created with ddl and dropped when the test ends.
func Pool(t testing.TB, ddl ...string) *pgxpool.Pool {
	t.Helper()
	url := os.Getenv("DATABASE_URL") //nolint:forbidigo // a test fixture reads where its Postgres is; no config package runs in a test
	if url == "" {
		t.Fatal("DATABASE_URL is not set: the integration lane needs a Postgres")
	}
	admin, err := pgxpool.New(t.Context(), url)
	if err != nil {
		t.Fatalf("connect admin pool: %v", err)
	}
	t.Cleanup(admin.Close)

	schema := fmt.Sprintf("t_%d", os.Getpid()) + "_" + sanitize(t.Name())
	if _, err := admin.Exec(t.Context(), "CREATE SCHEMA "+schema); err != nil {
		t.Fatalf("create schema %s: %v", schema, err)
	}
	t.Cleanup(func() {
		if _, err := admin.Exec(context.WithoutCancel(t.Context()), "DROP SCHEMA "+schema+" CASCADE"); err != nil {
			t.Errorf("drop schema %s: %v", schema, err)
		}
	})

	config, err := pgxpool.ParseConfig(url)
	if err != nil {
		t.Fatalf("parse DATABASE_URL: %v", err)
	}
	config.ConnConfig.RuntimeParams["search_path"] = schema
	config.MaxConns = 4
	pool, err := pgxpool.NewWithConfig(t.Context(), config)
	if err != nil {
		t.Fatalf("connect pool: %v", err)
	}
	t.Cleanup(pool.Close)
	for _, statement := range ddl {
		if _, err := pool.Exec(t.Context(), statement); err != nil {
			t.Fatalf("run ddl %q: %v", statement, err)
		}
	}
	return pool
}

func sanitize(name string) string {
	return strings.Map(func(r rune) rune {
		if unicode.IsLetter(r) || unicode.IsDigit(r) {
			return r
		}
		return '_'
	}, name)
}
```

## internal/fanout/fanout.go

```go
package fanout

import (
	"context"
	"fmt"

	"golang.org/x/sync/errgroup"
)

type Item struct {
	ID   string
	Name string
}

// Fetch calls get for every id with at most limit calls in flight and returns the items in the order of ids.
// The first failure cancels the context the remaining calls receive.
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

// Stream hands ids to handle one at a time through an unbuffered channel, so the sender never runs ahead of the
// handler. It stands for a producer reading pages from a cursor while the consumer does I/O. Either side failing
// stops the other.
func Stream(ctx context.Context, ids []string, handle func(context.Context, string) error) error {
	group, groupCtx := errgroup.WithContext(ctx)
	queue := make(chan string)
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
	group.Go(func() error {
		for {
			select {
			case id, open := <-queue:
				if !open {
					return nil
				}
				if err := handle(groupCtx, id); err != nil {
					return err
				}
			case <-groupCtx.Done():
				return groupCtx.Err()
			}
		}
	})
	return group.Wait()
}
```

## internal/fanout/fanout_test.go

```go
package fanout_test

import (
	"context"
	"errors"
	"sync/atomic"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/fanout"
)

var errNotFound = errors.New("not found")

type slowGetter struct {
	delay    time.Duration
	failOn   string
	inFlight atomic.Int64
	peak     atomic.Int64
	calls    atomic.Int64
	refused  atomic.Int64
}

func (g *slowGetter) get(ctx context.Context, id string) (fanout.Item, error) {
	g.calls.Add(1)
	now := g.inFlight.Add(1)
	defer g.inFlight.Add(-1)
	for {
		peak := g.peak.Load()
		if now <= peak || g.peak.CompareAndSwap(peak, now) {
			break
		}
	}
	select {
	case <-time.After(g.delay):
	case <-ctx.Done():
		g.refused.Add(1)
		return fanout.Item{}, ctx.Err()
	}
	if id == g.failOn {
		return fanout.Item{}, errNotFound
	}
	return fanout.Item{ID: id, Name: "item " + id}, nil
}

func TestFetch_RunsAtMostLimitCallsAtOnceAndKeepsTheOrderOfTheIDs(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		getter := &slowGetter{delay: time.Second}
		start := time.Now()

		items, err := fanout.Fetch(t.Context(), []string{"a", "b", "c", "d", "e", "f"}, 2, getter.get)

		require.NoError(t, err)
		assert.Equal(t, "item a", items[0].Name)
		assert.Equal(t, "item f", items[5].Name)
		assert.EqualValues(t, 2, getter.peak.Load())
		assert.Equal(t, 3*time.Second, time.Since(start))
	})
}

func TestFetch_HandsACancelledContextToTheCallStartedAfterTheFirstFailureAndStartsNoMore(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		getter := &slowGetter{delay: time.Second, failOn: "b"}

		items, err := fanout.Fetch(t.Context(), []string{"a", "b", "c", "d"}, 1, getter.get)

		require.ErrorIs(t, err, errNotFound)
		require.ErrorContains(t, err, "get b")
		assert.Nil(t, items)
		assert.EqualValues(t, 3, getter.calls.Load())
		assert.EqualValues(t, 1, getter.refused.Load())
	})
}

func TestFetch_ReturnsTheContextErrorWhenTheCallerGivesUp(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		ctx, cancel := context.WithTimeout(t.Context(), 1500*time.Millisecond)
		defer cancel()
		getter := &slowGetter{delay: time.Second}

		_, err := fanout.Fetch(ctx, []string{"a", "b", "c"}, 1, getter.get)

		require.ErrorIs(t, err, context.DeadlineExceeded)
	})
}

func TestStream_HandlesEveryIDInOrderAndTheSenderClosesTheChannel(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		var handled []string

		err := fanout.Stream(t.Context(), []string{"a", "b", "c"}, func(_ context.Context, id string) error {
			handled = append(handled, id)
			return nil
		})

		require.NoError(t, err)
		assert.Equal(t, []string{"a", "b", "c"}, handled)
	})
}

func TestStream_AFailedHandlerStopsTheSender(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		var calls int

		err := fanout.Stream(t.Context(), []string{"a", "b", "c"}, func(context.Context, string) error {
			calls++
			return errNotFound
		})

		require.ErrorIs(t, err, errNotFound)
		assert.Equal(t, 1, calls)
	})
}

func TestStream_ReturnsTheContextErrorWhenTheCallerCancels(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		ctx, cancel := context.WithCancel(t.Context())
		cancel()

		err := fanout.Stream(ctx, []string{"a", "b"}, func(context.Context, string) error { return nil })

		require.ErrorIs(t, err, context.Canceled)
	})
}

func TestStream_WaitsForASlowHandlerInsteadOfBufferingAhead(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start := time.Now()

		err := fanout.Stream(t.Context(), []string{"a", "b", "c"}, func(context.Context, string) error {
			time.Sleep(time.Second) //nolint:forbidigo // a slow handler on the bubble's fake clock
			return nil
		})

		require.NoError(t, err)
		assert.Equal(t, 3*time.Second, time.Since(start))
	})
}
```

## internal/audit/recorder.go

```go
package audit

import (
	"context"
	"fmt"
	"log/slog"
	"runtime/debug"
	"sync"
	"time"
)

type Event struct {
	Actor  string
	Action string
}

type Store interface {
	Save(ctx context.Context, event Event) error
}

// Recorder saves an audit event after the request that caused it has finished. It owns that work: Run, a
// lifecycle worker, waits for every save, so it must stop after the servers (no Record races the wait).
type Recorder struct {
	store   Store
	timeout time.Duration
	logger  *slog.Logger

	pending sync.WaitGroup
}

func NewRecorder(store Store, timeout time.Duration, logger *slog.Logger) *Recorder {
	return &Recorder{store: store, timeout: timeout, logger: logger}
}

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

## internal/audit/recorder_test.go

```go
package audit_test

import (
	"bytes"
	"context"
	"log/slog"
	"sync"
	"testing"
	"testing/synctest"
	"time"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/audit"
)

type fakeStore struct {
	mu       sync.Mutex
	saved    []audit.Event
	delay    time.Duration
	hangs    bool
	panics   bool
	sawAlive bool
}

func (f *fakeStore) Save(ctx context.Context, event audit.Event) error {
	if f.panics {
		panic("store exploded")
	}
	if f.hangs {
		<-ctx.Done()
		return ctx.Err()
	}
	time.Sleep(f.delay) //nolint:forbidigo // a slow store on the bubble's fake clock
	f.mu.Lock()
	defer f.mu.Unlock()
	f.sawAlive = ctx.Err() == nil
	f.saved = append(f.saved, event)
	return nil
}

func (f *fakeStore) events() []audit.Event {
	f.mu.Lock()
	defer f.mu.Unlock()
	return append([]audit.Event(nil), f.saved...)
}

type lockedBuffer struct {
	mu     sync.Mutex
	buffer bytes.Buffer
}

func (b *lockedBuffer) Write(p []byte) (int, error) {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buffer.Write(p)
}

func (b *lockedBuffer) String() string {
	b.mu.Lock()
	defer b.mu.Unlock()
	return b.buffer.String()
}

func TestRecorder_Record_SavesAfterTheRequestContextIsCancelled(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		store := &fakeStore{delay: time.Second}
		recorder := audit.NewRecorder(store, 5*time.Second, slog.New(slog.DiscardHandler))
		request, endRequest := context.WithCancel(t.Context())

		recorder.Record(request, audit.Event{Actor: "u1", Action: "order.placed"})
		endRequest()
		stopWorkers, stop := context.WithCancel(t.Context())
		stop()
		err := recorder.Run(stopWorkers)

		require.NoError(t, err)
		assert.Equal(t, []audit.Event{{Actor: "u1", Action: "order.placed"}}, store.events())
		assert.True(t, store.sawAlive)
	})
}

func TestRecorder_Record_BoundsAHungSaveByTheTimeoutAndLogsIt(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		log := &lockedBuffer{}
		recorder := audit.NewRecorder(&fakeStore{hangs: true}, 5*time.Second, slog.New(slog.NewJSONHandler(log, nil)))
		start := time.Now()

		recorder.Record(t.Context(), audit.Event{Action: "order.placed"})
		stopWorkers, stop := context.WithCancel(t.Context())
		stop()
		err := recorder.Run(stopWorkers)

		require.NoError(t, err)
		assert.Equal(t, 5*time.Second, time.Since(start))
		assert.Contains(t, log.String(), "audit save failed")
	})
}

func TestRecorder_Record_LogsAPanickingSaveInsteadOfCrashing(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		log := &lockedBuffer{}
		recorder := audit.NewRecorder(&fakeStore{panics: true}, time.Second, slog.New(slog.NewJSONHandler(log, nil)))

		recorder.Record(t.Context(), audit.Event{Action: "order.placed"})
		stopWorkers, stop := context.WithCancel(t.Context())
		stop()
		err := recorder.Run(stopWorkers)

		require.NoError(t, err)
		assert.Contains(t, log.String(), "audit save panicked")
	})
}
```

## internal/stats/stats.go

```go
package stats

import (
	"maps"
	"sync"
	"sync/atomic"
)

type Registry struct {
	mu   sync.Mutex
	seen map[string]int

	total atomic.Int64
}

func NewRegistry() *Registry {
	return &Registry{seen: map[string]int{}}
}

func (r *Registry) Record(name string) {
	r.total.Add(1)
	r.mu.Lock()
	defer r.mu.Unlock()
	r.seen[name]++
}

func (r *Registry) Total() int64 {
	return r.total.Load()
}

func (r *Registry) Snapshot() map[string]int {
	r.mu.Lock()
	defer r.mu.Unlock()
	return maps.Clone(r.seen)
}

// Limits reads its table once, on first use. A failed read is cached too: every later call returns the same error.
type Limits struct {
	load func() (map[string]int, error)
}

func NewLimits(read func() (map[string]int, error)) *Limits {
	return &Limits{load: sync.OnceValues(read)}
}

func (l *Limits) For(name string) (int, error) {
	table, err := l.load()
	if err != nil {
		return 0, err
	}
	return table[name], nil
}
```

## internal/stats/stats_test.go

```go
package stats_test

import (
	"errors"
	"sync"
	"sync/atomic"
	"testing"

	"github.com/stretchr/testify/assert"
	"github.com/stretchr/testify/require"

	"example.com/jobs/internal/stats"
)

var errDisk = errors.New("disk")

func TestRegistry_Record_CountsEveryCallFromManyGoroutines(t *testing.T) {
	registry := stats.NewRegistry()
	var group sync.WaitGroup

	for range 50 {
		group.Go(func() {
			for range 100 {
				registry.Record("orders")
			}
			registry.Record("refunds")
		})
	}
	group.Wait()

	assert.EqualValues(t, 5050, registry.Total())
	assert.Equal(t, map[string]int{"orders": 5000, "refunds": 50}, registry.Snapshot())
}

func TestRegistry_Snapshot_ReturnsACopyTheCallerMayChange(t *testing.T) {
	registry := stats.NewRegistry()
	registry.Record("orders")

	snapshot := registry.Snapshot()
	snapshot["orders"] = 99
	registry.Record("orders")

	assert.Equal(t, map[string]int{"orders": 2}, registry.Snapshot())
}

func TestLimits_For_ReadsTheTableOnceAcrossGoroutines(t *testing.T) {
	var reads atomic.Int64
	limits := stats.NewLimits(func() (map[string]int, error) {
		reads.Add(1)
		return map[string]int{"orders": 10}, nil
	})
	var group sync.WaitGroup

	for range 20 {
		group.Go(func() {
			_, err := limits.For("orders")
			assert.NoError(t, err)
		})
	}
	group.Wait()
	got, err := limits.For("orders")

	require.NoError(t, err)
	assert.Equal(t, 10, got)
	assert.EqualValues(t, 1, reads.Load())
}

func TestLimits_For_RepeatsTheFirstFailureForever(t *testing.T) {
	var reads atomic.Int64
	limits := stats.NewLimits(func() (map[string]int, error) {
		reads.Add(1)
		return nil, errDisk
	})

	_, first := limits.For("orders")
	_, second := limits.For("orders")

	require.ErrorIs(t, first, errDisk)
	require.ErrorIs(t, second, errDisk)
	assert.EqualValues(t, 1, reads.Load())
}
```

## cmd/jobs/main.go

```go
package main

import (
	"context"
	"fmt"
	"io"
	"log/slog"
	"net"
	"net/http"
	"os"
	"os/signal"
	"runtime/trace"
	"syscall"
	"time"

	"github.com/jackc/pgx/v5/pgxpool"

	"example.com/jobs/internal/job"
	"example.com/jobs/internal/lifecycle"
	"example.com/jobs/internal/outbox"
	"example.com/jobs/internal/pglock"
	"example.com/jobs/internal/pprofserver"
)

const outboxLockKey int64 = 4_200_001

var version = "dev"

type publishNowhere struct{}

func (publishNowhere) Publish(context.Context, outbox.Event) error { return nil }

func main() {
	if err := run(context.Background(), os.Getenv, os.Stdout); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}

func run(ctx context.Context, getenv func(string) string, stdout io.Writer) error {
	ctx, stop := signal.NotifyContext(ctx, os.Interrupt, syscall.SIGTERM)
	defer stop()
	logger := slog.New(slog.NewJSONHandler(stdout, nil))

	pool, err := pgxpool.New(ctx, getenv("DATABASE_URL"))
	if err != nil {
		return fmt.Errorf("open pool: %w", err)
	}
	var listen net.ListenConfig
	publicListener, err := listen.Listen(ctx, "tcp", getenv("LISTEN_ADDR"))
	if err != nil {
		pool.Close()
		return fmt.Errorf("listen on %s: %w", getenv("LISTEN_ADDR"), err)
	}
	debugListener, err := listen.Listen(ctx, "tcp", "127.0.0.1:6060")
	if err != nil {
		pool.Close()
		return fmt.Errorf("listen on the debug address: %w", err)
	}

	flight := trace.NewFlightRecorder(trace.FlightRecorderConfig{MinAge: 10 * time.Second, MaxBytes: 16 << 20})
	if err := flight.Start(); err != nil {
		pool.Close()
		return fmt.Errorf("start the flight recorder: %w", err)
	}
	defer flight.Stop()

	public := &http.Server{
		Handler:           publicRouter(),
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       15 * time.Second,
		WriteTimeout:      30 * time.Second,
		IdleTimeout:       60 * time.Second,
	}
	relay := outbox.NewRelay(outbox.NewPostgresStore(pool), publishNowhere{}, 100)
	relayLoop := job.NewLoop("outbox-relay", 5*time.Second, func(ctx context.Context) error {
		return relay.Drain(ctx, time.Now())
	}, pglock.New(pool, outboxLockKey), logger)

	service := lifecycle.Service{
		Servers: []lifecycle.Server{
			lifecycle.HTTP{Server: public, Listener: publicListener},
			lifecycle.HTTP{Server: pprofserver.NewServer(flight), Listener: debugListener},
		},
		Workers:         []lifecycle.Worker{relayLoop},
		Flush:           func(context.Context) error { return nil },
		Close:           pool.Close,
		ShutdownTimeout: 20 * time.Second,
	}
	logger.InfoContext(ctx, "listening", "version", version, "addr", publicListener.Addr().String())
	return service.Run(ctx)
}

func publicRouter() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /health/live", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusNoContent) })
	return mux
}
```
