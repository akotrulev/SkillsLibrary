using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Support;
using NUnit.Framework;

namespace Example.ApiTests.Access;

[AllureFeature("Access")]
public sealed class RouteAccessTests : BaseApiTest
{
    private TokenProvider _tokens = null!;

    [OneTimeSetUp]
    public void OpenTokenProvider() => _tokens = new TokenProvider();

    [OneTimeTearDown]
    public void CloseTokenProvider() => _tokens.Dispose();

    [Test]
    [Category("critical")]
    public async Task Should_RefuseEveryClosedRoute_When_TheCallerHasNoToken()
    {
        using RouteAccessProbe routeAccessProbe = new(token: string.Empty);

        RouteWalk walk = await routeAccessProbe.WalkWithoutTokenAsync();

        Assert.Multiple(() =>
        {
            Assert.That(walk.RoutesChecked, Is.Not.Zero, "routes walked");
            Assert.That(walk.Findings, Is.Empty, walk.Report);
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_RefuseEveryOperatorRoute_When_TheCallerIsACustomer()
    {
        using RouteAccessProbe routeAccessProbe = new(await _tokens.GetTokenAsync(TokenProvider.Ana));

        RouteWalk walk = await routeAccessProbe.WalkAsRoleAsync("customer");

        Assert.Multiple(() =>
        {
            Assert.That(walk.RoutesChecked, Is.Not.Zero, "routes walked");
            Assert.That(walk.Findings, Is.Empty, walk.Report);
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_RefuseEveryCustomerRoute_When_TheCallerIsAnOperator()
    {
        using RouteAccessProbe routeAccessProbe = new(await _tokens.GetTokenAsync(TokenProvider.Olga));

        RouteWalk walk = await routeAccessProbe.WalkAsRoleAsync("operator");

        Assert.Multiple(() =>
        {
            Assert.That(walk.RoutesChecked, Is.Not.Zero, "routes walked");
            Assert.That(walk.Findings, Is.Empty, walk.Report);
        });
    }

    [Test]
    [Category("critical")]
    public async Task Should_HaveAPolicyForEveryRoute_When_TheApiDocumentIsRead()
    {
        using RouteAccessProbe routeAccessProbe = new(token: string.Empty);

        RouteWalk walk = await routeAccessProbe.FindUnlistedRoutesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(walk.RoutesChecked, Is.Not.Zero, "routes read");
            Assert.That(walk.Findings, Is.Empty, walk.Report);
        });
    }
}
