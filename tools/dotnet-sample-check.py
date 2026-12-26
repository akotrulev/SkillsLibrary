#!/usr/bin/env python3
"""Checks that every C# sample of the be-dotnet docs is an excerpt of code that compiles.

Each ```csharp fence must be a contiguous run of lines of one file under
tools/dotnet-samples/src or tools/dotnet-samples/tests, common indentation and
trailing whitespace aside. A counter-example is fenced ```csharp bad and skipped;
there is no other exemption. A fence marked cs, c# or C# is C# too.

Prints file:line for each miss and exits 1.

Usage: python3 tools/dotnet-sample-check.py [--file <path>]...
Without --file the scope is every Markdown file of be-dotnet and of the two .NET telemetry skills.
"""
import argparse
import re
import sys
from collections import namedtuple
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE_DIRS = ("tools/dotnet-samples/src", "tools/dotnet-samples/tests")
SCOPE = (
    "backend/dotnet",
    "observability/opentelemetry-dotnet",
    "observability/structured-logging-dotnet",
)
BUILD_OUTPUT = {"bin", "obj"}
CSHARP = {"csharp", "cs", "c#"}
FENCE = re.compile(r"^([ \t>]*)(`{3,}|~{3,})[ \t]*([^`]*?)[ \t]*$")

Fence = namedtuple("Fence", "line info body")


def fences(text):
    """Return every closed or unclosed fenced block, `line` being the 1-based line of its opening."""
    found = []
    marker = None
    for number, line in enumerate(text.splitlines(), 1):
        match = FENCE.match(line)
        if marker is None:
            if match:
                prefix, marker, info = match.groups()
                found.append(Fence(number, info, []))
        elif match and match.group(2).startswith(marker) and not match.group(3):
            marker = None
        else:
            found[-1].body.append(line[len(prefix):] if line.startswith(prefix.rstrip()) else line)
    return found


def needs_source(info):
    words = info.lower().split()
    return bool(words) and words[0] in CSHARP and words[1:] != ["bad"]


def dedent(lines):
    """Return the lines without common indentation, trailing whitespace and blank lines at either end."""
    lines = [line.rstrip() for line in lines]
    while lines and not lines[0]:
        lines = lines[1:]
    while lines and not lines[-1]:
        lines = lines[:-1]
    indent = min((len(line) - len(line.lstrip()) for line in lines if line), default=0)
    return [line[indent:] for line in lines]


def is_excerpt(sample, source):
    size = len(sample)
    return any(
        source[start].strip() == sample[0].strip() and dedent(source[start:start + size]) == sample
        for start in range(len(source) - size + 1))


def read_sources(root):
    return [
        path.read_text(encoding="utf-8-sig").splitlines()
        for directory in SOURCE_DIRS
        for path in sorted((root / directory).rglob("*.cs"))
        if not BUILD_OUTPUT & set(path.relative_to(root / directory).parts)]


def misses(path, sources):
    """Return the opening line of every C# fence of the file that no source file contains."""
    found = []
    for fence in fences(path.read_text(encoding="utf-8")):
        if not needs_source(fence.info):
            continue
        sample = dedent(fence.body)
        if not sample or not any(is_excerpt(sample, source) for source in sources):
            found.append(fence.line)
    return found


def files_in_scope(root):
    return [path for directory in SCOPE for path in sorted((root / directory).rglob("*.md"))]


def main(argv=None, root=ROOT):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--file", action="append", type=Path, help="check this Markdown file only; repeatable")
    args = parser.parse_args(argv)
    for path in args.file or []:
        if not path.is_file():
            parser.error("no such file: %s" % path)

    sources = read_sources(root)
    count = 0
    for path in args.file or files_in_scope(root):
        shown = path.relative_to(root) if path.is_relative_to(root) else path
        for line in misses(path, sources):
            count += 1
            print("%s:%d: no file under tools/dotnet-samples contains this sample" % (shown, line))
    print("%d sample%s without a source" % (count, "" if count == 1 else "s") if count else "OK")
    return 1 if count else 0


if __name__ == "__main__":
    sys.exit(main())
