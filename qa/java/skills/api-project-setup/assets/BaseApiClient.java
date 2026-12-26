package com.example.apitests.clients;

import com.example.apitests.models.ErrorDto;
import com.example.apitests.support.Env;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.json.JsonMapper;
import com.fasterxml.jackson.datatype.jsr310.JavaTimeModule;
import io.qameta.allure.Allure;
import io.qameta.allure.AttachmentOptions;
import io.qameta.allure.restassured.AllureRestAssured;
import io.restassured.RestAssured;
import io.restassured.config.LogConfig;
import io.restassured.config.ObjectMapperConfig;
import io.restassured.config.RedirectConfig;
import io.restassured.config.RestAssuredConfig;
import io.restassured.response.Response;
import io.restassured.specification.RequestSpecification;
import org.testng.Assert;

public abstract class BaseApiClient {
    protected static final ObjectMapper MAPPER = JsonMapper.builder()
            .addModule(new JavaTimeModule())
            .enable(DeserializationFeature.FAIL_ON_UNKNOWN_PROPERTIES)
            .build();

    private static final RestAssuredConfig CONFIG = RestAssuredConfig.config()
            .objectMapperConfig(ObjectMapperConfig.objectMapperConfig().jackson2ObjectMapperFactory((type, charset) -> MAPPER))
            .redirect(RedirectConfig.redirectConfig().followRedirects(false));

    private final String headerName;
    private final String headerValue;

    protected BaseApiClient(String token) {
        this("Authorization", token.isBlank() ? "" : "Bearer " + token);
    }

    /** An empty value sends no header. The report hides the header's value. */
    protected BaseApiClient(String headerName, String headerValue) {
        this.headerName = headerName;
        this.headerValue = headerValue;
    }

    public ErrorDto readError(Response response, int expectedStatus) {
        return read(response, expectedStatus, ErrorDto.class);
    }

    protected RequestSpecification spec() {
        RequestSpecification spec = RestAssured.given()
                .config(CONFIG.logConfig(LogConfig.logConfig().blacklistHeader(headerName)))
                .baseUri(Env.apiUrl())
                .filter(new TraceparentFilter())
                .filter(new AllureRestAssured());
        if (Env.acceptsUntrustedCertificates()) {
            spec.relaxedHTTPSValidation();
        }
        if (headerValue.isBlank()) {
            return spec;
        }
        return spec.header(headerName, headerValue);
    }

    protected static <T> T read(Response response, int expectedStatus, Class<T> type) {
        assertStatus(response, expectedStatus);
        return deserialize(response, type);
    }

    protected static void assertStatus(Response response, int expectedStatus) {
        Assert.assertEquals(response.statusCode(), expectedStatus, "status, with body " + response.asString());
    }

    private static <T> T deserialize(Response response, Class<T> type) {
        String body = response.asString();
        try {
            return MAPPER.readValue(body, type);
        } catch (JsonProcessingException e) {
            Allure.attachment("unparsed response", "application/json", body, AttachmentOptions.withFileExtension("json"));
            throw new AssertionError("Response does not match " + type.getSimpleName() + ": " + e.getMessage() + "\nPayload: " + body, e);
        }
    }
}
