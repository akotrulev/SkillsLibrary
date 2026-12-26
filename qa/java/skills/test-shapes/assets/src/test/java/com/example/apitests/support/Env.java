package com.example.apitests.support;

import java.util.Locale;

public final class Env {
    private Env() {
    }

    public static String apiUrl() {
        return required("API_URL");
    }

    public static String databaseUrl() {
        return required("DATABASE_URL");
    }

    public static boolean isProduction() {
        return required("TEST_ENVIRONMENT").toLowerCase(Locale.ROOT).startsWith("prod");
    }

    private static String required(String name) {
        String value = System.getenv(name);
        if (value == null || value.isBlank()) {
            throw new IllegalStateException("Environment variable " + name + " is not set");
        }
        return value;
    }
}
