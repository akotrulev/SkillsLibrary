import importlib.util
import json
import os
import subprocess
from pathlib import Path

import pytest

HERE = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("plugin_eval", HERE / "plugin-eval.py")
plugin_eval = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(plugin_eval)

ENTRY = {
    "name": "demo",
    "description": "A demo.",
    "source": "./",
    "strict": False,
    "dependencies": ["engineering"],
    "skills": ["./demo/skills/one"],
    "commands": ["./demo/commands/go.md"],
    "agents": ["./demo/agents/demo.md"],
}
FAKE_CLAUDE = """#!/bin/sh
printf '%s\\n' "$@" > "$RECORD/argv"
(cd "$3" && find . -type f | sort) > "$RECORD/files"
cat "$3/.claude-plugin/plugin.json" > "$RECORD/plugin.json"
exit 7
"""


def write(root, files):
    for rel, text in files.items():
        path = root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")


def git(root, *args):
    subprocess.run(["git", "-C", str(root), "-c", "user.name=t", "-c", "user.email=t@example.com",
                    "-c", "commit.gpgsign=false", *args], check=True, capture_output=True)


@pytest.fixture
def repo(tmp_path):
    root = tmp_path / "repo"
    write(root, {
        ".claude-plugin/marketplace.json": json.dumps({"plugins": [ENTRY]}),
        "demo/skills/one/SKILL.md": "committed",
        "demo/evals/old-case/prompt.md": "an old case",
        "docs/plans/001.md": "the answers",
    })
    git(root, "init", "-q")
    git(root, "add", ".")
    git(root, "commit", "-q", "-m", "first")
    write(root, {
        "demo/skills/two/SKILL.md": "not committed",
        "demo/evals/new-case/prompt.md": "a new case",
        "demo/evals/RESULTS.md": "scores",
        "demo/evals/results/1/report.html": "report",
    })
    return root


@pytest.fixture
def record(tmp_path, monkeypatch):
    folder = tmp_path / "record"
    temp = tmp_path / "temp"
    write(tmp_path, {"bin/claude": FAKE_CLAUDE})
    (tmp_path / "bin" / "claude").chmod(0o755)
    folder.mkdir()
    temp.mkdir()
    monkeypatch.setenv("RECORD", str(folder))
    monkeypatch.setenv("PATH", "%s%s%s" % (tmp_path / "bin", os.pathsep, os.environ["PATH"]))
    monkeypatch.setattr(plugin_eval.tempfile, "tempdir", str(temp))
    return folder


def run(repo, *options, plugin="demo", ref="HEAD"):
    return plugin_eval.main([plugin, "--ref", ref, "--evals", str(repo / "demo/evals"), *options], root=str(repo))


def exports_left(record):
    return [p.name for p in (record.parent / "temp").iterdir() if not p.name.startswith("plugin-eval-results-")]


def test_should_keep_only_the_manifest_fields_when_building_the_manifest():
    manifest = plugin_eval.manifest_for(ENTRY)

    assert manifest == {
        "name": "demo",
        "description": "A demo.",
        "skills": ["./demo/skills/one"],
        "commands": ["./demo/commands/go.md"],
        "agents": ["./demo/agents/demo.md"],
    }


def test_should_leave_commands_out_when_the_entry_has_none():
    entry = {key: value for key, value in ENTRY.items() if key != "commands"}

    manifest = plugin_eval.manifest_for(entry)

    assert list(manifest) == ["name", "description", "skills", "agents"]


def test_should_remove_docs_and_every_evals_folder_when_pruning(tmp_path):
    write(tmp_path, {
        "docs/plan.md": "",
        "a/evals/case/prompt.md": "",
        "a/skills/b/evals/evals.json": "",
        "a/skills/b/SKILL.md": "",
        "a/docs/kept.md": "",
    })

    plugin_eval.prune(str(tmp_path))

    assert sorted(str(p.relative_to(tmp_path)) for p in tmp_path.rglob("*") if p.is_file()) == [
        "a/docs/kept.md", "a/skills/b/SKILL.md"]


def test_should_leave_the_tree_alone_when_there_is_nothing_to_prune(tmp_path):
    write(tmp_path, {"a/SKILL.md": ""})

    plugin_eval.prune(str(tmp_path))

    assert (tmp_path / "a/SKILL.md").is_file()


def test_should_put_the_target_before_the_options_when_building_the_command():
    command = plugin_eval.build_command("/x", "/r", ["--runs", "2", "--allow-tools", "Write", "Edit", "--no-publish"])

    assert command == ["claude", "plugin", "eval", "/x", "--output-dir", "/r",
                       "--runs", "2", "--allow-tools", "Write", "Edit", "--no-publish"]


def test_should_run_the_committed_plugin_with_the_working_tree_cases_when_everything_is_valid(repo, record):
    run(repo, "--", "--runs", "2")

    assert (record / "files").read_text().split() == [
        "./.claude-plugin/plugin.json", "./demo/skills/one/SKILL.md",
        "./evals/new-case/prompt.md", "./evals/old-case/prompt.md"]


def test_should_write_the_manifest_into_the_export_when_everything_is_valid(repo, record):
    run(repo)

    assert json.loads((record / "plugin.json").read_text()) == plugin_eval.manifest_for(ENTRY)


def test_should_pass_the_options_through_when_they_follow_the_separator(repo, record):
    run(repo, "--", "--runs", "2", "--no-publish")

    argv = (record / "argv").read_text().split()
    assert argv[:2] + argv[5:] == ["plugin", "eval", "--runs", "2", "--no-publish"]


def test_should_return_the_eval_exit_code_when_the_eval_fails(repo, record):
    assert run(repo) == 7


def test_should_delete_the_export_and_keep_the_results_when_the_eval_fails(repo, record, capsys):
    run(repo)

    results = capsys.readouterr().out.strip().split("results: ")[1]
    assert (exports_left(record), os.path.isdir(results)) == ([], True)


def test_should_name_the_known_plugins_and_clean_up_when_the_plugin_is_unknown(repo, record):
    with pytest.raises(SystemExit, match="no plugin 'nope' in the marketplace at this ref; it has: demo"):
        run(repo, plugin="nope")

    assert exports_left(record) == []


def test_should_name_the_ref_and_clean_up_when_the_ref_is_unknown(repo, record):
    with pytest.raises(SystemExit, match="cannot export ref 'no-such-ref'"):
        run(repo, ref="no-such-ref")

    assert exports_left(record) == []


def test_should_name_the_folder_when_the_cases_do_not_exist(repo, record):
    with pytest.raises(SystemExit, match="no such folder of cases: /nowhere"):
        plugin_eval.main(["demo", "--ref", "HEAD", "--evals", "/nowhere"], root=str(repo))
