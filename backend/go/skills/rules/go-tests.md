---
paths:
  - "**/*_test.go"
---

<!-- be-go rules v2 (2026-12-26): tests. Installed by /be-go:rules; the default matches every Go test file, unit and integration. HTTP and end-to-end suites are qa-api-dotnet's, written in C#. -->

# Go test standards

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. The stack is `testing`, testify, `testing/synctest`, `httptest`, `rapid`, `go test -fuzz`, goleak and hand-written fakes; there is no mock generator and no DI container.

## The fence

The fence is drawn by what is under test, not by which API is called. *major*

| Test | Lane |
|---|---|
| Logic through its exported API, with fakes | unit |
| A handler through the real router with `httptest.NewRecorder` and fake services | unit |
| An outbound client against `httptest.NewServer` or `NewTestServer` standing in for the dependency (the documented idiom), or a `RoundTripper` func | unit |
| Anything on a real Postgres | integration tag (`be-go`) |
| The service itself started and driven over HTTP | `qa-api-dotnet` |

- Go-internal tests against a real database are `be-go`'s, behind `//go:build integration`, in `*_integration_test.go`, on `testcontainers-go`, run by `go test -tags integration`. The default `go test ./...` stays in-process and never starts a container: a build tag, not `testing.Short()`. HTTP and end-to-end tests stay with `qa-api-dotnet`. A tagged file is invisible to `go vet`, gopls and the linter until the tag is set in each (`go vet -tags integration`, `run.build-tags`, gopls `buildFlags`), and the lane needs Docker in CI. *major*
- Field validation and the unknown id are proven here, one table row per rule: no API suite repeats them. *major*
- A stand-in for Postgres (SQLite, a fake driver) is never a unit test of SQL. *major*

## Shape of a test

- A test body is linear: no `if`, `else`, `switch`, ternary, loop or `try` anywhere in it. Setup reaches the state and creates the data; the body is the action and its outcome. *major*
- In Go the `for … t.Run` loop over a case table is the runner's parameterized test and is the only loop allowed in a test; the function inside is linear, with no `wantErr bool` column that branches it. Success cases and failure cases are separate tests, each with its own table. "Every row has X" is one collection assertion after `require.NotEmpty`, never a loop over rows. *major*
- Cleanup is `t.Cleanup`, registered where the resource is created; `t.Context()`, `t.TempDir()`, `t.Setenv` (never with `t.Parallel`: it panics) and `t.Chdir` are the platform's. No `defer` and no `try`/`recover` in a test body. A cleanup that talks to a database or an external service uses `context.WithoutCancel(t.Context())`, because `t.Context()` is already cancelled when `t.Cleanup` runs. *major*
- Every assertion states one expected condition, never an `or`: assert `404`, never "`404` or `409`". An error is asserted with `require.ErrorIs` or `require.ErrorAs`, never by its message. `require` stops the test and is for what the next line needs (`err`); `assert` continues and is for the facts under test. *major*
- An expected value is a literal from the test case, never a re-implementation: a figure the system computes (a fee, a tier, a balance, a due date) is asserted against the number the case states, one table row per tier, branch and boundary, on inputs the test stages. No `*Calculator` beside the tests. *major*
- Names state behaviour: `Test<Unit>_<Behaviour>`, and a subtest's name is a sentence. *minor*
- Test data with four or more fields comes from a builder in `<module>test`, taking `testing.TB`, with defaults for everything but the test's subject. *minor*
- No `t.Skip` without a linked issue; no random data without a fixed seed (`rand.New(rand.NewPCG(1, 2))`). *minor*

## Through the public entry point

- A test is in `package foo_test` and reaches the code only through its exported API: no `export_test.go`, no widened visibility, no reflection. A branch the exported API cannot reach is a type waiting to be extracted. *major*
- Assert the value that comes out, the state that changed or the message sent, never a call on a collaborator the unit owns; a call that is the contract (an event published, an email sent) may be asserted. *major*
- Test support lives in a package named for its role, beside what it supports (`orderstest` for builders and fakes, `goldentest`): never `testutil`, `helpers` or `common`. A fixture is an object named for its role (`harness`, `stockServer`, `scriptedTransport`, `fakeLocker`), whose methods are infrastructure and may branch; a free function that drives the app or builds data is not one. *minor*
- Never fake a type you do not own (`pgxpool.Pool`, `*sql.DB`, an SDK client): wrap it in your own interface and fake that. Prefer the real value, then a hand-written fake, then a stub function. Assert the fake's state, not how it was called. A fake a goroutine writes uses a mutex or an atomic. *major*

## Time, identity and I/O

