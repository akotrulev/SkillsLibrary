import importlib.util
import json
import subprocess
import sys
from pathlib import Path

import pytest

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import qa_samples  # noqa: E402


def load(name, file_name):
    spec = importlib.util.spec_from_file_location(name, HERE / file_name)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


lint = load("qa_sample_lint", "qa-sample-lint.py")
parse = load("qa_sample_parse", "qa-sample-parse.py")

CSHARP_SKILL = "qa/dotnet/skills/demo/SKILL.md"
JAVA_SKILL = "qa/java/skills/demo/SKILL.md"

CLEAN_CSHARP = """// Tests/OrdersTests.cs
using NUnit.Framework;

namespace Demo.Tests;

public class OrdersTests : BaseTest
{
    /// <summary>Kept alive for the whole class because the broker rejects a second login.</summary>
    private OrderClient _orders = null!;

    [SetUp]
    public void CreateClient()
    {
        _orders = new OrderClient(Token);
    }

    [TestCase(10, "Standard")]
    [TestCase(11, "Bulk")]
    [Category("smoke")]
    [Property("Criterion", "AC1")]
    public async Task Should_ApplyTheTier_When_QuantityCrossesTheLimit(int quantity, string tier)
    {
        OrderDto order = await _orders.CreateAsync(new OrderInDto(quantity), HttpStatusCode.Created);

        Assert.That(order.Tier, Is.EqualTo(tier), $"tier of {quantity} items in {order.Id:N}");
    }
}
"""

CLEAN_JAVA = """// src/test/java/demo/OrdersTest.java
package demo;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

public class OrdersTest extends BaseTest {
    private OrderClient orders;

    @BeforeMethod(alwaysRun = true)
    public void createClient() {
        orders = new OrderClient(token());
    }

    @Test(groups = {"orders", "smoke"}, dataProvider = "tiers")
    public void Should_ApplyTheTier_When_QuantityCrossesTheLimit(int quantity, String tier) {
        OrderDto order = orders.create(new OrderInDto(quantity), HttpStatus.SC_CREATED);

        SoftAssert soft = new SoftAssert();
        soft.assertEquals(order.tier(), tier, "tier of " + quantity + " items");
        soft.assertEquals(order.quantity(), quantity, "quantity of " + order.id());
        soft.assertAll();
        assertThat(ordersPage.row(order.id())).hasText(tier);
    }
}
"""


def sample(language, text):
    return qa_samples.Sample("demo", 1, language, text)


def rules_of(language, text):
    code = lint.Code(sample(language, text))
    return sorted({found.rule for check in lint.CHECKS for found in check(code)})


def csharp_test(body, name="Should_ListTheOrder_When_ItIsPlaced", before="[Test]"):
    return "public class OrdersTests\n{\n    %s\n    public async Task %s()\n    {\n        %s\n    }\n}\n" % (before, name, body)


def java_test(body, name="Should_ListTheOrder_When_ItIsPlaced", before="@Test"):
    return "public class OrdersTest {\n    %s\n    public void %s() {\n        %s\n    }\n}\n" % (before, name, body)


@pytest.fixture
def library(tmp_path, monkeypatch):
    """A repository of its own: git lists its files, and the scripts read their baselines and exemptions from it."""
    subprocess.run(["git", "init", "-q", str(tmp_path)], check=True)
    for folder in {folder for scope in qa_samples.SCOPE.values() for folder in scope} | {"tools"}:
        (tmp_path / folder).mkdir(parents=True, exist_ok=True)
    monkeypatch.setattr(qa_samples, "ROOT", str(tmp_path))
    monkeypatch.setattr(qa_samples, "TOOLS", str(tmp_path / "tools"))
    monkeypatch.setattr(lint, "parse_failures", lambda stack, files: [])

    def write(rel, text):
        path = tmp_path / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return str(path)
    return write


def fenced(language, code):
    return "# Demo\n\n```%s\n%s\n```\n" % (language, code.rstrip("\n"))


