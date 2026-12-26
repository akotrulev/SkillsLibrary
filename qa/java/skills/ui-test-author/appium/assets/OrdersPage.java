package com.example.mobiletests.pages;

import io.appium.java_client.AppiumDriver;
import org.testng.Assert;

public final class OrdersPage extends BaseAppiumPage {
    private static final String LIST_ID = "Orders.List";

    public OrdersPage(AppiumDriver driver) {
        super(driver);
    }

    @Override
    public void verifyPageLoaded() {
        Assert.assertTrue(isTestIdVisible(LIST_ID), "Expected OrdersPage to be visible but the orders list was not found");
    }

    public OrderRow row(String orderNumber) {
        return new OrderRow(driver, orderNumber);
    }
}
