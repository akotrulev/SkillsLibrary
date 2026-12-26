using Samples.Performance;

namespace Samples.Tests.Performance;

public sealed class StatementLineTests
{
    [TestCase("INV-1;1099900", "INV-1", 1099900)]
    [TestCase("INV-2;-50", "INV-2", -50)]
    [TestCase(";7", "", 7)]
    public void Should_ReadReferenceAndAmount_When_TheLineIsValid(string line, string reference, long amount) =>
        Assert.That(StatementLine.Parse(line), Is.EqualTo(new StatementLine(reference, amount)));

    [TestCase("INV-1")]
    [TestCase("INV-1;")]
    [TestCase("INV-1;12.50")]
    [TestCase("INV-1;5;6")]
    public void Should_Refuse_When_TheLineIsNotReferenceAndAmount(string line) =>
        Assert.Throws<FormatException>(() => StatementLine.Parse(line));
}
