package com.example.uitests.tests;

import com.example.uitests.pages.LoginPage;
import com.example.uitests.pages.ProductPage;
import com.example.uitests.support.BaseTest;
import com.microsoft.playwright.BrowserType;
import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.BeforeMethod;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.util.List;
import java.util.Map;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

@Feature("WebMCP")
public class WebMcpTest extends BaseTest {
    private static final String ADD_TO_CART = "add_to_cart";
    private static final String SKU = "sku-123";
    private static final int TIMEOUT_MS = 10_000;

    private ProductPage productPage;
    private LoginPage loginPage;

    @Override
    protected BrowserType.LaunchOptions launchOptions() {
        return new BrowserType.LaunchOptions().setArgs(List.of("--enable-features=WebMCP"));
    }

    @BeforeMethod(alwaysRun = true)
    public void openProductPage() {
        productPage = new ProductPage(page);
        loginPage = new LoginPage(page);
        productPage.goTo(SKU);
    }

    @Test(groups = {"webmcp", "regression"})
    public void Should_DeclareAnObjectSchema_When_AddToCartIsRegistered() {
        Map<?, ?> schema = productPage.inputSchema(ADD_TO_CART, TIMEOUT_MS);

        SoftAssert softly = new SoftAssert();
        softly.assertEquals(schema.get("type"), "object", "type in the add_to_cart inputSchema " + schema);
        softly.assertEquals(schema.get("required"), List.of("sku", "quantity"), "required in the add_to_cart inputSchema " + schema);
        softly.assertAll();
    }

    @Test(groups = {"webmcp", "regression"})
    public void Should_UpdateCartBadge_When_AddToCartIsCalledWithValidInput() {
        productPage.callTool(ADD_TO_CART, Map.of("sku", SKU, "quantity", 2), TIMEOUT_MS);

        assertThat(productPage.cartBadge()).hasText("2");
    }

    @Test(groups = {"webmcp", "regression"})
    public void Should_ReturnIsError_When_QuantityIsNegative() {
        Map<?, ?> result = productPage.callTool(ADD_TO_CART, Map.of("sku", SKU, "quantity", -1), TIMEOUT_MS);

        Assert.assertEquals(result.get("isError"), true, "isError in the add_to_cart result for quantity -1: " + result);
    }

    @Test(groups = {"webmcp", "regression"})
    public void Should_DropAddToCart_When_UserLeavesTheProductPage() {
        productPage.registeredTool(ADD_TO_CART, TIMEOUT_MS);
        loginPage.goTo();

        List<String> names = productPage.toolNamesAfterRemoval(ADD_TO_CART, TIMEOUT_MS);
        Assert.assertFalse(names.contains(ADD_TO_CART), "add_to_cart is among the tools after leaving the product page: " + names);
    }
}
