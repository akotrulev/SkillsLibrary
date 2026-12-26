package com.example.apitests.clients;

import com.example.apitests.models.DeliveryNoteDto;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.models.QuantityDto;
import io.restassured.http.ContentType;
import io.restassured.response.Response;

import java.util.UUID;

public final class OrderClient extends BaseApiClient {
    private static final String ORDERS_PATH = "/orders";
    private static final String ORDER_PATH = "/orders/{id}";
    private static final String QUANTITY_PATH = "/orders/{id}/quantity";
    private static final String DELIVERY_NOTE_PATH = "/orders/{id}/delivery-note";

    public OrderClient(String token) {
        super(token);
    }

    public Response create(NewOrderDto order) {
        return spec().contentType(ContentType.JSON).body(order).post(ORDERS_PATH);
    }

    public OrderDto create(NewOrderDto order, int expectedStatus) {
        return read(create(order), expectedStatus, OrderDto.class);
    }

    public Response getById(UUID id) {
        return spec().pathParam("id", id).get(ORDER_PATH);
    }

    public OrderDto getById(UUID id, int expectedStatus) {
        return read(getById(id), expectedStatus, OrderDto.class);
    }

    public Response changeQuantity(UUID id, int quantity) {
        return spec().pathParam("id", id).contentType(ContentType.JSON).body(new QuantityDto(quantity)).put(QUANTITY_PATH);
    }

    public Response changeDeliveryNote(UUID id, String deliveryNote) {
        return spec().pathParam("id", id).contentType(ContentType.JSON).body(new DeliveryNoteDto(deliveryNote)).put(DELIVERY_NOTE_PATH);
    }

    public Response remove(UUID id) {
        return spec().pathParam("id", id).delete(ORDER_PATH);
    }

    public void remove(UUID id, int expectedStatus) {
        assertStatus(remove(id), expectedStatus);
    }
}