# each id, on code that breaks it and on code that only looks like it

@pytest.mark.parametrize("language, text", [("csharp", CLEAN_CSHARP), ("java", CLEAN_JAVA)])
def test_should_report_nothing_when_the_sample_obeys_every_rule(language, text):
    assert rules_of(language, text) == []


@pytest.mark.parametrize("rule, language, text", [
    ("C01", "csharp", csharp_test("await page.OpenAsync();   // open it")),
    ("C01", "csharp", "// now save\nawait orders.SaveAsync();"),
    ("C01", "java", java_test("/* open it */\n        page.open();")),
    ("C02", "csharp", csharp_test("", name="Should_list_the_order_When_placed")),
    ("C02", "csharp", csharp_test("", name="{Action}Order_When{Condition}_Returns")),
    ("C02", "java", java_test("", name="Should_ShowTheOrder_And_TakeTheStock_When_ItIsPlaced")),
    ("C02", "java", java_test("", name="Should_%s_When_ItIsPlaced" % ("L" + "o" * 55))),
    ("C03", "csharp", csharp_test("var order = await orders.GetAsync(id);")),
    ("C03", "csharp", csharp_test("map.TryGetValue(id, out var order);")),
    ("C04", "csharp", csharp_test('order.Status.Should().Be("Paid");')),
    ("C04", "java", java_test('assertThat(order.status()).as("status").isEqualTo("PAID");')),
    ("C04", "java", java_test('budget.assertThat(order.total()).isLessThan(limit);\n        budget.assertAll();')),
    ("C04", "java", "import static org.assertj.core.api.Assertions.assertThat;"),
    ("C05", "csharp", csharp_test("OrderDto order = JsonSerializer.Deserialize<OrderDto>(body)!;")),
    ("C05", "csharp", csharp_test("using HttpClient http = new HttpClient();")),
    ("C05", "java", java_test('Map<String, Object> body = Map.of("id", id);')),
    ("C05", "java", "@Data\npublic class OrderDto {\n    private String id;\n}"),
    ("C05", "java", 'public class Probe {\n    public String id(Response response) {\n        return response.jsonPath().getString("id");\n    }\n}'),
    ("C06", "csharp", csharp_test("Assert.That(orders.Where(o => o.Id == id).Sum(o => o.Total), Is.EqualTo(120.50m));")),
    ("C06", "csharp", csharp_test("Assert.That(order.Total, Is.EqualTo(price * 3));")),
    ("C06", "csharp", csharp_test('Assert.That((order.Id, order.Status), Is.EqualTo((7, "Paid")));')),
    ("C06", "java", java_test("Assert.assertEquals(orders.stream().map(OrderDto::total).toList(), totals);")),
    ("C06", "java", java_test("Assert.assertEquals(after.stock(), before.stock() - 1);")),
    ("C07", "csharp", csharp_test("", before='[Test]\n    [Category("smoke"), AllureStory("a")]\n    [AllureSeverity(SeverityLevel.normal)]')),
    ("C07", "java", java_test("", before='@Test(groups = "smoke")\n    @Story("a")\n    @Severity(NORMAL)\n    @TmsLink("7")')),
    ("C08", "csharp", csharp_test("foreach (OrderDto order in orders) { Check(order); }")),
    ("C08", "csharp", csharp_test('string tier = quantity > 10 ? "Bulk" : "Standard";')),
    ("C08", "java", java_test("try { page.open(); } finally { page.close(); }")),
    ("C08", "java", java_test("Assert.assertTrue(paid || pending);")),
    ("C09", "csharp", csharp_test("Assert.That((int)response.StatusCode, Is.EqualTo(409));")),
    ("C09", "csharp", csharp_test("HttpStatusCode expected = (HttpStatusCode)422;")),
    ("C09", "java", java_test("orders.get(id).then().statusCode(200);")),
    ("C09", "java", java_test('assertThat(response.statusCode()).as("status").isEqualTo(200);')),
    ("C09", "java", "public class Seeder {\n    void check(Response response) {\n        if (response.statusCode() != 201) { fail(); }\n    }\n}"),
    ("C10", "java", 'public class Base {\n    @BeforeClass\n    public void open() {}\n}'),
    ("C10", "java", 'public class Base {\n    @AfterMethod(groups = {"a", "b"}, dependsOnMethods = "x")\n    public void close() {}\n}'),
    ("C11", "csharp", csharp_test("await Task.Delay(5000);")),
    ("C11", "csharp", csharp_test("await Page.WaitForTimeoutAsync(500);")),
    ("C11", "java", "public class Probe {\n    void poll() {\n        while (!arrived()) { Thread.sleep(100); }\n    }\n}"),
    ("C13", "csharp", csharp_test("", before="/// <summary>Lists the order.</summary>\n    [Test]")),
    ("C13", "csharp", csharp_test("", before="[Test]\n    // plan 022, case 7")),
    ("C13", "csharp", "public class OrdersTests\n{\n    #region Listing\n    [Test]\n    public void Should_List_When_Placed() {}\n    #endregion\n}"),
    ("C13", "java", "public class OrdersTest {\n    // ------ data ------\n    private int id;\n\n    @Test\n    public void Should_List_When_Placed() {}\n}"),
    ("C14", "java", java_test("SoftAssert soft = new SoftAssert();\n        soft.assertEquals(a, b);")),
    ("C14", "java", "public class OrdersTest {\n    private final SoftAssert soft = new SoftAssert();\n}"),
])
def test_should_report_the_id_when_the_sample_breaks_it(rule, language, text):
    assert rule in rules_of(language, text)


