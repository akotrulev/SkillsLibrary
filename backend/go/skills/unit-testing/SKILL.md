---
name: unit-testing
description: Use when Go logic needs a unit test (testing, testify, synctest, httptest, coverage floor). Triggers "unit-test this Go handler", "fake the clock". Not for HTTP end-to-end tests (qa-api-dotnet).
disable-model-invocation: true
---

# Go — Unit Testing (`testing` + testify)

Owns **dev-side unit tests of Go logic**: call the exported API, pass fakes in, assert on what comes out. The stack is `testing`, testify (the house rule "a test body is linear" rules out `if got != want { t.Errorf(…) }`), `testing/synctest`, `httptest`, `rapid`, `go test -fuzz`, goleak and hand fakes. There is no mock generator and no DI container. Every example below ran on 2026-12-17 on Go 1.27; the whole files are in `references/seam-examples.md`. Design is `patterns`, the service `patterns-apply`, the real-database lane `persistence`, money cases `money`.

## The fence — what a unit test is

Drawn by what is under test, not by which API is called:

| Test | Lane |
|---|---|
| Logic through its exported API, with fakes | unit (here) |
| A handler through the real router with `httptest.NewRecorder` and a fake service | unit (here) |
| An outbound client against `httptest.NewTestServer` (or `NewServer`) standing in for the dependency, or a `RoundTripper` func | unit (here) |
| Anything on a real Postgres: the transaction helper, a session setting, a query's row security, constraint mapping | integration tag, `be-go` (`persistence`, `//go:build integration`); never counts toward the floor |
| The service itself started and driven over HTTP, contract tests, end-to-end | `qa-api-dotnet`, in C# |

A stand-in for Postgres (SQLite, a fake driver) is never a unit test of SQL: it passes where Postgres fails.

## Version policy

Read `go.mod`; the lanes are `go 1.27` primary and `go 1.26` supported (below it is flagged, never targeted). Read 2026-12-17: testify v1.12.1, rapid v1.3.0 (`go 1.23`), goleak v1.3.0 (its last release is 2023-10-24; the repository is still active), Go 1.27.5.

| Feature | Needs | On an older line |
|---|---|---|
| `t.Context()`, `t.Chdir`, `b.Loop()` | 1.24 | present on both lanes |
| `testing/synctest`: `Test`, `Wait` | 1.25 (1.24: experiment, `synctest.Run`) | present on both lanes |
| `synctest.Sleep`, `httptest.NewTestServer` | **1.27** | `go 1.26`: build error `requires go1.27 or later (module is go1.26)`; a 1.26 toolchain: `undefined`. Use `time.Sleep` plus `Wait` under `//nolint:forbidigo`, and a fake `RoundTripper` |
| `errors.AsType` | 1.26 | present on both lanes |

## Selection matrix

| Unit | Test it? | Assert |
|---|---|---|
| Constructor, parser, validator | **Yes** | Each valid class → the value; each invalid class → its sentinel, by `require.ErrorIs` |
| Domain decision (a state change, a window, a rule) | **Yes** | Each outcome and each edge, with `now` as an argument |
| Calculation (money, rounding, dates) | **Yes** | Boundaries, the rounding rule, overflow → error; amounts compared with the type's `Equal`. 90% floor. Money cases are `money`'s |
| Error mapper | **Yes** | Each domain error → its status and problem code; an unmapped error → `500` that leaks nothing |
| Service over a fake store | **Yes** | The state of the fake, the returned value, the failure path |
| Handler | **Yes** | Status, problem code and the fields the test is about, through the router |
| Outbound client, retry, timeout, ticker | **Yes** | Attempts, the delay sequence, the give-up, in a `synctest` bubble |
| Parser or encoder over open input | **Yes** | Table, then a property (`rapid`) and a fuzz target |
| Middleware | **Yes** | The next handler is called, or short-circuited, per condition |
| Plain struct, generated code (sqlc), `main`, config struct | **No** | Left out of the measure by name |
| Store method, query, migration, row security | **No** here | Integration lane (`persistence`) |

