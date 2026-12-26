using System.Globalization;
using Samples.Api;
using Samples.Persistence;

namespace Samples.Tests.Api;

public sealed class PageTokenTests
{
    private const string Text = "639163440000000010_0198c0de000070008000000000000001";

    private static readonly OrderListItem Last = new(
        Guid.Parse("0198c0de-0000-7000-8000-000000000001"),
        OrderStatus.Pending,
        1050,
        "SEK",
        new DateTimeOffset(639163440000000010, TimeSpan.Zero));

    [Test]
    public void Should_ReadBackTheCursor_When_TheTokenWasIssuedHere()
    {
        PageToken.TryParse(Text, CultureInfo.InvariantCulture, out var token);

        Assert.That(token, Is.EqualTo(new PageToken(new OrderCursor(Last.PlacedAt, Last.Id))));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("639163440000000010")]
    [TestCase("-1_0198c0de000070008000000000000001")]
    [TestCase("9223372036854775807_0198c0de000070008000000000000001")]
    [TestCase("639163440000000010_1 OR 1=1")]
    [TestCase("639163440000000010_0198c0de000070008000000000000001_1")]
    public void Should_RefuseTheToken_When_ItIsMalformed(string? text) =>
        Assert.That(PageToken.TryParse(text, CultureInfo.InvariantCulture, out _), Is.False);

    [Test]
    public void Should_PointAtTheLastRow_When_ThePageIsFull() =>
        Assert.That(OrderPage.Of([Last], take: 1).Next, Is.EqualTo(Text));

    [Test]
    public void Should_EndTheList_When_ThePageIsNotFull() =>
        Assert.That(OrderPage.Of([Last], take: 2).Next, Is.Null);
}
