---
name: performance
description: Use when Go code is slow, allocates too much or runs badly in a container (benchmarks, pprof, GOMAXPROCS, GOMEMLIMIT, PGO). Triggers "profile my Go". Not for goroutine bugs (concurrency).
disable-model-invocation: true
---

# Go — Performance

Go is fast by default, and most slow Go is slow for one of a few reasons: it queries the database in a loop, it allocates in a loop, it concatenates strings, it waits on a lock, a pool is the wrong size, or the runtime is told the wrong CPU and memory. **Measure, find the frame that costs, change one thing, measure again.** The exit is a **before and after number**, never a diff: a change called "faster" with no number is a review finding. The scratch module behind every figure (Go 1.27.5, `linux/arm64`, run on 2026-12-17) is in `references/performance-module.md`. Goroutine bugs are `concurrency`, the telemetry backends and continuous profiling `opentelemetry`, load tests `qa-performance-dotnet`.

## Version policy

Read `go.mod`. **Go 1.27 primary, 1.26 supported**; never raise the `go` line. From the release notes (read 2026-12-17): `b.Loop` **1.24**; container-aware `GOMAXPROCS` and `runtime/trace.FlightRecorder` **1.25**; the Green Tea collector **on by default from 1.26** (an experiment in 1.25); the `goroutineleak` profile generally available in **1.27** (1.26: `GOEXPERIMENT=goroutineleakprofile`); size-specialized small allocations in 1.27 (about 1% in allocation-heavy programs, `GOEXPERIMENT=nosizespecializedmalloc` opts out). `golang.org/x/perf` `benchstat` is pinned by pseudo-version (`v0.0.0-20261209194708-331cfee220ce`, read from `proxy.golang.org`).

## The loop

1. **State the number and reproduce it**: a benchmark for a function, a load test for an endpoint, at a fixed input.
2. **Profile** (below). Fix the top frame only; the second moves once the first is fixed.
3. **Change one thing.** Run the same benchmark. Keep both result files.
4. **Compare with `benchstat`; record before and after in the commit message** (the figures below).
5. **Keep the benchmark** if the path is hot enough to regress.

## Benchmarks

```go
func BenchmarkRender(b *testing.B) {
	events := sampleEvents(200)

	for b.Loop() {
		outbox.Render(events)
	}
}
```

- **`for b.Loop()`, not `for i := 0; i < b.N; i++`.** `Loop` resets the timer on its first call and stops it when it returns false, so setup and cleanup are not measured; it keeps the arguments and results of calls in the body alive, so the compiler cannot delete the work; and the function runs once per measurement, not several times with growing `b.N`. The condition is written exactly `b.Loop()`, and a benchmark never mixes `Loop` and `b.N`.
- **Realistic input** (200 events, not one), setup before the loop.
- **`-benchmem`** adds `B/op` and `allocs/op`; **`-run '^$'`** skips the tests; **`-count=6`** or more gives `benchstat` a sample.

```
go test -run '^$' -bench 'RenderNaive$' -benchmem -count=6 ./internal/outbox 2>/dev/null | sed 's/RenderNaive/Render/' > before.txt
go test -run '^$' -bench 'Render$'      -benchmem -count=6 ./internal/outbox 2>/dev/null > after.txt
go run golang.org/x/perf/cmd/benchstat@v0.0.0-20261209194708-331cfee220ce before.txt after.txt
```

```
sec/op     242.105µ ± 2%   6.014µ ± 6%    -97.52% (p=0.002 n=6)
B/op       1286.48Ki ± 0%  16.00Ki ± 0%   -98.76% (p=0.002 n=6)
allocs/op  802.000 ± 0%    1.000 ± 0%     -99.88% (p=0.002 n=6)
```

**Send stderr away** (`2>/dev/null`): the `go: downloading …` lines of a cold module cache landed in the file and `benchstat` printed each file as a table of its own instead of a comparison (run). Compare on one machine, one load; `± 2%` to `± 8%` is the noise to beat. A shared CI runner adds noise of its own: compare runs from one machine. On a machine busy with other builds the same benchmark gave `±` over 30% (run): that figure measures the load, so rerun it idle.

## Profiles

```
go test -run '^$' -bench 'RenderNaive$' -benchmem -cpuprofile cpu.out -memprofile mem.out ./internal/outbox
go tool pprof -top -nodecount=6 outbox.test cpu.out
go tool pprof -sample_index=alloc_space -top -nodecount=4 outbox.test mem.out
```

