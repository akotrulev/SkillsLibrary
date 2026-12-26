package com.example.apitests.tests;

import com.example.apitests.clients.OrderClient;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.models.ErrorDto;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import io.qameta.allure.TmsLink;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.math.BigDecimal;

@Feature("Orders")
public class OrderRuleTest extends BaseApiTest {
    private OrderClient orderClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        orderClient = new OrderClient(new TokenProvider().tokenFor(TokenProvider.ANA));
    }

    @DataProvider
    public Object[][] tierPrices() {
        return new Object[][] {
                {4, new BigDecimal("80.00")},
                {5, new BigDecimal("95.00")},
                {9, new BigDecimal("171.00")},
                {10, new BigDecimal("180.00")},
        };
    }

    @Test(dataProvider = "tierPrices", groups = {"orders", "critical"})
    @TmsLink("TC-ORD-001")
    public void Should_ChargeTheTierPrice_When_QuantityReachesTheTier(int quantity, BigDecimal expectedTotal) {
        OrderDto order = orderClient.create(new NewOrderDto(quantity), HttpStatus.SC_CREATED);
        cleanup.register("order " + order.id(), () -> orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));

        Assert.assertEquals(order.total(), expectedTotal, "total of " + quantity + " units");
    }

    @Test(groups = {"orders", "critical"})
    @TmsLink("TC-ORD-002")
    public void Should_RefuseTheQuantity_When_ItIsAboveTheCap() {
        OrderDto order = orderClient.create(new NewOrderDto(5), HttpStatus.SC_CREATED);
        cleanup.register("order " + order.id(), () -> orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));

        Response refusal = orderClient.changeQuantity(order.id(), 21);

        ErrorDto error = orderClient.readError(refusal, HttpStatus.SC_UNPROCESSABLE_ENTITY);
        OrderDto unchanged = orderClient.getById(order.id(), HttpStatus.SC_OK);
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(error.type(), "quantity-cap", "reason of the refusal");
        softly.assertEquals(unchanged.quantity(), 5, "quantity after the refusal");
        softly.assertAll();
    }
}
