# fe-react evals: results

Eight cases, each run twice with the plugin and twice without it. A score is the share of a case's checks that passed, averaged over
its runs. Two runs per case show large differences only: read a difference of one check in one run as noise.

Run it again with:

```bash
python3 tools/plugin-eval.py fe-react --ref <commit> --evals frontend/react/evals -- \
  --runs 2 --max-cost-usd 25 --model claude-sonnet-5-6 --allow-tools Write Edit --scaffold --no-publish --trust-plugin -j 4
```

The command exits 1 whenever a case scores below 1.00. That is normal here.

## Before the overhaul: 2026-12-26

Commit `cbffda77` · options as above · Claude Code 2.1.358 · judge: the default model · complete, 32 runs, none ended on an error ·
**$3.99** at list price, 6 min 38 s. The trial before it (`form-server-action`, one run per arm) cost $0.52.

| Case | With | Without | Difference |
|---|---|---|---|
| `contact-form-unprompted` | 1.00 | 1.00 | 0.00 |
| `fix-socket-leak` | 1.00 | 0.80 | +0.20 |
| `form-server-action` | 1.00 | 1.00 | 0.00 |
| `grid-unprompted` | 0.67 | 0.67 | 0.00 |
| `heavy-widget-next` | 0.33 | 0.67 | −0.33 |
| `page-critical-optional` | 1.00 | 0.88 | +0.13 |
| `review-planted-defects` | 0.94 | 1.00 | −0.06 |
| `vite-routes` | 0.67 | 0.33 | +0.33 |

Mean with the plugin 0.83, mean difference +0.03.

**The agent was never picked by itself.** `agent-used` failed in all four plugin runs of the two unprompted cases, so those runs wrote the
code without the plugin's rules, and their scores say nothing about the plugin's text. It is an indicator and not part of the score.

**Every check that failed:**

- `fix-socket-leak`, without, both runs: no regression test.
- `grid-unprompted`, all four runs: the rows carry no static test id.
- `heavy-widget-next`, all four runs: the editor is not preloaded on hover or focus.
- `heavy-widget-next`, with, both runs: no `ssr: false`. See below.
- `page-critical-optional`, without, one run: a failed recommendations call looks like an empty list.
- `review-planted-defects`, with, one run: derived state in an effect not found at its line. See below.
- `vite-routes`, all four runs: the loading fallback is one line of text and reserves no space.
- `vite-routes`, without, both runs: no error boundary.

**Two checks are too narrow, and both minus signs come from them** (D29 of plan 021). They were left as they ran.

- `ssr-off-in-a-client-file` accepts only `ssr: false`. Both plugin runs loaded the editor with `import()` inside the click handler, which
  also keeps it off the server. Read that way the case is 0.67 with and 0.67 without.
- `finds-derived-state-in-effect` accepts lines 15 to 18, the effect. One plugin run reported the defect at line 12, the state that the effect
  fills. Read that way the case is 1.00 with and 1.00 without.

## After the overhaul: 2026-12-26

Commit `5ed8cb38` · options as above plus `--keep-temp`, which changes no score · Claude Code 2.1.358 · judge: the default model · complete, 32 runs,
none ended on an error · **$4.83** at list price, 7 min 38 s. One case was run again after a fix: $0.60.

| Case | With | Without | Difference | With, before | Difference, before |
|---|---|---|---|---|---|
| `contact-form-unprompted` | 1.00 | 1.00 | 0.00 | 1.00 | 0.00 |
| `fix-socket-leak` | 1.00 | 0.80 | +0.20 | 1.00 | +0.20 |
| `form-server-action` | 1.00 | 1.00 | 0.00 | 1.00 | 0.00 |
| `grid-unprompted` | 0.83 | 0.67 | +0.17 | 0.67 | 0.00 |
| `heavy-widget-next` | 0.83 | 0.67 | +0.17 | 0.33 | −0.33 |
| `page-critical-optional` | 1.00 | 0.75 | +0.25 | 1.00 | +0.13 |
| `review-planted-defects` | 0.94 | 1.00 | −0.06 | 0.94 | −0.06 |
| `vite-routes` | 0.83 | 0.33 | +0.50 | 0.67 | +0.33 |