The CPU top is `runtime.memmove` and the collector's frames: the code copies and allocates, not computes. The allocation top names the line:

```
 5956.57MB 98.74% 98.74%  6027.09MB 99.91%  example.com/jobs/internal/outbox_test.renderNaive
```

(`+=` on a string copies the whole string every pass.) `-cpuprofile` leaves the test binary `outbox.test` in the current directory; pprof needs it to name frames. `go tool pprof -http=:0 …` opens the web UI on a local port, on the flame graph view since 1.26.

| Question | Profile | Notes |
|---|---|---|
| Where does CPU time go? | `profile?seconds=30`, or `-cpuprofile` | Costs CPU while on; measure the overhead first |
| What allocates, and what is held? | `allocs` (`-sample_index=alloc_space`), `heap` (live objects, as of the last collection) | |
| Who waits on a lock? | `mutex` | Off until `runtime.SetMutexProfileFraction(n)` |
| Who blocks on a channel, lock or I/O wait? | `block` | Off until `runtime.SetBlockProfileRate(n)` |
| Who is leaking goroutines? | `goroutine`, `goroutineleak` (1.27) | `concurrency` |
| Why is one request slow, with CPU idle? | An execution trace | Below |

`go.dev/doc/diagnostics`: profiling production is safe, but some profiles (CPU) add cost; select one replica at random, profile it for X seconds every Y seconds. Some tools skew each other: precise memory profiling skews the CPU profile and blocking profiling skews the scheduler trace, so profile one thing at a time.

### `net/http/pprof` on an internal listener only

Importing `net/http/pprof` registers its handlers on **`http.DefaultServeMux`** whatever the import name (run: status `200` from the default mux), so the public server must never serve the default mux (`http.ListenAndServe(addr, nil)`). The house public server is `chi` with a router of its own, which answers `404` for `/debug/pprof/…` (tested). The profiles get a second `http.Server` on their own mux, bound to loopback and never put in a `Service` or `Ingress`; an operator reaches it by port-forward:

```go
func Handler(flight *trace.FlightRecorder) http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /debug/pprof/", pprof.Index)
	mux.HandleFunc("GET /debug/pprof/cmdline", pprof.Cmdline)
	mux.HandleFunc("GET /debug/pprof/profile", pprof.Profile)
	mux.HandleFunc("GET /debug/pprof/symbol", pprof.Symbol)
	mux.HandleFunc("GET /debug/pprof/trace", pprof.Trace)
	mux.HandleFunc("GET /debug/flight", flightSnapshot(flight))
	return mux
}
```

`pprof.Index` serves every named profile, `goroutineleak` included (tested on 1.27; on 1.26 it answers `404 Unknown profile` without the experiment). `lifecycle.HTTP{Server: pprofserver.NewServer(flight), Listener: debugListener}` is listed after the public server, so it is the last to drain. **A profile longer than `WriteTimeout` still completes**: the 1.27 source extends the write deadline by `seconds` (run: `?seconds=1` against a `500ms` `WriteTimeout` returned `200`). `go tool pprof` and `go tool trace` given only a port (`-http=:6060`) listen on localhost.

### The flight recorder, for the rare slow request

`runtime/trace.FlightRecorder` (1.25) keeps the last seconds of the execution trace in a ring buffer; a program snapshots it when something goes wrong, so a trace of a rare event costs memory, not a full trace file. At most one is active.

```go
flight := trace.NewFlightRecorder(trace.FlightRecorderConfig{MinAge: 10 * time.Second, MaxBytes: 16 << 20})
if err := flight.Start(); err != nil {
	return fmt.Errorf("start the flight recorder: %w", err)
}
defer flight.Stop()
```

`GET /debug/flight` answers `flight.WriteTo(w)`: `503` when it is not running, otherwise the bytes `go tool trace` reads (run: 43,686 bytes three seconds after start; `go tool trace -d=parsed` printed its events). `MaxBytes` is a hint, not a cap. Use a trace, not a CPU profile, when the CPU is idle and the request is slow: it shows scheduling, blocking and GC.

## Fixes, in the order they usually matter

