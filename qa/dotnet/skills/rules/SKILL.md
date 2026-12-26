---
name: rules
description: Use when installing or updating the qa-dotnet test standards in .claude/rules/qa-dotnet/. Triggers "install the .NET QA rules", "set up this project". Not for reviewing tests (ui-tests-review).
argument-hint: "[replace | keep | beside]"
---

# Install the qa-dotnet rules

Plugins cannot ship Claude Code rules, so this skill copies them into the project. Each rule file carries `paths:` frontmatter, and Claude Code loads it only once the session reads or edits a matching file.

The defaults match the project names the qa-dotnet scaffolds create. They deliberately leave out unit-test projects (`*.Tests`, `*.UnitTests`), which belong to the backend plugin's own test rules, and Razor or Blazor `Pages/`, which are application code.

The source folder is `${CLAUDE_SKILL_DIR}`. The target is `<root>/.claude/rules/qa-dotnet/`.

## Run by a model

A model runs this skill itself, as `qa-dotnet:rules`, when it is asked to set up a project or to install or update the rules, and when it finds this plugin enabled in a project that has no `.claude/rules/qa-dotnet/`. One argument answers the differing-file question below for every file in advance: `replace`, `keep` or `beside`.

Where a step needs the user's answer and nobody is there to give it (a queued plan task, a subagent, a headless run) and no argument settles it, take the choice that changes nothing of theirs and list it under `Waiting for the user:` in the report.

## Procedure

1. **Find the project root**: `git rev-parse --show-toplevel`, or the working directory when it is not a git repo.
2. **List the source**: every `*.md` in `${CLAUDE_SKILL_DIR}` except `SKILL.md`. If the list is empty, stop and say so; never write a rule from memory.
3. **Copy each file** that is missing from the target: `mkdir -p <root>/.claude/rules/qa-dotnet` and `cp` it byte for byte. Done when every source file is in the target.
4. **For each file already present**, `cmp` it with the source.
   - Identical: up to date.
   - Different: the team may have edited it. Show `diff -u <target> <source>` and ask: **replace** with the plugin's copy, **keep** theirs, or **write the plugin's copy beside it** as `<name>.plugin` to merge by hand. Never overwrite without that answer or a `replace` argument.

   With nobody to ask and no argument, write the plugin's copy beside it. Done when each file already present is up to date, replaced, kept or written beside as `<name>.plugin`.
5. **Fit the paths to where the suites live.** C# is shared with the backend and Blazor plugins, so the defaults follow project names, not the extension. Find the automation projects: `git grep -l -E 'Include="(Microsoft\.Playwright|RestSharp|Reqnroll|Appium\.WebDriver|FlaUI\.UIA3|Selenium\.WebDriver|NBomber|Testcontainers|Microsoft\.AspNetCore\.Mvc\.Testing)' -- '*.csproj' 'Directory.Packages.props'`. A project referencing only NUnit/xUnit plus a mocking library is a unit-test project: leave it out. For each automation project whose folder no default glob matches, propose `"<dir>/**/*.cs"` for `automation.md` plus the discipline file its packages name (RestSharp or `Mvc.Testing` → `api.md`, Playwright or Selenium → `web-ui.md`, Appium → `mobile-ui.md` (a project whose Appium or FlaUI target is a desktop app → `desktop-tests.md`), each of those three plus `page-objects.md`, Reqnroll → `bdd.md`, NBomber → `performance.md` and not `automation.md`), and `"<dir>/**/*.csproj"` for `suite-config.md`. Then look for the families the folder names miss: page objects (`git grep -l -E ':\s*(PageBase|BasePage|BaseAppiumPage|BaseWindow)\b' -- '*.cs'`), bindings (`git grep -l '\[Binding\]' -- '*.cs'`), builders (`git grep -l -E 'class \w+(Builder|Mother)\b' -- '*.cs'` within the suites) and probes (`git grep -l -E 'Respawner|NpgsqlConnection|SqlConnection|QueryAsync<' -- '*.cs'` within the suites). Add the directory globs to the installed copies with the user's agreement; never widen a glob to `**/*.cs`. **Analyzer config**: `git ls-files -- '*.editorconfig' '*.globalconfig' '*Directory.Build.props' '*BannedSymbols*.txt'`. `analyzers.md` matches `.editorconfig`, `Directory.Build.props` and `BannedSymbols*.txt` at any depth; propose a glob only for a `.globalconfig` that holds the analyzer severities. With nobody to ask, change no path and list each proposed glob under `Waiting for the user:` in the report. Done when every file each command lists is matched by an installed glob, or a glob is proposed for it.
6. **Check it will be committed**: `git check-ignore -q <root>/.claude/rules/qa-dotnet/automation.md`. If it is ignored, say so; the rules then apply on this machine only.
7. **Check for conflicts**: read the project's `CLAUDE.md` (root and `.claude/`) for test rules that contradict these files, and any other folder in `.claude/rules/` whose globs also match the suites (a backend plugin's test rules); list each contradiction. A written contradiction is the user's to settle. Done when each contradiction is listed, or the report says none.
8. **Report lint gaps.** Read the `## Enforced by the build` table in `<root>/.claude/rules/qa-dotnet/analyzers.md`, then the project's `.editorconfig`, `.globalconfig`, `Directory.Build.props` and every `BannedSymbols*.txt`. A row is enforced when its id is set to `error` (or its setting is present) and, for the `RS0030` row, each symbol it names is in a banned-symbols file the suite project references. The explicit-types row needs `EnforceCodeStyleInBuild` as well; the StyleCop row needs the package and `TreatWarningsAsErrors`. List every other row under `Not enforced by the build:` with its id and house rule. Never edit the project's config: the user, or a stack agent they ask, turns the rule on. Done when each table row is enforced or listed.

## Report

```
qa-dotnet rules: <file>: installed | up to date | replaced | kept | written as .plugin   (one line per file)
Path: <root>/.claude/rules/qa-dotnet/
Suites found: <dir> (<packages>) — covered | widened with <globs>   (one line per suite)
Committed: yes | ignored by git
Conflicts: none | <one line each>
Not enforced by the build: none | <id: house rule>   (one line per row)
Waiting for the user: none | <one line each: the file or path change, and the question>
```

Then tell the user to commit the folder, and that a rule shows in `/memory` once the session has read a matching file.

## When to use

- Installing or updating the rules.

## When NOT to use

- Writing code: the rule files apply themselves.