@pytest.mark.parametrize("language, text", [
    ("csharp", "// Tests/OrdersTests.cs\nawait orders.SaveAsync();"),
    ("csharp", "public class Page\n{\n    private int _id;   // set by the server\n}"),
    ("csharp", csharp_test("// ReSharper disable once UnusedVariable\n        await page.OpenAsync();")),
    ("csharp", csharp_test('string url = "https://shop.test/orders";')),
    ("csharp", csharp_test('string url = $"//{(ready ? "a" : "b")}/orders";')),
    ("csharp", csharp_test('string query = """\n            { user } // not code\n            """;')),
    ("csharp", csharp_test('object body = @"C:\\";\n        string variable = "var x = 1;";')),
    ("csharp", csharp_test("var body = new { Id = 7 };")),
    ("csharp", "namespace Suite.OrderHelpers;\n\npublic interface IProbe\n{\n    Task<string?> ReadAsync(string id);\n}"),
    ("csharp", "public class Orders\n{\n    public string Name { get { return _name; } set { _name = value; } }\n}"),
    ("csharp", "public class Client\n{\n    public T Read<T>(string body) => JsonSerializer.Deserialize<T>(body)!;\n}"),
    ("csharp", "public class Config\n{\n    public bool IsSet(string? a) { if (a is null || a == \"\") { return false; } return true; }\n}"),
    ("csharp", "public class Probe\n{\n    public async Task PollAsync()\n    {\n        while (!_done) { await Task.Delay(100); }\n    }\n}"),
    ("csharp", "public class Probe\n{\n    public async Task PollAsync()\n    {\n        while (!_done) await Task.Delay(100);\n    }\n}"),
    ("csharp", csharp_test("await Task.WhenAny(received.Task, Task.Delay(timeout));")),
    ("csharp", csharp_test('string? name = TestContext.CurrentContext.Result.Message ?? "none";')),
    ("csharp", csharp_test("Assert.That(orders, Has.All.Property(nameof(OrderDto.Status)).EqualTo(\"Active\"));")),
    ("csharp", csharp_test("Assert.Multiple(() =>\n        {\n            Assert.That(order.Total, Is.EqualTo(200), \"total\");\n        });")),
    ("csharp", csharp_test("await Expect(page.Rows.Filter(new() { HasText = title })).ToHaveCountAsync(1);")),
    ("java", java_test('String query = """\n            query { user } // not code\n            """;')),
    ("java", java_test("List<? extends Shape> shapes = page.shapes();")),
    ("java", java_test('response.then().assertThat().statusCode(HttpStatus.SC_OK);')),
    ("java", java_test('assertThat(page).not().hasURL("/login");')),
    ("java", java_test('assertThat(order, hasProperty("id"));')),
    ("java", java_test("Assert.expectThrows(ApiException.class, () -> orders.stream().toList());")),
    ("java", "public class Client {\n    public Response create(Map<String, Object> body) {\n        return spec().body(body).post(PATH);\n    }\n}"),
    ("java", "public class Hooks {\n    @Before\n    public void open() {}\n}"),
])
def test_should_report_nothing_when_code_only_looks_like_a_finding(language, text):
    assert rules_of(language, text) == []


