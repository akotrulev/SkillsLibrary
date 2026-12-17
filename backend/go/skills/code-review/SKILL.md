---
name: conventions-review
description: Use when reviewing Go code for over-abstraction or goroutine, context, error or money defects. Triggers "review this Go service", "is this interface needed". Not for explanations (patterns).
disable-model-invocation: true
---

# Go — Reviewer

Reviews Go backend code against the be-go rule files and produces a findings table. It does **not** rewrite: it points to the fix and hands off to `pattern-writer`.

## The checklist is the rule file

Every check, and the severity it reports, lives in one place: the be-go rule files `go.md` (core), `go-api.md`, `go-persistence.md`, `go-contracts.md`, `go-jobs.md`, `go-money.md`, `go-tests.md`, `go-config.md` and `go-lint.md`.

1. **The project's copies first**: `.claude/rules/be-go/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `backend/go/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/be-go:rules` installs them.

Read `go.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. A file under review that no glob matches (a handler folder the installed globs miss) still gets `go.md`. A rule loaded on its own by the session is not enough: a review needs every file that applies, not just the ones the session happened to open. Never review from memory of the rules, and never add a check the file does not contain; propose it as a rule change instead. A generated file is reviewed only for "never edited by hand": regenerate it and diff.

## Version policy

Detect every reviewed module's `go` line and `toolchain` line first. Do not flag a `go 1.26` module for lacking a 1.27-only form (`httptest.NewTestServer`, `synctest.Sleep`, generic methods, the `uuid` package); do flag a `go 1.27` module that ignores one available to it, at the severity its rule carries. A `go` line below 1.26 is a finding in itself. The rule file's "the codebase wins" line applies: a convention the project follows consistently is not a finding.

## Procedure

1. **Fix the diff's base**: the branch the change will merge into, fetched fresh (`git merge-base HEAD origin/<target>`). A stale base produces findings for code the change did not write. Read a diff over ~400 changed lines commit by commit.
2. Read the rule files, then each changed file end to end.
3. Walk the rules in this order: error handling, goroutine ownership and `context`, authorization and row ownership, money, persistence, then the rest. Most blockers live there.
4. Per finding: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment.
5. **Verify each finding before reporting it**: re-read the code path that proves it (the caller, the goroutine's owner, the query actually sent, the generated type), or drop it. A finding you could not confirm goes under `Not verified:` with what would settle it, never into the table.
6. Do not rewrite. Hand off to `backend/go/skills/pattern-writer`.

## Output format

```
| Severity | Location                              | Issue                                                              | Suggested fix                                                          |
|----------|---------------------------------------|--------------------------------------------------------------------|------------------------------------------------------------------------|
| blocker  | internal/orders/handler.go:54         | `go notify(order)` in a handler: no owner, a panic ends the process | Give it an owner (`errgroup` or a worker with a `WaitGroup`) and a `recover` |
| blocker  | internal/ledger/queries/totals.sql:9  | `SUM(rate)` over a `numeric` column, cast to `bigint`              | `COALESCE(SUM(rate), 0)::numeric(18,6)`; scan into `decimal.Decimal`   |
| major    | internal/pricing/fee.go:33            | `amount / 100` hard-codes the scale and truncates                  | `Money.DivInt(n, mode)` with the currency's scale from `money`         |
| minor    | internal/orders/store.go:12           | `StoreInterface` beside `Store` lists every method                 | Delete it; the consumer declares the methods it calls                  |
```

Then, one line each:

```
Verified: <what was checked, e.g. go vet, golangci-lint and go test -race -shuffle=on at <sha>; or none>
Not verified: <findings or areas left unconfirmed, and what would settle each; or none>
Rules: project .claude/rules/be-go/ | plugin copy (not installed)
```

A blocker is the only finding that stops the change; a major is fixed unless the author states why not; a minor or nit becomes a follow-up. Group findings when there are more than eight.
