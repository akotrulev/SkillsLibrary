import importlib.util
from pathlib import Path

import pytest

HERE = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("dotnet_sample_check", HERE / "dotnet-sample-check.py")
check = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check)

SOURCE = """namespace Samples;

public sealed class Clock
{
    public int Ticks()
    {
        var ticks = 1;

        return ticks;
    }
}
"""
METHOD = "public int Ticks()\n{\n    var ticks = 1;\n\n    return ticks;\n}"


@pytest.fixture
def tree(tmp_path):
    def write(rel, text):
        path = tmp_path / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return path
    write("tools/dotnet-samples/src/Samples/Clock.cs", SOURCE)
    return write


def fenced(body, info="csharp"):
    return "# Doc\n\n```%s\n%s\n```\n" % (info, body)


def run(tmp_path, *paths):
    return check.main([arg for path in paths for arg in ("--file", str(path))], root=tmp_path)


@pytest.mark.parametrize("body", [
    METHOD,
    "    " + METHOD.replace("\n", "\n    "),
    METHOD.replace("\n\n", "\n   \n"),
    "\n" + METHOD + "\n",
    "return ticks;",
    SOURCE,
], ids=["dedented", "indented", "trailing whitespace", "blank ends", "one line", "whole file"])
def test_should_pass_when_the_sample_is_an_excerpt(tree, tmp_path, body):
    assert run(tmp_path, tree("doc.md", fenced(body))) == 0


@pytest.mark.parametrize("body", [
    METHOD.replace("ticks = 1", "ticks = 2"),
    METHOD.replace("    var ticks = 1;\n\n", "    // ...\n"),
    METHOD.replace("    var ticks = 1;\n\n", ""),
    METHOD.replace("    return", "  return"),
    METHOD + "\n}\n\npublic sealed class Other;",
    "return tick",
    "",
], ids=["changed", "elided", "line left out", "relative indentation", "past the end", "part of a line", "empty"])
def test_should_fail_when_the_sample_is_not_an_excerpt(tree, tmp_path, body):
    assert run(tmp_path, tree("doc.md", fenced(body))) == 1


@pytest.mark.parametrize("info", ["csharp", "cs", "c#", "C#", "csharp title=x", "csharp bad idea"])
def test_should_check_the_fence_when_it_is_marked_as_csharp(tree, tmp_path, info):
    assert run(tmp_path, tree("doc.md", fenced("missing();", info))) == 1


@pytest.mark.parametrize("info", ["csharp bad", "", "bash", "csharpish"])
def test_should_skip_the_fence_when_it_is_a_counter_example_or_not_csharp(tree, tmp_path, info):
    assert run(tmp_path, tree("doc.md", fenced("missing();", info))) == 0


def test_should_print_file_and_line_when_a_sample_is_missing(tree, tmp_path, capsys):
    run(tmp_path, tree("doc.md", fenced("return ticks;") + fenced("missing();")))

    assert "doc.md:8: " in capsys.readouterr().out


def test_should_report_each_miss_when_several_files_are_given(tree, tmp_path, capsys):
    first = tree("first.md", fenced("missing();"))
    second = tree("second.md", fenced("missing();"))

    run(tmp_path, first, second)

    assert capsys.readouterr().out.splitlines()[-1] == "2 samples without a source"


@pytest.mark.parametrize("text, expected", [
    ("- item\n\n  ```csharp\n  missing();\n  ```\n", [3]),
    ("> ```csharp\n> missing();\n> ```\n", [1]),
    ("~~~csharp\nmissing();\n~~~\n", [1]),
    ("```csharp\nmissing();\n", [1]),
    ("````md\n```csharp\nmissing();\n```\n````\n", []),
    ("```inline```\n```csharp\nmissing();\n```\n", [2]),
    ("````csharp\n```\nmissing();\n````\n", [1]),
], ids=["in a list", "in a quote", "tildes", "unclosed", "inside another fence", "after inline code", "shorter fence inside"])
def test_should_find_the_fence_when_markdown_nests_it(tree, tmp_path, text, expected):
    assert check.misses(tree("doc.md", text), check.read_sources(tmp_path)) == expected


def test_should_pass_when_a_quoted_sample_is_an_excerpt(tree, tmp_path):
    assert run(tmp_path, tree("doc.md", "> ```csharp\n> var ticks = 1;\n>\n> return ticks;\n> ```\n")) == 0


def test_should_accept_a_sample_when_its_source_is_a_test(tree, tmp_path):
    tree("tools/dotnet-samples/tests/Samples.Tests/ClockTests.cs", "public sealed class ClockTests;\n")

    assert run(tmp_path, tree("doc.md", fenced("public sealed class ClockTests;"))) == 0


@pytest.mark.parametrize("folder", ["bin", "obj"])
def test_should_ignore_build_output_when_reading_sources(tree, tmp_path, folder):
    tree("tools/dotnet-samples/src/Samples/%s/Generated.cs" % folder, "generated();\n")

    assert run(tmp_path, tree("doc.md", fenced("generated();"))) == 1


@pytest.mark.parametrize("rel, expected", [
    ("backend/dotnet/skills/x/SKILL.md", 1),
    ("backend/dotnet/skills/x/references/y.md", 1),
    ("observability/opentelemetry-dotnet/SKILL.md", 1),
    ("observability/structured-logging-dotnet/SKILL.md", 1),
    ("backend/go/skills/x/SKILL.md", 0),
])
def test_should_check_only_the_dotnet_docs_when_no_file_is_given(tree, tmp_path, rel, expected):
    tree(rel, fenced("missing();"))

    assert run(tmp_path) == expected


def test_should_refuse_to_run_when_the_file_does_not_exist(tree, tmp_path):
    with pytest.raises(SystemExit) as error:
        run(tmp_path, tmp_path / "absent.md")

    assert error.value.code == 2
