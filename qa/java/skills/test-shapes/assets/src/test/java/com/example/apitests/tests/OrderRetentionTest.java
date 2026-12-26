package com.example.apitests.tests;

import com.example.apitests.clients.OrderClient;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.db.DataSourceFactory;
import com.example.apitests.db.OrderDbProbe;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import io.qameta.allure.TmsLink;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;

@Feature("Order retention")
public class OrderRetentionTest extends BaseApiTest {
    private OrderClient orderClient;
    private OrderDbProbe orderDbProbe;

    @BeforeClass(alwaysRun = true)
    public void signInAndConnect() {
        orderClient = new OrderClient(new TokenProvider().tokenFor(TokenProvider.ANA));
        orderDbProbe = new OrderDbProbe(new DataSourceFactory().create());
    }

    @Test(groups = {"database", "regression"})
    @TmsLink("TC-ORD-004")
    public void Should_KeepTheOrderForAudit_When_TheCustomerDeletesIt() {
        OrderDto order = orderClient.create(new NewOrderDto(1), HttpStatus.SC_CREATED);

        orderClient.remove(order.id(), HttpStatus.SC_NO_CONTENT);

        boolean isKeptAsDeleted = orderDbProbe.isKeptAsDeleted(order.id());
        Assert.assertTrue(isKeptAsDeleted, "order " + order.id() + " is kept, marked as deleted");
    }
}
