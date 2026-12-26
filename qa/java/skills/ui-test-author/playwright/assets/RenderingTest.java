package com.example.uitests.tests;

import com.example.uitests.clients.PageHtmlClient;
import com.example.uitests.clients.PageHtmlClient.PageHtml;
import com.example.uitests.support.AuthSetup;
import com.example.uitests.support.BaseTest;
import com.microsoft.playwright.Browser;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;

@Feature("Orders")
public class RenderingTest extends BaseTest {
    private PageHtmlClient pageHtml;

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return new Browser.NewContextOptions().setStorageStatePath(AuthSetup.USER_STATE);
    }

    @BeforeMethod(alwaysRun = true)
    public void createPageHtmlClient() {
        pageHtml = new PageHtmlClient(page.request());
    }

    @Test(groups = {"orders", "regression"})
    public void Should_RenderOrdersGridInRawHtml_When_OrdersPageIsServerRendered() {
        PageHtml html = pageHtml.get("/orders");

        Assert.assertTrue(html.contains("data-testid=\"Orders.Grid\""), "Orders.Grid is in the raw HTML of /orders");
    }

    @Test(groups = {"orders", "regression"})
    public void Should_MarkOrdersHtmlPrivate_When_OrdersPageIsPersonalised() {
        PageHtml html = pageHtml.get("/orders");

        Assert.assertTrue(html.hasCacheDirective("private"), "private is in Cache-Control of /orders: " + html.cacheControl());
    }
}
