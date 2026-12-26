package com.example.uitests.tests;

import com.example.uitests.clients.NewOrder;
import com.example.uitests.clients.OrdersClient;
import com.example.uitests.pages.OrdersPage;
import com.example.uitests.support.AuthSetup;
import com.example.uitests.support.BaseTest;
import com.microsoft.playwright.Browser;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;

import java.time.LocalDate;
import java.util.Set;
import java.util.UUID;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

@Feature("Orders")
public class OrdersTest extends BaseTest {
    private static final LocalDate PLACED_ON = LocalDate.of(2026, 3, 14);

    private OrdersPage ordersPage;
    private String orderNumber;

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return new Browser.NewContextOptions().setStorageStatePath(AuthSetup.USER_STATE);
    }

    @BeforeMethod(alwaysRun = true)
    public void seedOrderAndOpenOrders() {
        OrdersClient ordersClient = new OrdersClient(page.request());
        orderNumber = "ORD-" + UUID.randomUUID();
        String orderLocation = ordersClient.create(new NewOrder(orderNumber, PLACED_ON, "Pending"));
        cleanup.register("order " + orderNumber, () -> ordersClient.delete(orderLocation));

        ordersPage = new OrdersPage(page);
        ordersPage.goTo();
    }

    @Test(groups = {"orders", "critical"})
    public void Should_ListTheOrder_When_FilteredByItsPlacedDate() {
        ordersPage.placedOn().select(PLACED_ON);

        assertThat(ordersPage.order(orderNumber).cell("Status")).hasText("Pending");
    }

    @Test(groups = {"orders", "regression"})
    public void Should_ListOnlyOrdersPlacedThatDay_When_FilteredByPlacedDate() {
        ordersPage.placedOn().select(PLACED_ON);

        Set<String> placedOnDates = ordersPage.distinctOrderValues("Placed on");
        Assert.assertEquals(placedOnDates, Set.of("2026-03-14"), "Placed on of the listed orders: " + placedOnDates);
    }
}