def test_should_name_the_line_in_the_file_when_the_finding_is_in_a_fence(library):
    path = library(CSHARP_SKILL, fenced("csharp", csharp_test("await Task.Delay(5000);")))

    findings = lint.lint_file(path)

    assert [(found.path, found.line, found.rule) for found in findings] == [(CSHARP_SKILL, 9, "C11")]


def test_should_read_an_indented_fence_when_it_sits_in_a_list(library):
    path = library(CSHARP_SKILL, "- step\n\n  ```csharp\n  var id = 7;\n  ```\n")

    assert [(found.line, found.rule) for found in lint.lint_file(path)] == [(4, "C03")]


# C04 in build files, C12 in prose

@pytest.mark.parametrize("rel, text", [
    ("qa/dotnet/skills/demo/assets/Directory.Packages.props", '<PackageVersion Include="FluentAssertions" Version="6.12.1" />'),
    ("qa/dotnet/skills/demo/SKILL.md", fenced("bash", "dotnet add package FluentAssertions")),
    ("qa/java/skills/demo/assets/build.gradle.kts", 'testImplementation("org.assertj:assertj-core:3.27.0")'),
])
def test_should_report_c04_when_a_build_file_brings_the_library_in(library, rel, text):
    assert [found.rule for found in lint.lint_file(library(rel, text))] == ["C04"]


def test_should_report_nothing_when_a_build_file_bans_the_library(library):
    path = library("qa/java/skills/demo/SKILL.md", fenced("xml", '<property name="illegalPkgs" value="org.assertj"/>'))

    assert lint.lint_file(path) == []


@pytest.mark.parametrize("line", [
    "Write the page object to `src/main/java/pom/`.",
    "Skip screens that have no object in `src/main/java/pom/`.",
])
def test_should_report_c12_when_prose_sends_test_code_to_the_main_sources(library, line):
    assert [found.rule for found in lint.lint_file(library(JAVA_SKILL, line))] == ["C12"]


@pytest.mark.parametrize("text", [
    "Builders live under `src/test/java`, never in `src/main/java`.",
    "A repo that already keeps clients under `src/main/java` keeps them there.",
    "<param>../orders-service/src/main/java</param>",
    '---\npaths:\n  - "**/src/main/java/**"\n---\n\nText.',
    fenced("java bad", "// src/main/java/pom/OrdersPage.java"),
])
def test_should_report_nothing_when_the_main_sources_are_not_the_home(library, text):
    assert lint.lint_file(library(JAVA_SKILL, text)) == []


def test_should_ignore_the_main_sources_when_the_file_is_not_java(library):
    assert lint.lint_file(library(CSHARP_SKILL, "The service keeps `src/main/java`.")) == []


# the marker, the stacks and the paths

@pytest.mark.parametrize("info, expected", [("csharp bad", []), ("csharp", ["C11"])])
def test_should_skip_only_a_fence_marked_bad_when_it_holds_a_finding(library, info, expected):
    path = library(CSHARP_SKILL, fenced(info, csharp_test("await Task.Delay(5000);")))

    assert [found.rule for found in lint.lint_file(path)] == expected


