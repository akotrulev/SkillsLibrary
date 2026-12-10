---
name: conventions-review
description: Use when reviewing Rust code for production panics, needless clones, locks across .await or blocking the runtime. Triggers "review this Rust module". Not for explanations (patterns).
disable-model-invocation: true
---

# Rust — Reviewer

Reviews Rust code against the be-rust rule files and produces a findings table. It does **not** rewrite: it points to the fix and hands off to the skill that owns the recipe. Loads `backend/_shared/code-review` for pattern-stacking and architecture-altitude concerns.

## The checklist is the rule file

Every check, and the severity it reports, lives in one place: the be-rust rule files `rust.md` (core), `rust-persistence.md`, `rust-api.md`, `rust-jobs.md`, `rust-contracts.md`, `rust-tests.md` and `cargo.md`.

1. **The project's copies first**: `.claude/rules/be-rust/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `backend/rust/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/be-rust:rules` installs them.

Read `rust.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. **Read `rust-tests.md` too whenever a file under review holds a `#[cfg(test)]` module**: inline tests match no test glob. A rule loaded on its own by the session is not enough: a review needs every file that applies, not just the ones the session happened to open. Never review from memory of the rules, and never add a check the file does not contain; propose it as a rule change instead.

## Version policy

Detect the toolchain, `edition` and `rust-version`, and the tokio / axum / sqlx versions in `Cargo.lock` first. Do not flag a 2021-edition crate for lacking a 2024-only form, or an API newer than its `rust-version`. The rule file's "the codebase wins" line applies: a convention the project follows consistently is not a finding.

## Procedure

1. **Fix the diff's base**: the branch the change will merge into, fetched fresh (`git merge-base HEAD origin/<target>`). A stale base produces findings for code the change did not write. Read a diff over ~400 changed lines commit by commit.
2. **Let the tools find what tools find.** Run `cargo fmt --check`, `cargo clippy --all-targets --all-features -- -D warnings` and the tests before reading a line. A clippy finding is reported by its lint name, grouped with a count rather than one row each; the review's value is what clippy cannot see.
3. Read the rule files, then each changed file end to end.
4. Walk the rules in this order: Panics and errors, Async on tokio, authorization and row ownership, persistence, secrets and `unsafe`, then the rest. Most blockers live there.
5. Per finding: file and line, the rule broken, a one-sentence fix naming the skill section that holds the recipe. The severity is the tag on the rule, never a new judgment.
6. **Verify each finding before reporting it**: re-read the code path that proves it (the caller, the route registration, the query actually sent), or drop it. A finding you could not confirm goes under `Not verified:` with what would settle it, never into the table.
7. Do not rewrite. Hand off below.

## Output format

```
| Severity | Location                   | Issue                                                              | Suggested fix                                                      |
|----------|----------------------------|--------------------------------------------------------------------|--------------------------------------------------------------------|
| blocker  | src/orders/http.rs:41      | `MutexGuard` from `state.cache.lock()` held across `repo.save(..).await` | Copy the value out and drop the guard first (`async-concurrency` → Locks) |
| major    | src/orders/domain.rs:18    | `qty * unit_price` on request input wraps in release               | `checked_mul` returning `PlaceOrderError::TotalOverflow`           |
| major    | src/orders/store.rs:52     | Query inside a loop over orders (N+1)                              | One `= ANY($1)` query, grouped in memory (`database-code` → N+1)   |
| minor    | src/orders/domain.rs:7     | `fn total(lines: &Vec<Line>)`                                      | Take `&[Line]`                                                     |
```

Blockers first. Then, one line each:

```
Verified: <what was checked, e.g. clippy and tests at <sha>; or none>
Not verified: <findings or areas left unconfirmed, and what would settle each; or none>
Rules: project .claude/rules/be-rust/ | plugin copy (not installed)
```

A blocker is the only finding that stops the change; a major is fixed unless the author states why not; a minor or nit becomes a follow-up. Group findings when there are more than eight.
