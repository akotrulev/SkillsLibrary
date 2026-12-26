using Microsoft.AspNetCore.Http;
using Samples.Caching;

namespace Samples.Tests.Caching;

public sealed class ConditionalResultsTests
{
    [TestCase("\"7\"", 304)]
    [TestCase("W/\"7\"", 304)]
    [TestCase("\"6\", \"7\"", 304)]
    [TestCase("\"6\"", 200)]
    [TestCase(null, 200)]
    public void Should_AnswerByVersion_When_TheClientSendsWhatItHas(string? sent, int expected)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.IfNoneMatch = sent;

        var result = http.OkUnlessKnown(7, "body");

        Assert.That(((IStatusCodeHttpResult)result).StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public void Should_LetTheClientKeepAndRecheck_When_TheVersionIsSent()
    {
        var http = new DefaultHttpContext();

        http.OkUnlessKnown(7, "body");

        Assert.That(
            (http.Response.Headers.ETag.ToString(), http.Response.Headers.CacheControl.ToString()),
            Is.EqualTo(("\"7\"", "no-cache, private")));
    }
}
