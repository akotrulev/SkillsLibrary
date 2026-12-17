# Measuring the statement floor of the changed files

The floor in `SKILL.md` is **≥ 80% of statements** of the code the change wrote (90% for money, authorization and deletion). `go test -cover` counts statements. Go 1.27 has no branch mode, and `cmd/cover` says it "does not probe inside `&&` and `||` expressions", so a short-circuit operand is designed for in the test list and is not in the number.

Run on 2026-12-17 on `golang:1.27` (go1.27.5) in the scratch module of `seam-examples.md`, extracted from that file into an empty directory (after `go mod tidy`). The commands measure `quantity.go` and `order.go`, so the figure is over those two files.

## The three commands

```bash
go test -race -covermode=atomic -coverprofile=cover.out ./...
{ head -1 cover.out; grep -E '/internal/orders/(quantity|order)\.go:' cover.out; } > changed.out
go tool cover -func=changed.out | tail -1
```

```text
total:							(statements)	100.0%
```

The two files have 100.0% because every statement has a test that asserts its effect: both tables of `quantity_test.go`, and in `order_test.go` the `NewOrder` tests (success, empty cart, a line with two failures), the receipt golden test and both `SaveReceipt` tests. With `sku.go` added to the pattern the total is also `100.0%`.

- **Command 1** runs every package's tests with the race detector and writes one profile. `-race` already selects `atomic` (the `go help testflag` default is `set` unless `-race`); the flag is written out so the run states it. The profile's first line is `mode: atomic`; every other line is `import/path/file.go:startLine.col,endLine.col statements count`.
- **Command 2** keeps the mode line and the lines of the changed files. The path in the profile is the import path, so the pattern is the file's path inside the module, with its dots escaped, a slash before the name and a colon after it, so `order.go:` never matches `reorder.go:`.
- **Command 3** prints one line per function and a final `total:` line. That last line, and the files it was taken over, go in the report.
- The module's tests all run in command 1, never a filtered subset: a changed file is measured by every test that reaches it **from its own package** (below).

## The changed files, from git

```bash
files=$(git diff --relative --name-only --diff-filter=AM origin/main...HEAD -- '*.go' ':!*_test.go' ':!*.gen.go' | sed 's/\./\\./g' | paste -sd'|' -)
{ head -1 cover.out; grep -E "/(${files}):" cover.out; } > changed.out
go tool cover -func=changed.out | tail -1
```

`--relative` makes the paths relative to the module directory when `go.mod` is not at the repository root; `--diff-filter=AM` keeps added and modified files; the pathspecs drop test and generated files. With `quantity.go` and `order.go` as the changed files the pattern reads `internal/orders/quantity\.go|internal/orders/order\.go`. A change with no Go source file leaves `files` empty: skip the measure and say so.

## What counts, and what does not

| Left out or counted | Rule | Checked |
|---|---|---|
| **A package's tests count for that package's statements only** | No `-coverpkg=./...`. With it, a package's tests also count toward every other package, so a handler test "covers" the domain and the number stops saying whether the domain has tests | `internal/goldentest/golden.go`, a package with no test of its own: `0.0%` by default, `75.0%` with `-coverpkg=./...`, from the `orders` tests that call it |
| **The integration lane never counts** | No `-tags integration`; those tests prove the SQL and the transaction, and the unit floor measures logic | By construction: the tagged files are not compiled |
| **A new file with no test** | Counted at `0.0%`, not missing: the profile lists every statement of a package the run builds, with count `0`, even a package with no test file | `internal/goldentest/golden.go` (a package with no test file) is in `cover.out` with count `0` |
| **Excluded by name, and each named in the report** | Generated files (`*.gen.go`, sqlc output), `cmd/<app>/main.go`, the config struct, DTOs, and test-support packages (`orderstest`, `goldentest`) | The matrix in `SKILL.md` says not to test them |
| **A running binary** | `go build -cover`, then `GOCOVERDIR=dir ./app`, then `go tool covdata textfmt -i=dir -o profile.txt`, is how a driven service is measured (Go 1.20+, `go.dev/doc/build-cover`). It is a different measure, from the `qa-api-dotnet` run, and never the floor | Documentation only |

Never reach the floor by lowering the number, by a `//go:build ignore` on code with behaviour, or by a test with no assertion; the mutation tool in `SKILL.md` is how a hollow test is found.

## Finding what is missing

```bash
awk 'NR>1 && $NF==0' changed.out
go tool cover -html=changed.out -o changed.html
```

The `awk` line lists the blocks no test ran: `file:startLine.col,endLine.col statements 0`. The HTML paints them red. Each listed block is a test to write, from the list of statements and decisions made before the tests (step 2 of the generation steps). Below the floor, write those tests and measure again.

## Reporting

One line: `Coverage (statements): 94.1% over internal/orders/{quantity,order,sku}.go; left out: orderstest, goldentest (test support)`. In a plan, the `Gate:` line runs the three commands over the files the task and the tasks above it touched, and the last runnable task runs them over the plan.