| Order | Smell | Fix |
|---|---|---|
| 1 | A query per row, a request making many queries | One `WHERE id = ANY($1)` or a `pgx.Batch` (`persistence`); count the queries a request makes before touching Go |
| 2 | `s += …` or `fmt.Sprintf` in a loop | One buffer: `make([]byte, 0, n)` sized from the input, then `strconv.AppendInt` and `append`; or a `strings.Builder` with `Grow`. `fmt` and `encoding/json` reflect over their arguments, so keep them off a hot path |
| 2 | A slice grown by `append` when the size is known | `make([]T, 0, n)` |
| 2 | A buffer or regexp built per call | Build once, in the constructor, and keep it in the struct |
| 3 | A pool or limit at its default | `pgxpool` `MaxConns` defaults to the greater of 4 and `NumCPU`; `http.Transport.MaxIdleConnsPerHost` defaults to **2**, so a client with many concurrent calls to one host keeps reconnecting: set both per dependency; an `errgroup` `SetLimit` is the downstream's capacity |

The row-2 fix above is the benchmark: `Render` allocates once (the sized buffer) where the naive form made 802 allocations.

## The runtime in a container

| Setting | Behaviour (run in Docker, Go 1.27.5, 10-CPU host) |
|---|---|
| `GOMAXPROCS` | **Follows the cgroup CPU limit from 1.25**: `--cpus=2` gives `2`; **`--cpus=1.5` gives `2`** (rounded up); no limit gives `NumCPU` (`10`). Setting `GOMAXPROCS` yourself, or `GODEBUG=containermaxprocs=0`, turns it off. The CPU *request* is ignored, and the value is re-read while running. `automaxprocs` is no longer needed |
| `GOMEMLIMIT` | **Not set from the container's memory limit** (`--memory=512m` left it unlimited). Set it to 90% of the limit: `GOMEMLIMIT=460MiB` is `482344960` bytes. The gc guide: leave 5–10% for memory the runtime does not know about; the limit is soft and counts all runtime memory |
| Collector | **Green Tea, the default from 1.26**: the release notes expect a 10–40% cut in collection overhead for programs that lean on the collector (not measured here). `GOEXPERIMENT=nogreenteagc` at build time opts out; the 1.26 notes say it is temporary, go1.27.5 still accepts it (an unknown experiment is a build error). File an issue instead |

`GOGC` stays at its default until a profile shows collector time and a measured trade of memory for CPU.

## The build

```
go build -trimpath -ldflags "-X main.version=1.4.2" ./cmd/jobs
```

`-trimpath` removes the build machine's paths (`go version -m` shows `build -trimpath=true`); the version comes from `-ldflags -X` into a `var version = "dev"` the log prints (run: `"version":"1.4.2"`), never from a file the binary reads.

**Profile-guided optimisation:** a CPU profile named `default.pgo` in the `main` package's directory is used by `go build` automatically (`-pgo=auto` is the default; `-pgo=off` disables it; `go version -m` shows `build -pgo=default.pgo`). `go.dev/doc/pgo`: commit the profile, collect it from production under representative load (`/debug/pprof/profile?seconds=30` on several replicas, merged with `go tool pprof -proto a.pprof b.pprof > default.pgo`), expect about 2–14% (as of 1.22) and a longer first build, because the profile applies to every package. A profile from a benchmark exercises one function and gains little: the scratch build used one only to prove the file is picked up. Refresh it with the code.

## Rules

The standards are the be-go rule files `go.md` and `go-lint.md`: the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where they and this skill disagree, the rule files win. `net/http/pprof` on the public listener is a blocker.

## Generation steps

1. Read `go.mod`, the benchmarks already present and the container's CPU and memory limits
2. Write the benchmark first and record the number; profile a release-like run
3. Fix the top frame only, in the order of the table; run the benchmark again with the same flags
4. Compare with `benchstat`; put before and after in the commit message
5. Verify: `go vet ./...`, `go test -race -shuffle=on -count=1 ./...`, `go test -run '^$' -bench . -benchmem ./...`

Read 2026-12-17: `testing` (`B.Loop`), `runtime/pprof`, `runtime/trace` (`FlightRecorder`), `net/http/pprof` (package doc and the Go 1.27.5 source), `net/http` (`DefaultMaxIdleConnsPerHost`), `pgxpool.Config`; `go.dev/doc/diagnostics`, `go.dev/doc/gc-guide`, `go.dev/doc/pgo`; the Go 1.24 to 1.27 release notes.
