package com.example.uitests.pages;

import com.microsoft.playwright.Locator;
import com.microsoft.playwright.Page;

public final class SessionPage {
    private final Page page;
    private final Locator book;
    private final Locator myBookings;
    private final Locator seatsLeft;

    public SessionPage(Page page) {
        this.page = page;
        this.book = page.getByTestId("Session.Book");
        this.myBookings = page.getByTestId("Session.MyBookings");
        this.seatsLeft = page.getByTestId("Session.SeatsLeft").describe("Seats left");
    }

    public void book() {
        book.click();
    }

    public BookingsPage openMyBookings() {
        myBookings.click();
        return new BookingsPage(page);
    }

    public Locator seatsLeft() {
        return seatsLeft;
    }
}
