# Putting a feature on hold, and resuming it

The user can stop at any round ("put this on hold", "park it").

- **Write the draft.** The answers, defaults and engineering calls so far go into the spec draft at its `docs/specs/` path, with `**Status:** on hold` in the header and the open question that stopped it.
- **In SYSTEM mode, run the on-hold half of the system plan's `## Close-out — every feature`:** the dated `**On hold (YYYY-MM-DD):** <reason> — spec draft <path>` line on the feature's task block, the open question written into the system plan's `## Open questions`, its `State` set to `on hold`, the `**Status:**` line rewritten, the prompt block kept, everything committed together, and, under a queue, the closing line `PLAN_QUEUE: BLOCKED F<n> on hold: <reason>`.
- **In NEW mode,** commit the draft and say where it is.
- **Resuming.** Running the prompt again, or naming the draft, resumes from it. A feature task block carrying `**On hold (…)**` names the draft: read it, mark every decision it settled as answered or taken, and resume from its open question.

Done when the draft is committed and, in SYSTEM mode, every on-hold close-out step has run.
