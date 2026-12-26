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
