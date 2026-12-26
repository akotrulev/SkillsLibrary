package com.example.apitests.clients;

import com.example.apitests.models.HealthDto;
import io.restassured.response.Response;

public final class HealthClient extends BaseApiClient {
    private static final String HEALTH_PATH = "/health";

    public HealthClient() {
        super("");
    }

    public Response get() {
        return spec().get(HEALTH_PATH);
    }

    public HealthDto get(int expectedStatus) {
        return read(get(), expectedStatus, HealthDto.class);
    }
}
