package com.example.apitests.clients;

import com.example.apitests.models.OrderDto;
import io.restassured.response.Response;

import java.util.UUID;

public final class AdminOrderClient extends BaseApiClient {
    private static final String PACK_PATH = "/admin/orders/{id}/pack";
    private static final String SHIP_PATH = "/admin/orders/{id}/ship";

    public AdminOrderClient(String token) {
        super(token);
    }

    public Response pack(UUID id) {
        return spec().pathParam("id", id).post(PACK_PATH);
    }

    public OrderDto pack(UUID id, int expectedStatus) {
        return read(pack(id), expectedStatus, OrderDto.class);
    }

    public Response ship(UUID id) {
        return spec().pathParam("id", id).post(SHIP_PATH);
    }

    public OrderDto ship(UUID id, int expectedStatus) {
        return read(ship(id), expectedStatus, OrderDto.class);
    }
}
