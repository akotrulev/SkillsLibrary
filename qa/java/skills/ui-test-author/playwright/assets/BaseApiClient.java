package com.example.uitests.clients;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.json.JsonMapper;
import com.fasterxml.jackson.datatype.jsr310.JavaTimeModule;
import com.microsoft.playwright.APIRequestContext;
import com.microsoft.playwright.APIResponse;
import com.microsoft.playwright.options.RequestOptions;
import org.testng.Assert;

import java.net.HttpURLConnection;

public abstract class BaseApiClient {
    private static final ObjectMapper MAPPER = JsonMapper.builder()
            .addModule(new JavaTimeModule())
            .enable(DeserializationFeature.FAIL_ON_UNKNOWN_PROPERTIES)
            .build();

    private final APIRequestContext request;

    protected BaseApiClient(APIRequestContext request) {
        this.request = request;
    }

    protected String create(String path, Object body) {
        APIResponse response = request.post(path, RequestOptions.create().setData(body));
        assertStatus(response, HttpURLConnection.HTTP_CREATED);
        return response.headers().get("location");
    }

    protected <T> T read(String location, Class<T> type) {
        APIResponse response = request.get(location);
        assertStatus(response, HttpURLConnection.HTTP_OK);
        return deserialize(location, response.text(), type);
    }

    protected void remove(String location) {
        assertStatus(request.delete(location), HttpURLConnection.HTTP_NO_CONTENT);
    }

    private static void assertStatus(APIResponse response, int expectedStatus) {
        Assert.assertEquals(response.status(), expectedStatus, "status of " + response.url() + ", with body " + response.text());
    }

    private static <T> T deserialize(String location, String body, Class<T> type) {
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new AssertionError(location + " does not match " + type.getSimpleName() + ": " + e.getMessage() + "\nPayload: " + body, e);
        }
    }
}
