package com.example.apitests.clients;

import com.example.apitests.models.TokenDto;
import io.restassured.response.Response;
import org.apache.http.HttpStatus;

public final class TokenProvider extends BaseApiClient {
    public static final String ANA = "ana";
    public static final String BORIS = "boris";
    public static final String OLGA = "olga";

    private static final String TOKEN_PATH = "/test-tokens/{caller}";

    public TokenProvider() {
        super("");
    }

    /** Sends the request without the Allure filter, which would attach the token to the report. */
    public String tokenFor(String caller) {
        Response response = spec().noFilters().pathParam("caller", caller).post(TOKEN_PATH);
        return read(response, HttpStatus.SC_OK, TokenDto.class).token();
    }
}
