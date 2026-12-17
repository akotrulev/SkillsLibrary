---
name: rules
description: Use when installing or updating the be-go coding standards in .claude/rules/be-go/. Triggers "install the Go rules", "set up this project". Not for reviewing code (conventions-review).
argument-hint: "[replace | keep | beside]"
---

# Install the be-go rules

Plugins cannot ship Claude Code rules, so this skill copies them into the project. Each rule file carries `paths:` frontmatter, and Claude Code loads it only once the session reads or edits a matching file.

No other plugin writes Go: there is no `qa-go`, and the front ends are not Go. So `go.md` matches every `.go` file, generated ones included, and the one rule a generated file meets is "never edited by hand". The other files name Go folders and file names by default. Step 5 fits them to this project.

The source folder is `${CLAUDE_SKILL_DIR}`. The target is `<root>/.claude/rules/be-go/`.

## Run by a model

A model runs this skill itself, as `be-go:rules`, when it is asked to set up a project or to install or update the rules, and when it finds this plugin enabled in a project that has no `.claude/rules/be-go/`. One argument answers the differing-file question below for every file in advance: `replace`, `keep` or `beside`.

Where a step needs the user's answer and nobody is there to give it (a queued plan task, a subagent, a headless run) and no argument settles it, take the choice that changes nothing of theirs and list it under `Waiting for the user:` in the report.

## Procedure

1. **Find the project root**: `git rev-parse --show-toplevel`, or the working directory when it is not a git repo.
2. **List the source**: every `*.md` in `${CLAUDE_SKILL_DIR}` except `SKILL.md`. If the list is empty, stop and say so; never write a rule from memory.
3. **Copy each file** that is missing from the target: `mkdir -p <root>/.claude/rules/be-go` and `cp` it byte for byte. Done when every source file is in the target.
4. **For each file already present**, `cmp` it with the source.
   - Identical: up to date.
   - Different: the team may have edited it. Show `diff -u <target> <source>` and ask: **replace** with the plugin's copy, **keep** theirs, or **write the plugin's copy beside it** as `<name>.plugin` to merge by hand. Never overwrite without that answer or a `replace` argument.

   With nobody to ask and no argument, write the plugin's copy beside it. Done when each file already present is up to date, replaced, kept or written beside as `<name>.plugin`.
5. **Fit the paths to this project.** Find where the Go code really lives, then check each location against the installed globs:
   - **Modules**: `git ls-files -- '*go.mod'`. A repository with several modules gets each one's folder in the globs below.
   - **Entry points**: `git grep -l 'func main()' -- '*.go'`. `go.md` is never narrowed below `**/*.go`.
   - **Handlers** (`go-api.md`): `git grep -l -e 'chi\.' -e 'http.Handler' -- '*.go'`, plus the folder that holds the generated strict server's implementation.
   - **Persistence** (`go-persistence.md`): `git ls-files -- '*sqlc.yaml' '*/migrations/*.sql'`, and `git grep -l 'pgxpool' -- '*.go'` for the pool and the stores.
   - **Background work** (`go-jobs.md`): `git grep -l -e 'errgroup' -e 'time.NewTicker' -- '*.go'`.
   - **Money** (`go-money.md`): `git grep -l -e 'shopspring/decimal' -e '/internal/money' -- '*.go'`, and every file that computes an amount, a fee or a total, even when it imports neither.
   - **Contracts** (`go-contracts.md`): `git ls-files -- '*openapi*.y*ml' '*oapi-codegen*.y*ml' '*.gen.go'`, and the folder of every published event type.
   - **Config** (`go-config.md`): `git grep -l -e 'caarlos0/env' -e 'os.Getenv' -- '*.go'` and `git ls-files -- '*.env.example'`.
   - **Tests** (`go-tests.md`): `*_test.go` matches everywhere, integration files (`//go:build integration`) included.
   - **Lint config**: `git ls-files -- '*.golangci.y*ml'`. `go-lint.md` matches `.golangci.yml`, `.golangci.yaml` and `go.mod` at any depth.

   For each folder or file a default glob misses, propose a directory glob (for example `"services/orders/internal/**/*_handler.go"` for `go-api.md` when the module is `services/orders`) and add it to the installed copy with the user's agreement. With nobody to ask, change no path and list each proposed glob under `Waiting for the user:` in the report. Done when every file each command lists is matched by an installed glob, or a glob is proposed for it.
6. **Check it will be committed**: `git check-ignore -q <root>/.claude/rules/be-go/go.md`. If it is ignored, say so; the rules then apply on this machine only.
7. **Check for conflicts**: read the project's `CLAUDE.md` (root and `.claude/`), `.golangci.yml` and `go.mod` for Go rules that contradict these files and list them. A written contradiction is the user's to settle. Done when each contradiction is listed, or the report says none.
8. **Report lint gaps.** Read the `## Enforced by the build` table in `<root>/.claude/rules/be-go/go-lint.md`, then the project's `.golangci.yml` (`linters.default` and `linters.enable`, `settings`, `exclusions`, `formatters.enable`, `run.build-tags`). A row is enforced when its linter is enabled, or its setting is present, and for a `forbidigo` row its pattern is in `settings.forbidigo.forbid`, and for a `depguard` row its package is denied. A config without `version: "2"` is a v1 file: every row is not enforced, and `golangci-lint migrate` converts it. List every other row under `Not enforced by the build:` with its linter and house rule. Never edit the project's config: the user, or a stack agent they ask, turns the rule on. Done when each table row is enforced or listed.

## Report

```
be-go rules: <file>: installed | up to date | replaced | kept | written as .plugin   (one line per file)
Path: <root>/.claude/rules/be-go/
Paths: default | widened with <globs, per file>
Left to other stacks: <non-Go code the globs touch, or none>
Committed: yes | ignored by git
Conflicts with CLAUDE.md: none | <one line each>
Not enforced by the build: none | <linter: house rule>   (one line per row)
Waiting for the user: none | <one line each: the file or path change, and the question>
```

Then tell the user to commit the folder, and that a rule shows in `/memory` once the session has read a matching file.

## When to use

- Installing or updating the rules.

## When NOT to use

- Writing code: the rule files apply themselves.
