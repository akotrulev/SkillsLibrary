#!/usr/bin/env python3
"""Check that every C# and Java sample of the qa plugins still parses.

C# goes through Roslyn (`tools/qa-sample-parse/ParseCSharp.cs`, a file-based app: .NET 10 SDK), Java through the JDK's
own parser (`tools/qa-sample-parse/ParseJava.java`: JDK 21 or later). A sample passes when it parses as a file, as the
members of a class or as the statements of a method; `using` and `import` lines at its top count for all three. One
process per language reads all samples. It proves syntax, not types: a call to a method that does not exist passes.

Usage:
  python3 tools/qa-sample-parse.py                    every sample of both stacks
  python3 tools/qa-sample-parse.py <path> [<path>…]   files or folders

Output: <file>:<line>: P01 <message>, sorted, then counts on stderr. A file that holds no more failures than the
baseline of qa-sample-lint.py records for it is printed as `known` and does not fail the run. Exit 0 clean, 1 on a new
failure, 2 on a usage or tool error.
"""
import argparse
import base64
import os
import re
import subprocess
import sys
from collections import Counter, namedtuple

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import qa_samples  # noqa: E402

RULE = "P01"
PROGRAMS = os.path.join(qa_samples.TOOLS, "qa-sample-parse")
COMMANDS = {
    "csharp": ["dotnet", "run", "--file", os.path.join(PROGRAMS, "ParseCSharp.cs")],
    "java": ["java", os.path.join(PROGRAMS, "ParseJava.java")],
}
HEADER_LINE = {
    "csharp": re.compile(r"^\s*(?:global\s+)?using\s+(?:static\s+)?[\w.]+(?:\s*=\s*[^;(]+)?;\s*(?://.*)?$"),
    "java": re.compile(r"^\s*(?:import\s+(?:static\s+)?[\w.*]+|package\s+[\w.]+);\s*(?://.*)?$"),
}
MEMBERS = {"csharp": ("class Sample__ { ", "\n}"), "java": ("class Sample__ { ", "\n}")}
STATEMENTS = {
    "csharp": ("class Sample__ { async System.Threading.Tasks.Task Run__() { ", "\n} }"),
    "java": ("class Sample__ { Object run__() throws Exception { ", "\n} }"),
}

Failure = namedtuple("Failure", "path line rule message")


def readings(sample):
    """Return every text to try; a template such as `{Resource}Client` is also read with its placeholders as names."""
    named = qa_samples.PLACEHOLDER.sub(r"\1", sample.text)
    return shapes(sample.text, sample.language) + (shapes(named, sample.language) if named != sample.text else [])


def shapes(text, language):
    """Return the text as a file, as members and as statements, with every line kept on its own number."""
    header, body = [], []
    for line in text.split("\n"):
        is_header = HEADER_LINE[language].match(line) is not None
        if is_header:
            header.append(re.sub(r"//.*", "", line).strip())
        body.append("" if is_header else line)
    joined = "\n".join(body)
    top = " ".join(header)
    return [text] + [top + " " + before + joined + after
                     for before, after in (MEMBERS[language], STATEMENTS[language])]


def run_parser(language, samples):
    encoded = "".join("%d\t%s\n" % (index, "\t".join(base64.b64encode(text.encode("utf-8")).decode("ascii")
                                                    for text in readings(sample)))
                      for index, sample in enumerate(samples))
    try:
        done = subprocess.run(COMMANDS[language], input=encoded, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                              universal_newlines=True)
    except FileNotFoundError:
        raise qa_samples.SampleError("%s is not installed: the %s samples cannot be parsed" % (COMMANDS[language][0], language))
    if done.returncode:
        raise qa_samples.SampleError("the %s parser failed:\n%s%s" % (language, done.stdout[-2000:], done.stderr[-2000:]))
    return [line.split("\t", 2) for line in done.stdout.splitlines()]


def parse(samples):
    """Return a Failure for every C# or Java sample that parses in none of its three readings."""
    found = []
    for language in COMMANDS:
        chosen = [sample for sample in samples if sample.language == language]
        if not chosen:
            continue
        for index, line, message in run_parser(language, chosen):
            sample = chosen[int(index)]
            last = sample.text.count("\n") + 1
            found.append(Failure(sample.path, sample.line + min(max(int(line), 1), last) - 1, RULE, message))
    return sorted(found)


def known_counts():
    known = Counter()
    for stack in qa_samples.STACKS:
        for path, counts in qa_samples.read_baseline(qa_samples.baseline_path(stack)).items():
            known[path] += counts.get(RULE, 0)
    return known


def main(argv=None):
    parser = argparse.ArgumentParser(description="Check that the C# and Java samples of the qa plugins parse.")
    parser.add_argument("paths", nargs="*", help="files or folders; default: every sample of both stacks")
    args = parser.parse_args(argv)
    try:
        if args.paths:
            files = sorted(set(name for path in args.paths for name in qa_samples.files_under(path)))
        else:
            files = sorted(set(name for stack in qa_samples.STACKS for name in qa_samples.files_of_stack(stack)))
        samples = [sample for name in files for sample in qa_samples.samples_in(name) if sample.language in COMMANDS]
        failures = parse(samples)
    except qa_samples.SampleError as error:
        print(error, file=sys.stderr)
        return 2
    counts = Counter(failure.path for failure in failures)
    known = known_counts()
    new = [failure for failure in failures if counts[failure.path] > known[failure.path]]
    for failure in failures:
        print("%s:%d: %s%s %s" % (failure.path, failure.line, "" if failure in new else "known ", RULE, failure.message))
    print("%d samples, %d new, %d known in the baseline" % (len(samples), len(new), len(failures) - len(new)), file=sys.stderr)
    return 1 if new else 0


if __name__ == "__main__":
    sys.exit(main())
