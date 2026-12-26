package com.example.apitests.support;

import com.example.apitests.clients.AdminOrderClient;
import com.example.apitests.clients.OrderClient;
import com.example.apitests.flows.ShippingFlow;
import io.restassured.response.Response;

import java.util.UUID;

public class TestContext {
    private final TeardownRegistry cleanup = new TeardownRegistry();
    private OrderClient orders;
    private ShippingFlow shipping;
    private UUID orderId;
    private Response lastChange;

    public void signIn(String customerToken, String operatorToken) {
        orders = new OrderClient(customerToken);
        shipping = new ShippingFlow(new AdminOrderClient(operatorToken));
    }

    public TeardownRegistry cleanup() {
        return cleanup;
    }

    public OrderClient orders() {
        return orders;
    }

    public ShippingFlow shipping() {
        return shipping;
    }

    public UUID orderId() {
        return orderId;
    }

    public void setOrderId(UUID orderId) {
        this.orderId = orderId;
    }

    public Response lastChange() {
        return lastChange;
    }

    public void setLastChange(Response lastChange) {
        this.lastChange = lastChange;
    }
}
