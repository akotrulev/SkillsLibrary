using Example.UiTests.Components.Controls;
using Microsoft.Playwright;

namespace Example.UiTests.Pages;

public sealed class BookingsPage
{
    public BookingsPage(IPage page)
    {
        Bookings = new DataGrid(page.GetByTestId("Bookings.Grid"));
    }

    public DataGrid Bookings { get; }
}
