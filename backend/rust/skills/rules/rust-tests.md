---
paths:
  - "**/tests/**/*.rs"
  - "**/benches/**/*.rs"
  - "**/{tests,test_support,test_utils}.rs"
  - "**/*_{test,tests}.rs"
---

<!-- be-rust rules v3 (2026-12-10): tests. Installed by /be-rust:rules; edit to fit this project. -->

# Rust test standards

Severity tags as in the core Rust rules; the codebase wins where it consistently does otherwise. Inline `mod tests` too.

- Unit tests are in-process, in `mod tests` beside the code: no socket, real pool, `axum::serve`, container or wall clock. Router `oneshot` and `#[sqlx::test]` tests are integration, in `tests/`. *major*
- Names: `should_<outcome>_when_<condition>`. *minor*
- One condition per assertion: never `||` or `matches!(r, A | B)`. Assert the error variant, not its text; `Ok` asserts its value, not `is_ok()`. *major*
- No `if` / `for` / `match` driving assertions: use `#[rstest] #[case]`. No `?` in a test: `.expect("what was done")`. *major; minor for `?`*
- Both arms of every `Result`; every error variant reached. *major*
- No sleep to wait: `start_paused` and `advance`, or await the `JoinHandle` / `oneshot`. *major*
- Time, ids, config and randomness (seeded) are passed in; never `set_var`. *major*
- Never widen visibility for a test; an in-module test may see private items but asserts the return value or the effect on a fake, never a call on a collaborator the module owns. *major*
- Hand-written fakes before `mockall`; never mock a foreign type (`PgPool`, `reqwest::Client`); no call-order expectations unless it is the contract. *major; minor for order*
- No SQLite or mocked pool standing in for Postgres. *major*
- Tests are independent: no shared `static` or order dependence; no behaviour-changing `#[cfg(test)]` branch in production code. *major*
- `#[ignore]` names an issue; an `insta` snapshot is never the sole assertion on a business value, nor accepted blind. *minor*
- 4+ field test data comes from a builder; `proptest-regressions/` is committed. *minor*
- New code ships with unit tests covering ≥ 80% of the branches it wrote (`cargo +nightly llvm-cov --branch`; lines on stable), ≥ 90% for money, auth and deletion code; an unreachable branch is deleted. Only asserting tests count; no `#[coverage(off)]` on behaviour. *major*
- A new test is seen red (break the guarded line, or run it before the fix); a bug fix ships its regression test. *major*
- A fixed hot path keeps its benchmark (realistic sizes, `black_box`); CI gates on instruction counts, not wall clock. *minor*