**The tautology test:** if deleting the assertion leaves it passing, delete the test.

## Layout and names

`foo_test.go` beside `foo.go`, in **`package foo_test`**: the test reaches the code only through the exported API, which is Go's form of "no `InternalsVisibleTo`". No `export_test.go`, no widened visibility. A branch the exported API cannot reach is a type waiting to be extracted.

- `Test<Unit>_<Behaviour>`: `TestNewQuantity_RejectsWhatIsOutOfRange`. A subtest's name is a sentence (`"one above the largest"`).
- Test support lives in a package named for its role, beside what it supports: `orders/orderstest` (builders, fakes), `goldentest`. Never `testutil`, `helpers` or `common`, and no private function on a test file that drives the app or builds data.
- Arrange, act, assert, blank-line separated, no comments.

## Table tests — the only loop

```go
func TestNewQuantity_RejectsWhatIsOutOfRange(t *testing.T) {
	cases := []struct {
		name string
		raw  int
		want error
	}{
		{"zero", 0, orders.ErrQuantityTooSmall},
		{"one above the largest", orders.MaxQuantity + 1, orders.ErrQuantityTooLarge},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_, err := orders.NewQuantity(tc.raw)

			require.ErrorIs(t, err, tc.want)
		})
	}
}
```

- **`for … t.Run` over a case table is Go's parameterized test and the only loop in a test.** The function inside is linear: no `if`, `switch`, ternary or `try`, and **no `wantErr bool` column** that branches it.
- **Success and failure are separate tests** (`…_Accepts…`, `…_Rejects…`), each with its own table. The failure table holds the sentinel as its expected value.
- An error is asserted with `require.ErrorIs` or `require.ErrorAs`, **never by its message**. `require` stops the test, `assert` continues: `require` for what the next line needs (`err`), `assert` for the facts under test.
- One expected value per assertion, never an `or`: assert `404`, never "`404` or `409`". A figure the system computes is a literal from the case, never re-derived with the test's own copy of the formula.
- "Every row has X" is one collection assertion after `require.NotEmpty`, never a loop.

## The seams — what makes logic untestable

Fix the seam in production code first; then write the test.

| Seam | Untestable | Testable | In the test |
|---|---|---|---|
| **Time that decides** | `time.Now()` inside the rule | `now time.Time` is a parameter | `time.Date(2026, 12, 17, 9, 0, 0, 0, time.UTC)`; the edge is two rows (the last instant allowed, one nanosecond after) |
| **Time that waits** | `time.Sleep`, a timer, a ticker, a timeout, a retry | The code uses the `time` package as it is; **no clock interface** | A `synctest.Test` bubble |
| **Identity** | `uuid.New()` inside logic | A `func() string` parameter | A named function returning a literal |
| **Randomness** | the global `rand` | A `*rand.Rand` parameter | `rand.New(rand.NewPCG(1, 2))`: the same seed, the same sequence |
| **Configuration** | `os.Getenv` in logic | The value is passed in | A struct literal; where the code reads the environment, `t.Setenv` (restores itself, **panics under `t.Parallel`**) |
| **Outbound I/O** | `http.DefaultClient`, an SDK client built in the function | The `*http.Client` and base URL are parameters; the consumer declares the interface | `httptest.NewTestServer`, a `RoundTripper` func, or a hand fake |

**The bubble.** `synctest.Test(t, func(t *testing.T) { … })` runs the function with a fake clock that starts at 2000-01-01 UTC and moves **only when every goroutine in the bubble is durably blocked** (a bubble channel, `Cond.Wait`, `WaitGroup.Wait`, `time.Sleep`). **A mutex, network I/O and a syscall are not durably blocking**: a loopback `httptest.NewServer` inside a bubble keeps it from ever becoming idle and the test hangs until `-timeout` (run). On Go 1.27 `httptest.NewTestServer` is the in-memory network made for this. Inside the bubble `t.Run` and `t.Parallel` are forbidden, so the table's `t.Run` goes outside it.

