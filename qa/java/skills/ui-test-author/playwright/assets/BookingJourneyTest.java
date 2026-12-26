package com.example.uitests.tests;

import com.example.uitests.clients.Session;
import com.example.uitests.clients.SessionsClient;
import com.example.uitests.pages.BookingsPage;
import com.example.uitests.pages.SessionPage;
import com.example.uitests.pages.SessionsPage;
import com.example.uitests.support.AuthSetup;
import com.example.uitests.support.BaseTest;
import com.microsoft.playwright.Browser;
import io.qameta.allure.Feature;
import io.qameta.allure.Story;
import io.qameta.allure.TmsLink;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;

import java.util.UUID;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

@Feature("Booking")
@Story("A member books a session")
public class BookingJourneyTest extends BaseTest {
    private SessionsClient sessionsClient;
    private SessionsPage sessionsPage;
    private String sessionTitle;
    private String sessionLocation;

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return new Browser.NewContextOptions().setStorageStatePath(AuthSetup.USER_STATE);
    }

    @BeforeMethod(alwaysRun = true)
    public void seedSessionAndOpenSessions() {
        sessionsClient = new SessionsClient(page.request());
        sessionTitle = "Sculpture masterclass " + UUID.randomUUID();
        sessionLocation = sessionsClient.create(new Session(sessionTitle, 3, 6, 4));
        cleanup.register("session " + sessionTitle, () -> sessionsClient.delete(sessionLocation));

        sessionsPage = new SessionsPage(page);
        sessionsPage.goTo();
    }

    @Test(groups = {"booking", "smoke"})
    @TmsLink("E2E-001")
    public void Should_ConfirmTheBooking_When_AMemberBooksASession() {
        SessionPage sessionPage = sessionsPage.open(sessionTitle);
        assertThat(sessionPage.seatsLeft()).hasText("2 seats left");

        sessionPage.book();
        BookingsPage bookingsPage = sessionPage.openMyBookings();

        assertThat(bookingsPage.booking(sessionTitle).cell("Status")).hasText("Confirmed");
        assertThat(bookingsPage.bookingsOf(sessionTitle)).hasCount(1);
        Session session = sessionsClient.get(sessionLocation);
        Assert.assertEquals(session.seatsTaken(), 5, "seats taken of " + sessionTitle);
    }
}
