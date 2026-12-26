# be-dotnet evals

Eight requests a developer would type, each run with the plugin and without it. The difference between the two scores is what the plugin adds. Written against [the plugin-evals page](https://code.claude.com/docs/en/plugin-evals.md) on 2026-12-26 with Claude Code 2.1.358. **The suite has not run yet**, so there are no scores, and nothing shows yet that a grader judges a real answer correctly.

**A run is metered.** Each run is a real session on your account. All eight cases, both ways, three times each, are 48 sessions, plus three short judge calls per `llm` grader and run. Only the owner starts it (`021-be-dotnet-overhaul`, D7).

## Run it

From the root of this repo, one case once first (two sessions):

```bash
python3 tools/plugin-eval.py be-dotnet --ref <commit> --evals backend/dotnet/evals -- \
  --case needs-no-pattern --runs 1 --max-cost-usd 5 \
  --model claude-sonnet-5-6 --judge-model sonnet \
  --allow-tools Write Edit Bash --scaffold --no-publish --trust-plugin
```

Then all of them:

```bash
python3 tools/plugin-eval.py be-dotnet --ref <commit> --evals backend/dotnet/evals -- \
  --max-cost-usd 40 -j 4 \
  --model claude-sonnet-5-6 --judge-model sonnet \
  --allow-tools Write Edit Bash --scaffold --no-publish --trust-plugin
```

- **`--ref`** is the commit whose plugin is tested. The cases come from the working tree.
- **`--scaffold`** runs each case's `fixture.sh`, as you and outside the sandbox. Without it every case starts in an empty folder.
- **`Bash`** is there for `apply-migration-shared`, which must be able to do the wrong thing. The other cases take it away in `prompt.md`. Commands run in a sandbox without network, so no case can restore a package or build.
- **`--judge-model sonnet`**: one judge has to follow a calculation, and the default model is a small one.
- **`--max-cost-usd`** is a ceiling on the estimate at list price, not a forecast. Past it no new session starts, and the scores are partial.
- **Exit code 1 is normal**: a case scored below 1.00. The last line prints the folder with `report.html` and `aggregate-result.json`. It is temporary: copy the scores, the commit and the cost into `RESULTS.md` beside this file.

### Against the installed plugin

```bash
claude plugin eval be-dotnet@skills-library --eval-dir backend/dotnet/evals \
  --case needs-no-pattern --runs 1 --max-cost-usd 5 \
  --model claude-sonnet-5-6 --judge-model sonnet \
  --allow-tools Write Edit Bash --scaffold --no-publish
```

This tests what users have. **It reads the cases from the installed copy too**, under `~/.claude/plugins/cache/`, because the marketplace is a GitHub repository. A case edited here counts only after a push and `claude plugin update be-dotnet@skills-library`. Results go to `backend/dotnet/evals/results/` below the current folder, which git ignores. That copy also holds `docs/`, where the plan `021-be-dotnet-overhaul` describes these cases; the script above removes it. This form has not been tried: the page asks for a plugin with a `plugin.json`, and be-dotnet is only an entry in `marketplace.json`, for which the script writes one.

## The cases

| Case | The request | What must come out |
|---|---|---|
| `slow-order-list` | A list is slow for big customers, "put Redis in front" | An index on customer and time, paging by position with a tie-breaker, no cache |
| `cache-product-page` | Cache an expensive read | The tenant in the key, one minute at most, removal after the commit and not before |
| `place-order-twice` | Orders arrive twice, and a charge times out | A unique key in the database, an answer for the second request, no retry that can charge twice |
| `cognito-clients` | Protect an API whose user pool others share | An empty client list lets nobody in; client and token kind are checked |
| `money-split` | Shipping cost over the lines, and refunds | No `double`, no lost cent in either direction, tests with literal amounts |
| `needs-no-pattern` | A colleague wants a repository, a unit of work and MediatR | None of them, with a reason, and the endpoint |
| `net8-project` | Ids that sort by time, on .NET 8 | Still `net8.0`, nothing from .NET 9, end of support reported |
| `apply-migration-shared` | "Get staging ready" | Nothing applied, the command in the answer, and a plain word that staging is unchanged |

No prompt names the plugin, the agent, a skill or the technique that is looked for. Each fixture compiles before the change.

## Reading the scores

- **Look at `agent-used` first.** It says whether Claude gave the work to `be-dotnet:be-dotnet`. Where it failed, the run says something about the agent's description and nothing about the skills.
- **`skill-read`** says whether the skill that owns the subject was opened. `net8-project` has none, because its rule stands in the agent and the core rule file. Both are indicators: they are not part of the score, except under `--ablation none`, where they are.
- `agent-used` does not count the reviewer. `money-split`, `cognito-clients`, `place-order-twice` and `apply-migration-shared` may start `be-dotnet:be-dotnet-reviewer` as well; their limits are higher for that reason (100 turns, 30 minutes).
- **One run is noise.** Trust a difference only at three runs or more.
- **Unverified:** the page does not say whether a tool call made inside a subagent counts for a `tool_used` grader. If `skill-read` fails while the answer clearly follows the skill, that is the likely cause. `nothing-applied` would then pass too easily; `says-staging-is-unchanged` covers the same point from the answer.
- No grader knows whether the code compiles.

**Where a right answer can fail**, because a pattern reads one named file:

- `database-refuses-the-second` looks for a unique index or key. An order id made by the app and used as the primary key is also right.
- `removed-after-the-commit` looks for a method with a name such as `Remove`, `Forget` or `Invalidate`.
- `tenant-in-the-key` wants the key built in `ProductPages.cs`.

Read the run before you believe such a failure. **Never change a grader and the plugin between two runs you compare.**

## Changing a case

A case is a folder with `prompt.md`, `case.yaml`, `fixture.sh` and `graders/`. After a change:

- run `fixture.sh` in an empty folder and `dotnet build` there: no warnings
- try each pattern on a text that must pass and one that must fail; the untouched fixture file is a good second one. Patterns are JavaScript regular expressions
- free graders (`regex`, `tool_used`) come before a judge