```go
synctest.Test(t, func(t *testing.T) {
	stock := &stockServer{statuses: []int{503, 503, 200}, available: 7}
	server := httptest.NewTestServer(t, stock)
	client := inventory.NewClient(server.Client(), server.URL, 3, 100*time.Millisecond)
	start := time.Now()

	got, err := client.Available(t.Context(), "ABC-1234")

	require.NoError(t, err)
	assert.Equal(t, 7, got)
	assert.Equal(t, 300*time.Millisecond, time.Since(start))
})
```

A retry with random jitter cannot assert an exact delay: take the policy as a parameter and set the jitter to zero, or assert a range. Below Go 1.25 (flagged) pass a `func() time.Time`.

## Doubles and data

**Preference: the real value → a hand-written fake → a stub function.** A hand fake is a few lines in Go and survives a refactor.

- **The store is a hand fake of the consumer's interface** (`orders.Store`, two methods): an in-memory map behind a mutex, in `orderstest`. A fault is a field the test sets (`store.SaveErr = errStoreDown`), and the fake's own `if` is infrastructure. Assert the **state** (`store.Saved()`), not how the fake was called; a call assertion is for an effect that *is* the behaviour (a message published).
- **Never fake a type you do not own** (`pgxpool.Pool`, `*sql.DB`): wrap it in your own interface and fake that.
- **A fault that needs a script is a fixture object** (`stockServer.statuses`, `scriptedTransport`): the test body stays one call and its assertions.
- **Four or more fields: a builder** in `orderstest`, taking `testing.TB`, value receivers, defaults for all but the test's subject. An expected value is a literal.
- **A handler test** builds the real router with a stub service, sends `httptest.NewRequestWithContext(t.Context(), …)` into an `httptest.NewRecorder`, and asserts the status, the problem code and the fields the test is about. Failures are a table (`body`, `serviceErr` in; `wantStatus`, `wantCode` out); success tests are separate.

## Teardown and independence

- **Teardown is `t.Cleanup`**, registered where the resource is created: `t.Cleanup(server.Close)`, `t.TempDir()` (removed for you), `t.Setenv`, `t.Chdir`. No `defer` and no `try`/`finally` in a test body; `NewTestServer` registers its own.
- **A test owns the data it changes**: a fresh fake or `t.TempDir()`, never a package-level mutable value.
- **The runner proves independence**: `go test -race -shuffle=on -count=1 ./...`. A failure prints `-test.shuffle <seed>`; `-shuffle=<seed>` repeats the order. `-race` is not optional.
- **`goleak.VerifyTestMain(m)` in `TestMain`** of any package that starts goroutines: it fails the run, `found unexpected goroutines`, with the stack of each (run: a goroutine left in `select {}` failed the package).

## Beyond examples

- **Golden file** for a large output: `goldentest.Equal(t, "receipt.golden", got)` reads `testdata/<name>`; `go test ./pkg/ -run TestX -update` rewrites it (the flag goes **after** the package). The file's diff is the review.
- **Property** (`rapid`) for a rule over a whole input range: `rapid.Check(t, func(rt *rapid.T) { text := rapid.StringMatching(…).Draw(rt, "text"); … })`. A failure writes `testdata/rapid/…fail`, replayed first next time; commit it.
- **Fuzz** (`go test -fuzz FuzzParseSKU -fuzztime 30s ./pkg/`, one package and one target) for a parser. Seeds are `f.Add`; a failing input becomes `testdata/fuzz/<Target>/<name>`, committed. A linear fuzz body asserts a property that holds for valid and invalid input alike (the canonical form is a fixed point of parsing). Fuzzing is a run you start, not part of the gate.

## Equality traps

`assert.Equal` is `reflect.DeepEqual` on a struct: **representation, not meaning**. A `time.Time` in two zones, a `time.Time` with a monotonic reading, and two `decimal.Decimal` of one number at two scales are all "not equal". Normalise the actual to the zone the test pins (`got.UTC()`), or use `want.Equal(got)`, or `assert.WithinDuration` where a delta is the contract; `decimal.Decimal` uses its own `Equal`. `pgx` returns `timestamptz` in the local zone: a store test calls `.UTC()`.

