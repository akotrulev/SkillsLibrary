#!/usr/bin/env python3
"""Run `claude plugin eval` for one plugin of the SkillsLibrary marketplace, at one commit.

The eval command needs a plugin folder with its own plugin.json, and here every plugin shares
`source: "./"` in one marketplace file. So this exports the ref into a temporary folder, writes the
plugin's manifest there, removes `docs/` and every `evals` folder so the agent under test cannot read
the answers, copies in the cases from the working tree, and runs the eval on that folder.

The export is always deleted. The results are kept, in a folder of their own whose path is printed.
Exits with the eval command's own code; 1 is normal when a case scores below `--threshold`.

Usage: python3 tools/plugin-eval.py <plugin> --ref <git ref> --evals <dir> -- <eval options>
"""
import argparse
import io
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MANIFEST_KEYS = ("name", "description", "skills", "commands", "agents")
NOT_CASES = ("results", "RESULTS.md")


def export_ref(root, ref, export):
    archive = subprocess.run(["git", "-C", root, "archive", "--format=tar", ref], capture_output=True)
    if archive.returncode != 0:
        sys.exit("cannot export ref '%s': %s" % (ref, archive.stderr.decode().strip()))
    with tarfile.open(fileobj=io.BytesIO(archive.stdout)) as tar:
        tar.extractall(export)


def entry_for(export, plugin):
    with open(os.path.join(export, ".claude-plugin", "marketplace.json"), encoding="utf-8") as f:
        entries = {entry["name"]: entry for entry in json.load(f)["plugins"]}
    if plugin not in entries:
        sys.exit("no plugin '%s' in the marketplace at this ref; it has: %s" % (plugin, ", ".join(sorted(entries))))
    return entries[plugin]


def manifest_for(entry):
    return {key: entry[key] for key in MANIFEST_KEYS if key in entry}


def write_manifest(export, manifest):
    folder = os.path.join(export, ".claude-plugin")
    with open(os.path.join(folder, "plugin.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
    os.remove(os.path.join(folder, "marketplace.json"))


def prune(export):
    shutil.rmtree(os.path.join(export, "docs"), ignore_errors=True)
    for folder, children, _ in os.walk(export):
        if "evals" in children:
            children.remove("evals")
            shutil.rmtree(os.path.join(folder, "evals"))


def build_command(export, results, options):
    return ["claude", "plugin", "eval", export, "--output-dir", results, *options]


def main(argv, root=ROOT):
    split = argv.index("--") if "--" in argv else len(argv)
    parser = argparse.ArgumentParser(description="Run claude plugin eval for one marketplace plugin at one commit.",
                                     epilog="Everything after -- goes to claude plugin eval unchanged.")
    parser.add_argument("plugin")
    parser.add_argument("--ref", required=True, help="the commit whose plugin is evaluated")
    parser.add_argument("--evals", required=True, help="the folder of cases, read from the working tree")
    args = parser.parse_args(argv[:split])
    if not os.path.isdir(args.evals):
        sys.exit("no such folder of cases: %s" % args.evals)

    with tempfile.TemporaryDirectory(prefix="plugin-eval-") as export:
        export_ref(root, args.ref, export)
        write_manifest(export, manifest_for(entry_for(export, args.plugin)))
        prune(export)
        shutil.copytree(args.evals, os.path.join(export, "evals"), ignore=shutil.ignore_patterns(*NOT_CASES))
        results = tempfile.mkdtemp(prefix="plugin-eval-results-")
        code = subprocess.run(build_command(export, results, argv[split + 1:])).returncode
    print("results: %s" % results)
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
