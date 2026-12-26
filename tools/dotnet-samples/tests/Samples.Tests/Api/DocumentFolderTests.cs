using Samples.Api;

namespace Samples.Tests.Api;

public sealed class DocumentFolderTests
{
    private readonly DocumentFolder _folder = new("/srv/documents");

    [TestCase("invoice.pdf", "/srv/documents/invoice.pdf")]
    [TestCase("2026/invoice.pdf", "/srv/documents/2026/invoice.pdf")]
    [TestCase("2026/../invoice.pdf", "/srv/documents/invoice.pdf")]
    public void Should_ReturnThePath_When_TheNameStaysInside(string name, string expected) =>
        Assert.That(_folder.PathOf(name), Is.EqualTo(expected));

    [TestCase("../secrets.json")]
    [TestCase("2026/../../secrets.json")]
    [TestCase("../documents-old/invoice.pdf")]
    [TestCase("/etc/passwd")]
    [TestCase("")]
    [TestCase(".")]
    [TestCase("..")]
    [TestCase("invoice.pdf\0.png")]
    public void Should_RefuseTheName_When_ItLeavesTheFolder(string name) =>
        Assert.That(_folder.PathOf(name), Is.Null);
}
