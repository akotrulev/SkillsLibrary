# Risk hotspots — choosing what to test first

Read this when a change lands in, or a test backlog is being planned for, **existing code with thin coverage**, and the question is where a test buys the most. The coverage floor scopes to the code a change wrote; this ranks the code around it.

## CRAP

The CRAP score (Change Risk Anti-Patterns) combines a function's cyclomatic complexity with how little of it the tests cover:

```
CRAP(f) = comp(f)² × (1 − cov(f))³ + comp(f)
```

`comp(f)` is the function's cyclomatic complexity and `cov(f)` its coverage as a fraction. Fully covered, CRAP equals the complexity; uncovered, it is complexity² + complexity. A function of complexity 10 scores 110 uncovered, 23 at 50% and 10 at 100%. Only two things lower it: tests, or splitting the function. In Go `cov` is **statement** coverage, the figure `go tool cover -func` prints per function.

## Producing the list

Complexity comes from the `gocyclo` linter inside `golangci-lint` (the project's own tool; no second binary), run once with a config that reports every function. The config is a scratch file, never committed:

```yaml
version: "2"
linters:
  default: none
  enable:
    - gocyclo
  settings:
    gocyclo:
      min-complexity: 1
```

```bash
golangci-lint run --config /tmp/gocyclo-all.yml --path-mode abs --output.text.print-issued-lines=false \
  --max-issues-per-linter=0 --max-same-issues=0 ./... \
  | sed -nE "s|^$PWD/([^:]+):([0-9]+):[0-9]+: cyclomatic complexity ([0-9]+) of func.*|\1:\2 \3|p" > complexity.txt

go test -covermode=atomic -coverprofile=cover.out ./...
go tool cover -func=cover.out | grep -v '^total:' | awk -v mod="$(go list -m)/" '
  NR==FNR { c[$1] = $2; next }
  { key = $1; sub(mod, "", key); sub(/:$/, "", key); pct = $NF; sub(/%/, "", pct)
    n = (key in c) ? c[key] : 1; p = pct / 100
    printf "%.1f\t%d\t%s\t%s\t%s\n", n * n * (1 - p) ^ 3 + n, n, pct, key, $2 }' complexity.txt - | sort -rn | head -15
```

The columns are CRAP, complexity, coverage %, `file:line` and the function. `gocyclo` does not report a function whose complexity is 1, so a function missing from `complexity.txt` scores its complexity, 1, and never ranks. Checked on the scratch module with its tests for `internal/orders` removed (`golangci/golangci-lint:v2.16.0` and `golang:1.27`, 2026-12-17):

```text
90.0	9	0.0	internal/orders/sku.go:27	isSKU
20.0	4	0.0	internal/orders/order.go:42	NewOrder
12.0	3	0.0	internal/orders/service.go:26	Place
12.0	3	0.0	internal/orders/quantity.go:14	NewQuantity
6.3	6	80.0	internal/inventory/client.go:49	fetch
```

`gocyclo` counts `&&` and `||`; `go tool cover` does not look inside them, so a function whose complexity comes from a long condition can show 100% coverage and still have operands no test reached.

## Reading the list

| Hotspot | Action |
|---|---|
| High CRAP, high complexity, near-zero coverage | **Test first.** Write characterization tests that pin today's behaviour (a golden file fits a large output), then refactor under them; `engineering:untested-code` is the procedure |
| High complexity, already well covered | Its CRAP is near its complexity: a refactoring candidate, not a testing one. Split it when it is next changed |
| High CRAP on code the matrix says not to unit-test (a store method, a `main`) | Not a unit-test target: route it to the integration lane, or move the logic out to where a unit test reaches it |
| Generated code, `cmd/<app>/main.go` | Leave it out of the list; never test it to lower a number |

Rank by CRAP, take the top of the list that the change touches or that the next piece of work will touch, and stop. This is a way to spend test effort where change risk is highest. The score is never a gate, and a test written only to lower it is the same hollow test the coverage floor forbids.