def test_should_read_one_language_when_the_shared_folder_is_linted_for_a_stack(library, capsys):
    shared = qa_samples.SHARED_SCOPE + "/SKILL.md"
    library(shared, fenced("csharp", "var id = 7;") + fenced("java", "Thread.sleep(100);"))

    status = lint.main(["--stack", "java"])

    assert (status, capsys.readouterr().out.split()[1]) == (1, "C11")


def test_should_leave_out_what_git_ignores_when_a_folder_is_linted(library):
    library(".gitignore", "worktrees/\n")
    library("qa/dotnet/worktrees/SKILL.md", fenced("csharp", "var id = 7;"))

    assert lint.main(["--stack", "dotnet"]) == 0


def test_should_walk_the_folder_when_it_is_outside_the_repository(tmp_path):
    (tmp_path / "suite").mkdir()
    (tmp_path / "suite" / "OrdersTests.cs").write_text("var id = 7;", encoding="utf-8")

    assert lint.main([str(tmp_path)]) == 1


@pytest.mark.parametrize("arguments", [["no/such/path"], ["--stack", "dotnet", "--baseline"]])
def test_should_exit_2_when_the_path_or_the_baseline_is_missing(library, arguments):
    assert lint.main(arguments) == 2


@pytest.mark.parametrize("arguments", [["--baseline"], ["--stack", "java", "--write-baseline", "tools"]])
def test_should_refuse_the_baseline_options_when_there_is_no_stack_or_a_path_is_given(arguments):
    with pytest.raises(SystemExit) as stopped:
        lint.main(arguments)

    assert stopped.value.code == 2


# exemptions

def test_should_drop_the_finding_when_an_exemption_gives_its_reason(library):
    library(CSHARP_SKILL, fenced("csharp", "var id = 7;"))
    library("tools/qa-sample-exempt-dotnet.txt", "# note\n\n%s C03 the generator needs it\n" % CSHARP_SKILL)

    assert lint.main(["--stack", "dotnet"]) == 0


def test_should_fail_when_an_exemption_has_no_reason(library, capsys):
    library(CSHARP_SKILL, fenced("csharp", "var id = 7;"))
    library("tools/qa-sample-exempt-dotnet.txt", "%s C03\n" % CSHARP_SKILL)

    status = lint.main(["--stack", "dotnet"])

    assert (status, "qa-sample-exempt-dotnet.txt:1" in capsys.readouterr().err) == (2, True)


def test_should_fail_when_an_exemption_matches_nothing(library, capsys):
    library(CSHARP_SKILL, fenced("csharp", "int id = 7;"))
    library("tools/qa-sample-exempt-dotnet.txt", "%s C03 the generator needs it\n" % CSHARP_SKILL)

    status = lint.main(["--stack", "dotnet"])

    assert (status, "matches nothing" in capsys.readouterr().out) == (1, True)


def test_should_not_judge_an_exemption_when_its_file_is_not_linted(library):
    other = library("qa/dotnet/skills/other/SKILL.md", "Text.")
    library("tools/qa-sample-exempt-dotnet.txt", "%s C03 the generator needs it\n" % CSHARP_SKILL)

    assert lint.main([other]) == 0


# baselines

def write_baseline(library, code):
    library(CSHARP_SKILL, fenced("csharp", code))
    return lint.main(["--stack", "dotnet", "--write-baseline"])


def recorded(tmp_path):
    return json.loads((tmp_path / "tools" / "qa-sample-baseline-dotnet.json").read_text(encoding="utf-8"))


def test_should_record_the_counts_when_there_is_no_baseline_yet(library, tmp_path):
    status = write_baseline(library, "var a = 1;\nvar b = 2;")

    assert (status, recorded(tmp_path)) == (0, {CSHARP_SKILL: {"C03": 2}})