- Time that decides takes `now time.Time` as a parameter. Code that waits (a timer, a ticker, a timeout, a retry) is tested in a `synctest.Test` bubble, whose clock starts at 2000-01-01 UTC and moves only when every goroutine is durably blocked; no clock interface is injected, and a test never sleeps on the real clock. Inside the bubble the test moves the clock with `synctest.Sleep`; a fake that models a slow collaborator there keeps `time.Sleep` under `//nolint:forbidigo` with that reason. A mutex, network I/O and a syscall are not durable blocks, so a loopback `httptest.NewServer` inside a bubble hangs until `-timeout`. Inside the bubble `t.Run` and `t.Parallel` are forbidden, so a table's `t.Run` is outside it. *major*
- On a `go 1.26` line the bubble runs over a fake `RoundTripper`: `httptest.NewTestServer` and `synctest.Sleep` need `go 1.27` and fail the build on 1.26, so the test moves the clock with `time.Sleep` followed by `synctest.Wait()`, each under `//nolint:forbidigo` with the `go` line as its reason. The `func() time.Time` seam is for a `go` line below 1.25, which is flagged and never targeted. *major*
- Ids and randomness are parameters or a seeded source. Outbound HTTP is a `httptest` server or a `RoundTripper` func. The store is a hand-written fake of the consumer's interface. *major*
- A handler test builds the real router with a stub service and asserts the status, the problem code and the fields the test is about. *major*

## Independence

- Any test runs alone and in any order, and the runner proves it: `go test -race -shuffle=on -count=1 ./...` is the gate. `-race` is never optional. *major*
- A test owns the data it changes: a fresh fake or `t.TempDir()`, never a package-level mutable value. The only package variables in a test binary are the `-update` flag and the `TestMain` fixture. *major*
- `goleak.VerifyTestMain(m)` in `TestMain` of any package that starts goroutines. *major*
- Every new test is seen failing once, by breaking the behaviour it guards; a bug fix ships a test that fails without the fix. *major*

## Beyond examples, and equality

- A large output is a golden file under `testdata/`, behind an `-update` flag that goes after the package (`go test ./pkg/ -run TestX -update`); its diff is the review. *minor*
- A parser or encoder over open input has a table, then a `rapid` property, then a fuzz target (`go test -fuzz FuzzParse -fuzztime 30s ./pkg/`, one package and one target) with its corpus committed under `testdata/`. *minor*
- `assert.Equal` compares representation. A `time.Time` is compared with `Equal`, or normalised with `.UTC()`, or with `assert.WithinDuration` where a delta is the contract; a `decimal.Decimal` with its own `Equal` or `Cmp`. *major*

## Money

- The expected value is a literal from the worked example, never a second formula. Table rows per tier, branch, boundary and sign. *major*
- A `rapid` property for "a split sums to the whole" and for parse and JSON round trips, and a fuzz target on `Parse`. *minor*
- 90% of statements over the money files. A `moneytest` package builds `Money` from literals. *major*
- A `Money` compares with `==`; a `decimal.Decimal` with `Equal` or `Cmp`. *major*

## Coverage floor

Go's coverage floor is **≥ 80% of statements** of the code the change wrote, **90% for money, authorization and deletion**. `go test -cover` measures statements, not branches, and Go 1.27 has no branch option (`cmd/cover` does not probe inside `&&` and `||`), so the bar is slightly looser than the branch floor in `CLAUDE.md`: each operand of `&&` and `||` gets a test of its own, and the number is a floor. *major*

Measured over the change, not the module:

```bash
go test -race -covermode=atomic -coverprofile=cover.out ./...
{ head -1 cover.out; grep -E '/internal/orders/(quantity|order)\.go:' cover.out; } > changed.out
go tool cover -func=changed.out | tail -1
```

The last line is `total: (statements) NN.N%`. Name the changed files with a pattern that ends in a colon, so `order.go:` never matches `reorder.go:`.

- No `-coverpkg=./...`: a package's tests then count toward another package's statements, and a handler test would cover the domain. *major*
- No `-tags integration`: the integration lane never counts toward the unit floor. *major*
- Generated files (`*.gen.go`, sqlc output), `cmd/<app>/main.go`, the config struct and the `*test` support packages are left out by name, each named in the report; never by lowering the number or by a build tag on code with behaviour. *major*
- Only an asserting test counts: a test written to move the number is a *major* finding. A branch no behaviour test can reach is dead code: delete it. *major*
- The mutation tool is Gremlins, which a project runs when the floor is met suspiciously fast: `gremlins unleash --diff origin/main --threshold-efficacy 80 ./internal/orders`. It is `0.x`: pin the release and read `gremlins unleash --help` on the first run. *minor*
