package com.example.apitests.tests;

import com.example.apitests.clients.OrderClient;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import io.qameta.allure.TmsLink;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;

@Feature("Orders")
public class OrderOwnershipTest extends BaseApiTest {
    private OrderClient ownerOrderClient;
    private OrderClient otherCustomerOrderClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() {
        TokenProvider tokens = new TokenProvider();
        ownerOrderClient = new OrderClient(tokens.tokenFor(TokenProvider.ANA));
        otherCustomerOrderClient = new OrderClient(tokens.tokenFor(TokenProvider.BORIS));
    }

    @Test(groups = {"orders", "critical"})
    @TmsLink("TC-ORD-003")
    public void Should_HideTheOrder_When_ItBelongsToAnotherCustomer() {
        OrderDto order = ownerOrderClient.create(new NewOrderDto(1), HttpStatus.SC_CREATED);
        cleanup.register("order " + order.id(), () -> ownerOrderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT));

        Response response = otherCustomerOrderClient.getById(order.id());

        Assert.assertEquals(response.statusCode(), HttpStatus.SC_NOT_FOUND, "status, with body " + response.asString());
    }
}
