package com.example.uitests.clients;

import com.microsoft.playwright.APIRequestContext;

public final class SessionsClient extends BaseApiClient {
    private static final String SESSIONS_PATH = "/api/sessions";

    public SessionsClient(APIRequestContext request) {
        super(request);
    }

    public String create(Session session) {
        return create(SESSIONS_PATH, session);
    }

    public Session get(String location) {
        return read(location, Session.class);
    }

    public void delete(String location) {
        remove(location);
    }
}
