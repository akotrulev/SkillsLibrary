# Building from the backlog

What `qa-ui-<stack>` and `qa-api-<stack>` do with a saved `docs/test-plans/e2e-backlog.md`. The backlog's statuses, card form and steps are in `../SKILL.md`.

- **Take rows from the top** of the queue at the agent's own level, skipping every row whose status is not `queued`. A run takes the walking skeleton alone while the suite has no green smoke test; after that the next rows of one tier, five unless the user gave a count. It stops early at a row that needs the user.
- **A journey row is built from its card.** Write the card's row of the scenario × oracle table (`api-test-author/writer/references/generation-checks.md` in the stack's skills) before any code: the business effect is the UI-state and data oracle, *Must not happen* the negative oracle. A row with no card gets its card first, by step 8 of `../SKILL.md`, and its `#observed` effects are confirmed by its step 9.
- **A `needs-cases` row waits** for its test-case suite; the agent names it in its report and takes the next row.
- **The route-walk row needs no card**: it is built from the OpenAPI document and the roles, one test per kind of caller (`test-shapes`).
- **A UI journey test takes the stack's journey shape** (.NET: `qa/dotnet/skills/ui-test-author/playwright/references/journey-tests.md`).
- **After each row**: the test is green alone, carries its area tag and its one tier tag (`qa/manual/suite-tiers`), and the row's status becomes `built <file:line>`. A product defect found on the way goes to `bug-report-writer` and the row becomes `blocked: <defect id>`; the test is never relaxed to pass.
- **The backlog is revised in place** when a journey is added, removed or re-scored: ids stay, a new row takes the next free id, and the queue is re-ordered.