## Test quality — mutation

A test that runs a statement without asserting it raises the coverage number and catches nothing. **Gremlins** (`github.com/go-gremlins/gremlins`) is the maintained Go mutation tool: v0.9.2 released 2026-12-17, builds with `go 1.27`, Apache-2.0, 58 open issues. It is `0.x`: flags can change between minor releases, so pin the release and read `gremlins unleash --help` on the first run. The command below is from its v0.9.2 documentation; the session that wrote this skill could not run it, so the first run on a project is its check.

```bash
go install github.com/go-gremlins/gremlins/cmd/gremlins@v0.9.2
gremlins unleash --diff origin/main --threshold-efficacy 80 ./internal/orders
```

`--diff` limits the run to mutants inside the change; `--threshold-efficacy 80` exits `10` when `KILLED / (KILLED + LIVED)` is below it; `--test-selection` runs only the tests that reach each mutant. A `LIVED` mutant is a test to write; `NOT COVERED` is a statement no test ran. Run it when the floor is met suspiciously fast, never as the floor itself. Three mutants made by hand in the scratch module (a boundary `>` to `>=`, a negated window, a doubled delay made constant) each turned a named test red, which is the kill Gremlins looks for.

## Coverage floor — ≥ 80% of the statements you wrote

The tests cover **at least 80% of the statements in the code the change wrote**: every file it created, whole, and the functions it changed in a file that already existed. The scope is the change, never the repo. **90% for money, authorization and deletion.** This is **statement** coverage: `go test -cover` has no branch mode in Go 1.27 and does not look inside `&&` and `||`, so the floor is slightly looser than the branch floor in `CLAUDE.md`.

- **Design for every branch; the number is a floor.** Before writing tests, list the decisions in the code: each `if`/`else` arm, `switch` case and default, guard return, `errors.Is` arm, a loop run zero and many times, and **each operand of `&&` and `||`**, which the measure cannot see. Give each a test or a table row that asserts its effect.
- **Only an asserting test counts.** Gremlins is how a hollow one is found.
- **Without `-coverpkg=./...`** (a package's tests would then cover other packages: `0.0%` became `75.0%` in a check), and **without `-tags integration`**: the integration lane never counts toward the unit floor.
- **Left out by name**, each named in the report: generated files (`*.gen.go`, sqlc output), `cmd/<app>/main.go`, the config struct, DTOs, and the `*test` support packages.
- **Measure** with the three commands in `references/coverage-measure.md` over the changed files; the last line is `total: (statements) NN.N%`. Existing thin code is ranked in `references/risk-hotspots.md`.
- **Below the floor, write the missing tests.** `awk 'NR>1 && $NF==0' changed.out` lists the blocks no test ran. A branch no behaviour test can reach is usually dead code: delete it.

## Rules

The standards are the be-go rule file `go-tests.md`: the project's copy in `.claude/rules/be-go/`, or the plugin's in `backend/go/skills/rules/` when the project has none (`/be-go:rules` installs them). Where it and this skill disagree, the rule file wins. The floor above is how its 80% rule is measured.

## Generation steps

1. Read `go.mod` (the `go` line decides the seam table), the test framework already in use, and two existing test files; match the project over these defaults
2. List the units from the matrix and each unit's decisions: that list is the test plan
3. Fix the seams in production code (`now`, ids, the HTTP client, the interface the consumer declares)
4. Write the failing test, watch it fail for the right reason, then make it pass; for a bug fix, the test fails on the code before the fix
5. Add the edges as table rows: zero, one, the maximum, empty, nil, each sentinel
6. Verify: `go vet ./...`, `go test -race -shuffle=on -count=1 ./...`, the floor from `references/coverage-measure.md`; report the counts and the figure

Read 2026-12-17: `testing`, `testing/synctest`, `net/http/httptest` and `cmd/cover` (Go 1.27.5 docs); the Go 1.24 to 1.27 release notes; `go.dev/doc/build-cover`; the testify, rapid and goleak modules; Gremlins v0.9.2 (release, README, `unleash`).
