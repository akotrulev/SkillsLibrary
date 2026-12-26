package com.example.uitests.support;

import java.io.IOException;
import java.io.InputStream;
import java.io.UncheckedIOException;
import java.util.Locale;
import java.util.Properties;
import java.util.stream.Stream;

/**
 * The suite's configuration. A key resolves from the environment variable, then the JVM system property
 * ({@code -DKEY=value}), then {@code env.properties} on the test classpath. A secret has no entry in the
 * file, so the environment is its only source.
 */
public final class Env {
    public static final String BASE_URL = "BASE_URL";
    public static final String E2E_USER = "E2E_USER";
    public static final String E2E_PASSWORD = "E2E_PASSWORD";
    public static final String TEST_ENVIRONMENT = "TEST_ENVIRONMENT";
    public static final String ACCEPT_UNTRUSTED_CERTIFICATES = "ACCEPT_UNTRUSTED_CERTIFICATES";

    private static final String DEFAULTS_FILE = "env.properties";
    private static final Properties DEFAULTS = loadDefaults();

    private Env() {
    }

    public static String baseUrl() {
        return required(BASE_URL);
    }

    public static String e2eUser() {
        return required(E2E_USER);
    }

    public static String e2ePassword() {
        return required(E2E_PASSWORD);
    }

    public static boolean isProduction() {
        return required(TEST_ENVIRONMENT).toLowerCase(Locale.ROOT).startsWith("prod");
    }

    /** Off unless the environment variable says {@code true}; no file or property can switch it on, and production refuses it. */
    public static boolean acceptsUntrustedCertificates() {
        boolean isAccepted = Boolean.parseBoolean(System.getenv(ACCEPT_UNTRUSTED_CERTIFICATES));
        if (isAccepted && isProduction()) {
            throw new IllegalStateException(ACCEPT_UNTRUSTED_CERTIFICATES + " is refused for production");
        }
        return isAccepted;
    }

    public static String required(String name) {
        return Stream.of(System.getenv(name), System.getProperty(name), DEFAULTS.getProperty(name))
                .filter(value -> value != null && !value.isBlank())
                .findFirst()
                .orElseThrow(() -> new IllegalStateException(
                        name + " is not set: export it, pass -D" + name + "=…, or give it a default in " + DEFAULTS_FILE));
    }

    private static Properties loadDefaults() {
        Properties defaults = new Properties();
        try (InputStream file = Env.class.getClassLoader().getResourceAsStream(DEFAULTS_FILE)) {
            if (file == null) {
                throw new IllegalStateException(DEFAULTS_FILE + " is not on the test classpath (src/test/resources)");
            }
            defaults.load(file);
        } catch (IOException e) {
            throw new UncheckedIOException("Cannot read " + DEFAULTS_FILE, e);
        }
        return defaults;
    }
}