@pytest.mark.parametrize("code, expected", [
    ("var a = 1;\nvar b = 2;", 0),
    ("var a = 1;", 0),
    ("var a = 1;\nvar b = 2;\nvar c = 3;", 1),
    ("var a = 1;\nThread.Sleep(5);", 1),
])
def test_should_fail_only_when_a_count_is_above_the_baseline(library, code, expected):
    write_baseline(library, "var a = 1;\nvar b = 2;")
    library(CSHARP_SKILL, fenced("csharp", code))

    assert lint.main(["--stack", "dotnet", "--baseline"]) == expected


def test_should_lower_the_baseline_when_a_count_fell(library, tmp_path):
    write_baseline(library, "var a = 1;\nvar b = 2;")

    status = write_baseline(library, "var a = 1;")

    assert (status, recorded(tmp_path)) == (0, {CSHARP_SKILL: {"C03": 1}})


def test_should_refuse_to_write_when_a_count_rose(library, tmp_path):
    write_baseline(library, "var a = 1;")

    status = write_baseline(library, "var a = 1;\nvar b = 2;")

    assert (status, recorded(tmp_path)) == (1, {CSHARP_SKILL: {"C03": 1}})


def test_should_count_a_sample_that_does_not_parse_when_the_baseline_is_written(library, tmp_path, monkeypatch):
    monkeypatch.setattr(lint, "parse_failures", lambda stack, files: [lint.Finding(CSHARP_SKILL, 4, "P01", "; expected")])

    write_baseline(library, "int a = 1")

    assert recorded(tmp_path) == {CSHARP_SKILL: {"P01": 1}}


# the parser

@pytest.mark.parametrize("language, text", [
    ("csharp", "public sealed record OrderDto(string Id);"),
    ("csharp", "using System;\n\n[Test]\npublic async Task Should_List_When_Placed()\n{\n    await page.OpenAsync();\n}"),
    ("csharp", "using System;\n\nint total = 7;\nreturn total;"),
    ("csharp", "public class {Resource}Client\n{\n    private const string Path = $\"/{id}\";\n}"),
    ("java", "package demo;\n\npublic record OrderDto(String id) {}"),
    ("java", "import java.util.List;\n\n@Test\npublic void Should_List_When_Placed() {\n    page.open();\n}"),
    ("java", "import java.util.List;\n\nList<String> ids = List.of();\nreturn ids;"),
])
def test_should_accept_a_sample_when_it_parses_as_a_file_as_members_or_as_statements(language, text):
    assert parse.parse([sample(language, text)]) == []


@pytest.mark.parametrize("language", ["csharp", "java"])
def test_should_report_the_line_when_a_sample_does_not_parse(language):
    broken = qa_samples.Sample("demo.md", 10, language, "int a = 1;\nint b = ;\nint c = 3;")

    assert [(found.path, found.line, found.rule) for found in parse.parse([broken])] == [("demo.md", 11, "P01")]


@pytest.mark.parametrize("known, expected", [(1, 0), (0, 1)])
def test_should_fail_only_on_a_new_failure_when_the_baseline_knows_the_file(library, known, expected):
    path = library(JAVA_SKILL, fenced("java", "int b = ;"))
    library("tools/qa-sample-baseline-java.json", json.dumps({JAVA_SKILL: {"P01": known}}))

    assert parse.main([path]) == expected


def test_should_exit_2_when_the_parser_program_is_not_installed(library, monkeypatch):
    path = library(JAVA_SKILL, fenced("java", "int b = 1;"))
    monkeypatch.setitem(parse.COMMANDS, "java", ["no-such-java"])

    assert parse.main([path]) == 2


def test_should_exit_2_when_the_parser_program_fails(library, monkeypatch):
    path = library(JAVA_SKILL, fenced("java", "int b = 1;"))
    monkeypatch.setitem(parse.COMMANDS, "java", [sys.executable, "-c", "raise SystemExit(3)"])

    assert parse.main([path]) == 2
