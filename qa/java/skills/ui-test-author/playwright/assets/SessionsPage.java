package com.example.uitests.pages;

import com.microsoft.playwright.Locator;
import com.microsoft.playwright.Page;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

public final class SessionsPage {
    private final Page page;
    private final Locator cards;

    public SessionsPage(Page page) {
        this.page = page;
        this.cards = page.getByTestId("Sessions.Card");
    }

    public void goTo() {
        page.navigate("/sessions");
        assertThat(page.locator("body")).hasAttribute("data-hydrated", "true");
    }

    public SessionPage open(String title) {
        cards.filter(new Locator.FilterOptions().setHasText(title)).click();
        return new SessionPage(page);
    }
}
