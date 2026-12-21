using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Example.UiTests.Pages;

public sealed class SessionsPage
{
    private readonly IPage _page;
    private readonly ILocator _cards;

    public SessionsPage(IPage page)
    {
        _page = page;
        _cards = page.GetByTestId("Sessions.Card");
    }

    public async Task GoToAsync()
    {
        await _page.GotoAsync("/sessions");
        await Expect(_page.Locator("body")).ToHaveAttributeAsync("data-hydrated", "true");
    }

    public async Task<SessionPage> OpenAsync(string title)
    {
        await _cards.Filter(new() { HasText = title }).ClickAsync();
        return new SessionPage(_page);
    }
}
