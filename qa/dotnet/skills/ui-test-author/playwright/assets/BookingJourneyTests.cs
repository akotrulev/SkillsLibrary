using Allure.Net.Commons;
using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Booking")]
public class BookingJourneyTests : BaseTest
{
    private SessionsClient _sessions = null!;
    private SessionsPage _sessionsPage = null!;
    private string _sessionTitle = null!;
    private string _sessionLocation = null!;

    public override BrowserNewContextOptions ContextOptions()
    {
        var options = base.ContextOptions();
        options.StorageStatePath = AuthSetup.UserState;
        return options;
    }

    [SetUp]
    public async Task SeedSessionAndOpenSessions()
    {
        _sessions = new SessionsClient(Page.APIRequest);
        _sessionTitle = $"Sculpture masterclass {Guid.NewGuid():N}";
        _sessionLocation = await _sessions.CreateAsync(new NewSession(_sessionTitle, Credits: 3, Seats: 6, SeatsTaken: 4));

        _sessionsPage = new SessionsPage(Page);
        await _sessionsPage.GoToAsync();
    }

    [TearDown]
    public async Task DeleteSession()
    {
        await _sessions.DeleteAsync(_sessionLocation);
    }

    [Test]
    [Category("booking")]
    [Category("smoke")]
    [AllureStory("E2E-001 — a member books a session")]
    [AllureSeverity(SeverityLevel.critical)]
    public async Task Should_ListBookingAsConfirmedAndTakeOneSeat_When_MemberBooksSession()
    {
        var sessionPage = await _sessionsPage.OpenAsync(_sessionTitle);
        await Expect(sessionPage.SeatsLeft, $"seats left of {_sessionTitle} before booking").ToHaveTextAsync("2 seats left");

        await sessionPage.BookAsync();
        var bookingsPage = await sessionPage.OpenMyBookingsAsync();

        var status = await bookingsPage.Bookings.Row(_sessionTitle).CellAsync("Status");
        await Expect(status, $"status of the booking of {_sessionTitle}").ToHaveTextAsync("Confirmed");
        await Expect(bookingsPage.Bookings.DataRows.Filter(new() { HasText = _sessionTitle }), $"bookings of {_sessionTitle}").ToHaveCountAsync(1);
        var session = await _sessions.GetAsync(_sessionLocation);
        Assert.That(session.SeatsTaken, Is.EqualTo(5), $"seats taken of {_sessionTitle}");
    }
}
