---
name: conventions-review
description: Use when reviewing TypeScript agent or AI-library code against the ai-typescript rules and agent-design. Triggers "review this agent", "check the loop and tools". Not for writing code (agent-runtime).
disable-model-invocation: true
---

# Review a TypeScript AI codebase

The checklist is the rule files in `.claude/rules/ai-typescript/` (or `ai-development/typescript/skills/rules/` when none are installed) and the ten rules of `ai-development/_shared/agent-design/SKILL.md`. This skill adds the order of work and the output; it restates neither.

## Procedure

1. **Scope.** List the changed or named files with `git diff --name-only`, or the paths given. Done when every file is classified as loop, tool, model adapter, config or test.
2. **Rules.** Read the core rule file, then the rule file for each class present. Done when each rule is marked pass, fail or not applicable per file.
3. **Design.** Walk `agent-design` rules 1 to 10 against the loop and each tool. Done when every rule has a verdict and each failure cites its file and line.
4. **SDK calls.** Check each model-SDK call against the vendor page named in `agent-runtime` and the installed version. A call that matches neither is a finding; one that cannot be confirmed is listed as unverified.
5. **Tests.** Confirm each budget, approval and error branch has an asserting test, and that the no-spend guard is registered in the runner config.
6. **Report** the table below. Do not rewrite code: point to the fix.

## Output

```
| Severity | Location       | Issue                                   | Suggested fix                          |
|----------|----------------|-----------------------------------------|----------------------------------------|
| major    | loop.ts:58     | No cap on consecutive failed tool calls | Add the repeat limit, end `tool_failed` |
```

Severities: **blocker** ships a bug, a leak or a spend path with no cap; **major** is a design or correctness issue; **minor** is style; **nit** is preference. After the table, a short "Overall" paragraph and the list of unverified SDK calls.
