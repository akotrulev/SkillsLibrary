package com.example.uitests.clients;

import com.microsoft.playwright.APIRequestContext;

public final class OrdersClient extends BaseApiClient {
    private static final String ORDERS_PATH = "/api/orders";

    public OrdersClient(APIRequestContext request) {
        super(request);
    }

    public String create(NewOrder order) {
        return create(ORDERS_PATH, order);
    }

    public void delete(String location) {
        remove(location);
    }
}