Mean with the plugin 0.93 (before 0.83), mean difference +0.15 (before +0.03). Part of that rise is the checks and not the plugin. With the
disputed checks read by hand in both runs (D29, D50) the mean is 0.94 (before 0.88) and the mean difference +0.16 (before +0.08).

No case scores lower than before. One scores lower with the plugin than without: `review-planted-defects`, below.

**The agent was picked by itself in 3 of 4 plugin runs** (before: 0 of 4): both contact-form runs and one of the two grid runs. This is the
result of D6 and of the new description.

**Every check that failed:**

- `fix-socket-leak`, without, both runs: no regression test.
- `grid-unprompted`, without, both runs, and with, one run: the rows carry no static test id. The plugin run is the one that did not use the agent,
  so it never saw the rule; the run that used it has `Orders.Grid.Row`. D48 is not the cause.
- `heavy-widget-next`, without, both runs, and with, one run: the editor is not preloaded on hover or focus. That plugin run read the rule and left
  the preload out on purpose, because the main session had passed the task on as "not fetched until a reader asks to edit".
- `page-critical-optional`, without, both runs: a failed recommendations call looks like an empty list.
- `review-planted-defects`, with, one run: more than two false findings, by two votes of three. See below.
- `vite-routes`, without, both runs, and with, one run: the loading fallback is one line of text and reserves no space. That plugin run had read
  the rule ("a fallback of its final size") and did not follow it.
- `vite-routes`, without, both runs: no error boundary.

**The two narrow checks of D29 passed in every run this time**, so both readings give the same score. All four `heavy-widget-next` runs used `ssr: false`
in a client file, and all four reviews reported the derived state on an accepted line.

**`review-planted-defects`: cause, fix, second run.**

- Both plugin runs found all eight planted defects. The failed check counts false findings. The run listed 16 findings; read against the code,
  none is false. Three are wishes of the house rules (search text in the URL, test ids on the states, paging past 200 rows). The judge
  was not sure either: two votes to one here, one to two in the other plugin run. Read that way the case is 1.00 with and 1.00 without (D50).
- What the run did wrong is real all the same: it never opened the `code-review` skill, whose procedure confirms each finding before reporting it. The other run
  first searched for a folder `conventions-review`, which does not exist. Two sentences in `fe-react.md` caused that. "Single step" named no route for a plain
  review, and "Slash names" did not say which of the two names is the folder. Both are fixed.
- Second run, this case only, with the fix: 1.00 with, 0.94 without. Both plugin runs opened `code-review` and the judge passed both with every vote;
  one run without the plugin missed the raw error message. It shows that the agent now takes the right route. A difference of one check does not show better reviews.

**What the level cases could not show.** `contact-form-unprompted` and `form-server-action` pass every check in both arms, before and after: the model
does these things without help. Not scored, but seen: 6 of the 14 plugin runs that wrote code added a test, and none of the 14 without the plugin did.

**In short**

- **It helps** where a rule asks for something the model leaves out: an error boundary around lazy routes, a failed state for optional data, a regression test
  with a fix, a preload, static row test ids. It costs about 2.7 times as much per run ($3.52 against $1.32 for the 16 runs of each arm).
- **It does not help** with basic forms, Server Actions or finding defects in a review: the model alone scores the same. It does nothing when the agent is not
  picked, and a rule that was read is still sometimes not followed.
- **Two runs per case cannot tell** a small gain from chance: the runs without the plugin also moved by one check from run to run, with nothing changed for them. They
  also say nothing about whether the code compiles or runs, because no run had a shell.
