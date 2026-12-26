"""The test samples of qa-dotnet and qa-java: which files hold them, how a fence is read, what is exempt.

Shared by qa-sample-lint.py and qa-sample-parse.py. A sample is a fenced `csharp` or `java` block in Markdown, or a
`.cs` or `.java` file. A fence whose info string also holds `bad` is a counter-example and is never read.
"""
import json
import os
import re
import subprocess
from collections import namedtuple

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOLS = os.path.join(ROOT, "tools")

SHARED_SCOPE = "qa/_shared/webmcp-testing"
SCOPE = {stack: ("qa/" + stack, "qa/cicd/" + stack, "qa/reporting/" + stack, SHARED_SCOPE) for stack in ("dotnet", "java")}
STACKS = tuple(SCOPE)
STACK_OF_LANGUAGE = {"csharp": "dotnet", "java": "java"}
LANGUAGE_NAMES = {"csharp": "csharp", "cs": "csharp", "c#": "csharp", "java": "java",
                  "xml": "xml", "kotlin": "kotlin", "kts": "kotlin", "groovy": "kotlin", "toml": "toml",
                  "bash": "shell", "sh": "shell", "shell": "shell"}
LANGUAGE_OF_EXTENSION = {".cs": "csharp", ".java": "java", ".csproj": "xml", ".props": "xml", ".kts": "kotlin"}

FENCE = re.compile(r"^((?:[ \t]*>)*[ \t]*)(`{3,}|~{3,})[ \t]*([^`]*)$")
PLACEHOLDER = re.compile(r"\{([A-Za-z]\w*)\}")

Sample = namedtuple("Sample", "path line language text")
Exemption = namedtuple("Exemption", "path rule reason line")


class SampleError(Exception):
    """A usage or data error that is reported to the user as one line."""


def relpath(path):
    path = os.path.realpath(path)
    if not inside(path):
        return path
    return os.path.relpath(path, os.path.realpath(ROOT)).replace(os.sep, "/")


def inside(path):
    root = os.path.realpath(ROOT)
    return os.path.commonpath([root, os.path.realpath(path)]) == root


def readable(path):
    return path.endswith(".md") or os.path.splitext(path)[1] in LANGUAGE_OF_EXTENSION


def tracked(folder):
    """List a folder's files through git, new files included, so other plans' worktrees are never read."""
    listed = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", folder],
                            cwd=ROOT, stdout=subprocess.PIPE, check=True, universal_newlines=True).stdout
    return [os.path.join(ROOT, name) for name in listed.split("\0") if name]


def walked(folder):
    return [os.path.join(parent, name) for parent, _, names in os.walk(folder) for name in names]


def files_under(path):
    """Return every file with samples at `path`; a folder outside this repository is walked."""
    if os.path.isfile(path):
        return [path]
    if not os.path.isdir(path):
        raise SampleError("no such path: " + path)
    found = tracked(os.path.realpath(path)) if inside(path) else walked(path)
    return sorted(set(name for name in found if readable(name) and os.path.isfile(name)))


def files_of_stack(stack):
    return sorted(set(name for folder in SCOPE[stack] for name in files_under(os.path.join(ROOT, folder))))


def read_text(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def fences(text):
    """Return (1-based line of the first code line, language or None, bad, code) for every fence in Markdown text."""
    found = []
    opened = None
    for number, line in enumerate(text.split("\n"), 1):
        match = FENCE.match(line)
        if opened is None:
            if match:
                opened = (number + 1, match.group(1), match.group(2), match.group(3).strip().lower().split(), [])
            continue
        start, indent, marker, info, body = opened
        if match and match.group(2).startswith(marker) and not match.group(3).strip():
            found.append((start, LANGUAGE_NAMES.get(info[0]) if info else None, "bad" in info[1:], "\n".join(body)))
            opened = None
        else:
            body.append(line[len(indent):] if line.startswith(indent) else line.lstrip())
    return found


def samples_in(path):
    """Return every sample and build snippet of one file, counter-examples left out."""
    text = read_text(path)
    if not path.endswith(".md"):
        return [Sample(relpath(path), 1, LANGUAGE_OF_EXTENSION[os.path.splitext(path)[1]], text)]
    return [Sample(relpath(path), line, language, code)
            for line, language, bad, code in fences(text) if language and not bad]


def baseline_path(stack):
    return os.path.join(TOOLS, "qa-sample-baseline-%s.json" % stack)


def read_baseline(path):
    if not os.path.isfile(path):
        return {}
    return json.loads(read_text(path))


def exemptions_path(stack):
    return os.path.join(TOOLS, "qa-sample-exempt-%s.txt" % stack)


def read_exemptions(path):
    """Read `<path> <id> <reason>` lines; a blank line or one starting with # is skipped."""
    if not os.path.isfile(path):
        return []
    found = []
    for number, line in enumerate(read_text(path).splitlines(), 1):
        if not line.strip() or line.startswith("#"):
            continue
        parts = line.split(None, 2)
        if len(parts) < 3:
            raise SampleError("%s:%d: an exemption is `<path> <id> <reason>`" % (relpath(path), number))
        found.append(Exemption(parts[0], parts[1], parts[2], number))
    return found
