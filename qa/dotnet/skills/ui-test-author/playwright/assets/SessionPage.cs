using Microsoft.Playwright;

namespace Example.UiTests.Pages;

public sealed class SessionPage
{
    private readonly IPage _page;
    private readonly ILocator _book;
    private readonly ILocator _myBookings;

    public SessionPage(IPage page)
    {
        _page = page;
        _book = page.GetByTestId("Session.Book");
        _myBookings = page.GetByTestId("Session.MyBookings");
        SeatsLeft = page.GetByTestId("Session.SeatsLeft").Describe("Seats left");
    }

    public ILocator SeatsLeft { get; }

    public async Task BookAsync() => await _book.ClickAsync();

    public async Task<BookingsPage> OpenMyBookingsAsync()
    {
        await _myBookings.ClickAsync();
        return new BookingsPage(_page);
    }
}
