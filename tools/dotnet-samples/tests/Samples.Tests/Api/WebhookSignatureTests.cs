using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class WebhookSignatureTests
{
    private const long SentAt = 1796040000;
    private const string Signature = "64398c418c5d153f4aeaa5695267b3874052821d121b0f02a890c2854beef3c5";

    private static readonly byte[] Body = """{"id":"evt_1","amount":1050}"""u8.ToArray();

    [TestCase(0)]
    [TestCase(300)]
    [TestCase(-300)]
    public void Should_AcceptTheMessage_When_ItIsSignedAndRecent(int secondsLater) =>
        Assert.That(IsValid("1796040000", Signature, Body, secondsLater), Is.True);

    [TestCase(301)]
    [TestCase(-301)]
    public void Should_RefuseTheMessage_When_TheSignatureIsStale(int secondsLater) =>
        Assert.That(IsValid("1796040000", Signature, Body, secondsLater), Is.False);

    [Test]
    public void Should_RefuseTheMessage_When_TheBodyWasChanged() =>
        Assert.That(IsValid("1796040000", Signature, """{"id":"evt_1","amount":9999}"""u8.ToArray()), Is.False);

    [TestCase("1796040001", Signature)]
    [TestCase("1796040000", "0000000000000000000000000000000000000000000000000000000000000000")]
    [TestCase("1796040000", "short")]
    [TestCase("1796040000", null)]
    [TestCase(null, Signature)]
    [TestCase("", Signature)]
    [TestCase("99999999999999999999", Signature)]
    public void Should_RefuseTheMessage_When_AHeaderIsWrong(string? timestamp, string? signature) =>
        Assert.That(IsValid(timestamp, signature, Body), Is.False);

    private static bool IsValid(string? timestamp, string? signature, byte[] body, int secondsLater = 0)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeSeconds(SentAt + secondsLater));
        var options = Options.Create(new WebhookOptions { Secret = "whsec_0123456789abcdef0123456789abcdef" });
        return new WebhookSignature(options, clock).IsValid(timestamp, signature, body);
    }
}
