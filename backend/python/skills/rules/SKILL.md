---
name: rules
description: Use when installing or updating the be-python coding standards in .claude/rules/be-python/. Triggers "install the Python rules", "set up this project". Not for reviewing code (conventions-review).
argument-hint: "[replace | keep | beside]"
---

# Install the be-python rules

Plugins cannot ship Claude Code rules, so this skill copies them into the project. Each rule file carries `paths:` frontmatter, and Claude Code loads it only once the session reads or edits a matching file.

The source folder is `${CLAUDE_SKILL_DIR}`. The target is `<root>/.claude/rules/be-python/`.

## Run by a model

A model runs this skill itself, as `be-python:rules`, when it is asked to set up a project or to install or update the rules, and when it finds this plugin enabled in a project that has no `.claude/rules/be-python/`. One argument answers the differing-file question below for every file in advance: `replace`, `keep` or `beside`.

Where a step needs the user's answer and nobody is there to give it (a queued plan task, a subagent, a headless run) and no argument settles it, take the choice that changes nothing of theirs and list it under `Waiting for the user:` in the report.

## Procedure

1. **Find the project root**: `git rev-parse --show-toplevel`, or the working directory when it is not a git repo.
2. **List the source**: every `*.md` in `${CLAUDE_SKILL_DIR}` except `SKILL.md`. If the list is empty, stop and say so; never write a rule from memory.
3. **Copy each file** that is missing from the target: `mkdir -p <root>/.claude/rules/be-python` and `cp` it byte for byte. Done when every source file is in the target.
4. **For each file already present**, `cmp` it with the source.
   - Identical: up to date.
   - Different: the team may have edited it. Show `diff -u <target> <source>` and ask: **replace** with the plugin's copy, **keep** theirs, or **write the plugin's copy beside it** as `<name>.plugin` to merge by hand. Never overwrite without that answer or a `replace` argument.

   With nobody to ask and no argument, write the plugin's copy beside it. Done when each file already present is up to date, replaced, kept or written beside as `<name>.plugin`.
5. **Fit the paths to where the worker lives.** The defaults assume a worker-only repo; in a monorepo the core and container globs would also catch Python scripts, tooling and other services' images, which these rules do not govern.
   - **Find the worker package(s)**: `git ls-files '*pyproject.toml'`; a worker's `pyproject.toml` depends on Pillow, defusedxml, rembg or vtracer. Then `git ls-files '*.py'`. If every Python file sits under a worker directory, keep `**/*.py`. Otherwise propose narrowing `python.md` to `"<worker-dir>/**/*.py"`, `python-tests.md` to `"<worker-dir>/tests/**/*.py"` (plus any other test folder it has) and `python-project.md` to `"<worker-dir>/pyproject.toml"`, and name the Python left out.
   - **Find the pipeline modules**: `git grep -l -e 'from PIL' -e 'import PIL' -e defusedxml -e rembg -e vtracer -- '*.py'`. If a file it lists matches none of the `python-pipeline.md` globs (a flat layout with no `src/`), propose the directory glob that covers it, such as `"<worker-dir>/upload_worker/**/*.py"`.
   - **Find the job loop and boundary models** (`python-jobs.md`, `python-contracts.md`): `git grep -l -e 'signal.signal' -e 'while True' -e 'BaseSettings' -e 'BaseModel' -- '*.py'`. If a file it lists matches none of their globs, propose the directory glob that covers it.
   - **Find the images**: `git ls-files '*Dockerfile*' '*compose*.yml' '*compose*.yaml'`. If the repo builds images other than the worker's, propose narrowing `python-container.md` to the worker's Dockerfile and the compose or manifest file that defines its service.
   - **Lint config**: `git ls-files '*pyproject.toml' '*ruff.toml' '*mypy.ini'`. `python-project.md` matches `pyproject.toml`; propose a glob for a `ruff.toml`, `.ruff.toml` or `mypy.ini` that holds the lint settings.
   Change the installed copies only with the user's agreement. With nobody to ask, change no path and list each proposed glob under `Waiting for the user:` in the report. Done when every file each command lists is matched by an installed glob, or a glob is proposed for it.
6. **Check it will be committed**: `git check-ignore -q <root>/.claude/rules/be-python/python.md`. If it is ignored, say so; the rules then apply on this machine only.
7. **Check for conflicts**: read the project's `CLAUDE.md` (root and `.claude/`) for Python or worker rules that contradict these files and list them. A written contradiction is the user's to settle. Done when each contradiction is listed, or the report says none.
8. **Report lint gaps.** Read the `## Enforced by the build` table in `<root>/.claude/rules/be-python/python-project.md`, then the project's `pyproject.toml`, `ruff.toml`, `.ruff.toml` and `mypy.ini`. A ruff row is enforced when its id is selected, directly or through its family (`S`, `PTH`), and is in no `ignore` or `per-file-ignores` entry that covers the worker's `src`; a `TID251` row also needs its modules or attributes in `banned-api`. A mypy row is enforced when its key is true under `[tool.mypy]`. List every other row under `Not enforced by the build:` with its id and house rule. Never edit the project's config: the user, or a stack agent they ask, turns the rule on. Done when each table row is enforced or listed.

## Report

```
be-python rules: <file>: installed | up to date | replaced | kept | written as .plugin   (one line per file)
Path: <root>/.claude/rules/be-python/
Worker paths: default | narrowed to <globs> | widened with <globs>
Committed: yes | ignored by git
Conflicts with CLAUDE.md: none | <one line each>
Not enforced by the build: none | <id: house rule>   (one line per row)
Waiting for the user: none | <one line each: the file or path change, and the question>
```

Then tell the user to commit the folder, and that a rule shows in `/memory` once the session has read a matching file.

## When to use

- Installing or updating the rules.

## When NOT to use

- Writing code: the rule files apply themselves.
