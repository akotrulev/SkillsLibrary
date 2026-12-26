package com.example.uitests.pages;

import com.example.uitests.components.controls.DataGrid;
import com.example.uitests.components.controls.GridRow;
import com.microsoft.playwright.Locator;
import com.microsoft.playwright.Page;

public final class BookingsPage {
    private final DataGrid bookings;

    public BookingsPage(Page page) {
        this.bookings = new DataGrid(page.getByTestId("Bookings.Grid"));
    }

    public GridRow booking(String sessionTitle) {
        return bookings.row(sessionTitle);
    }

    public Locator bookingsOf(String sessionTitle) {
        return bookings.rowsOf(sessionTitle);
    }
}
