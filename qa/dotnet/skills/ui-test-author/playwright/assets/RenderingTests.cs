using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Support;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Orders")]
[Category("orders")]
public class RenderingTests : BaseTest
{
    private PageHtmlClient _pageHtmlClient = null!;

    public override BrowserNewContextOptions ContextOptions()
    {
        BrowserNewContextOptions options = base.ContextOptions();
        options.StorageStatePath = AuthSetup.UserState;
        return options;
    }

    [SetUp]
    public void CreatePageHtmlClient()
    {
        _pageHtmlClient = new PageHtmlClient(Page.APIRequest);
    }

    [Test]
    [Category("regression")]
    public async Task Should_RenderOrdersGridInRawHtml_When_OrdersPageIsServerRendered()
    {
        PageHtml html = await _pageHtmlClient.GetAsync("/orders");

        Assert.That(html.Markup, Does.Contain("data-testid=\"Orders.Grid\""), "raw HTML of /orders");
    }

    [Test]
    [Category("regression")]
    public async Task Should_MarkOrdersHtmlPrivate_When_OrdersPageIsPersonalised()
    {
        PageHtml html = await _pageHtmlClient.GetAsync("/orders");

        Assert.That(html.CacheControl, Does.Contain("private"), "Cache-Control of /orders");
    }
}
