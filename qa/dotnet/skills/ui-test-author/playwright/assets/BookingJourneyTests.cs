using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Booking")]
[AllureStory("A member books a session")]
[Category("booking")]
public class BookingJourneyTests : BaseTest
{
    private readonly TeardownRegistry _cleanup = new();
    private SessionsClient _sessionsClient = null!;
    private SessionsPage _sessionsPage = null!;
    private string _sessionTitle = null!;
    private string _sessionLocation = null!;

    public override BrowserNewContextOptions ContextOptions()
    {
        BrowserNewContextOptions options = base.ContextOptions();
        options.StorageStatePath = AuthSetup.UserState;
        return options;
    }

    [SetUp]
    public async Task SeedSessionAndOpenSessions()
    {
        _sessionsClient = new SessionsClient(Page.APIRequest);
        _sessionTitle = $"Sculpture masterclass {Guid.NewGuid():N}";
        _sessionLocation = await _sessionsClient.CreateAsync(new Session(_sessionTitle, Credits: 3, Seats: 6, SeatsTaken: 4));
        _cleanup.Register(() => _sessionsClient.DeleteAsync(_sessionLocation));

        _sessionsPage = new SessionsPage(Page);
        await _sessionsPage.GoToAsync();
    }

    [TearDown]
    public Task DeleteSession() => _cleanup.RunAsync();

    [Test]
    [Category("smoke")]
    [AllureTms("E2E-001")]
    public async Task Should_ConfirmTheBooking_When_AMemberBooksASession()
    {
        SessionPage sessionPage = await _sessionsPage.OpenAsync(_sessionTitle);
        await Expect(sessionPage.SeatsLeft, $"seats left of {_sessionTitle} before booking").ToHaveTextAsync("2 seats left");

        await sessionPage.BookAsync();
        BookingsPage bookingsPage = await sessionPage.OpenMyBookingsAsync();

        ILocator status = await bookingsPage.Bookings.Row(_sessionTitle).CellAsync("Status");
        await Expect(status, $"status of the booking of {_sessionTitle}").ToHaveTextAsync("Confirmed");
        await Expect(bookingsPage.Bookings.RowsOf(_sessionTitle), $"bookings of {_sessionTitle}").ToHaveCountAsync(1);
        Session session = await _sessionsClient.GetAsync(_sessionLocation);
        Assert.That(session.SeatsTaken, Is.EqualTo(5), $"seats taken of {_sessionTitle}");
    }
}
