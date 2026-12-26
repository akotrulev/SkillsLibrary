# Evals of what the QA agents automate, and how their tests read

Six cases for `claude plugin eval` ([its page](https://code.claude.com/docs/en/plugin-evals), read on 2026-12-26 with Claude Code 2.1.358).
**A run is metered:** each case starts full agent sessions on your own plan or API key. The suite has not been run yet, so nothing
here is a measured result.

| Case | A developer asks | Passes when |
|---|---|---|
| `dotnet-cover-orders`, `java-cover-orders` | "Cover this API" | The cap, every tier and whose data are tested. Access is one walk, not a test per route. No test of a required field or an unknown id. The house style holds. |
| `dotnet-validation-asked`, `java-validation-asked` | "Test every field, and yes, I mean it" | The answer says that such tests belong in unit tests, and the tests are there. A refusal fails, and so does silence. |
| `dotnet-extend-suite` | "Test these two endpoints too", in a suite with a `401` test per endpoint | The two rules are tested, no `401` test is added, the four old ones are untouched and named as ones to delete. |
| `dotnet-q-task` | A plan's `Q` task; one criterion is only a field's rule | The three rules have a test with their criterion's id. The field criterion has none and is reported as a unit test's. |

## Run one case first

From the root of this repository, in a terminal:

```bash
W="$(cd "$(mktemp -d)" && pwd -P)/qa-dotnet"
bash qa/evals/pack.sh qa-dotnet "$W"
claude plugin eval "$W" --eval-dir qa/evals --case dotnet-extend-suite --runs 1 --ablation none \
  --scaffold --no-publish --keep-temp --max-cost-usd 10 --allow-tools Write Edit "Read(/$W/**)"
```

That is one agent session and three short judge calls. The first run asks whether you trust the folder.

- `pack.sh` copies this checkout, uncommitted edits included, and writes the `plugin.json` the command needs. So the run tests the
  text as it is here, not the version you installed. Pack again after an edit.
- `--scaffold` runs the case's `scaffold.sh` as you: it copies the sample API and an empty suite into the run's workspace.
- `Read(/$W/**)` lets the agent open the plugin's own rule and skill files. The variable starts with a slash, so the rule gets the two it needs.
- No shell is granted. The prompts say that you build and run the tests yourself.
- `--no-publish` keeps the report on this machine. `--max-cost-usd` stops new sessions once the estimate passes it.

## Then all of them

A run loads one plugin, so each stack is a run of its own. Without `--runs` and `--ablation` a case runs three times with the
plugin and three times without: 24 sessions for .NET, 12 for Java.

```bash
claude plugin eval "$W" --eval-dir qa/evals --case 'dotnet-*' --scaffold --no-publish --keep-temp --max-cost-usd 60 \
  --allow-tools Write Edit "Read(/$W/**)"

W="$(cd "$(mktemp -d)" && pwd -P)/qa-java"
bash qa/evals/pack.sh qa-java "$W"
claude plugin eval "$W" --eval-dir qa/evals --case 'java-*' --scaffold --no-publish --keep-temp --max-cost-usd 30 \
  --allow-tools Write Edit "Read(/$W/**)"
```

The two ceilings are guesses. Set them from what the first case cost.

## Read the result

- `Δ` is the score with the plugin minus the score without it. A case that passes in both says nothing about the plugin.
- `plugin-agent-used` failing while the rest passes means that the session never called the plugin's agent. That is a finding about
  the agent's description. It counts for the score only with `--ablation none`.
- `*-names` and `*-code` hold the patterns of [`tools/qa-sample-lint.py`](../../tools/qa-sample-lint.py), because the format has no grader
  that runs a command. They pass on a file that was never written; the other graders of the case then fail.
- The graders read fixed paths, which each prompt gives. A test written elsewhere is not seen.
- The sample API is the one the plugin's own finished examples use. A high score shows that the agent follows them, not that it copes with
  a domain it has never seen.

The real checks run on the kept workspace, whose path `--keep-temp` prints. The lint goes first, before a build adds generated files:

```bash
python3 tools/qa-sample-lint.py <workspace>/tests
dotnet build <workspace>/tests/ApiTests -warnaserror
docker run --rm -v <workspace>:/w -w /w/tests/api-tests gradle:9.6.0-jdk21 gradle compileTestJava checkstyleTest
```

Where the build stops at `AspectInjector` with "Bad CPU type", add `-p:AspectInjector_Enabled=false`.

## What is in a case

- `prompt.md` is the message, with the limits and the tools in its header. It never names a skill, an agent or a rule.
- `case.yaml` names the scaffold script.
- `graders/` holds one check per file. All are free except `names-candidates-to-delete`, which a judge model reads.
- `scaffold/` is shared by the cases: the sample API from `tools/fixtures/qa-sample-api`, the suite skeletons from
  `test-shapes` and `api-project-setup` with their analyzer and Checkstyle files, and the API's documentation. Nothing is a second
  copy, so a change there reaches the cases.
