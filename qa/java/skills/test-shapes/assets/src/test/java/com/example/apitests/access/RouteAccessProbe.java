package com.example.apitests.access;

import com.example.apitests.clients.BaseApiClient;
import com.example.apitests.support.Env;
import com.fasterxml.jackson.databind.JsonNode;
import org.apache.http.HttpStatus;

import java.io.IOException;
import java.io.InputStream;
import java.io.UncheckedIOException;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Objects;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ThreadLocalRandom;
import java.util.function.Predicate;
import java.util.stream.Stream;

public final class RouteAccessProbe extends BaseApiClient {
    private static final String OPEN_API_PATH = "/openapi/v1.json";
    private static final String POLICY_FILE = "/route-access.json";
    private static final Set<String> VERBS = Set.of("get", "post", "put", "patch", "delete");

    private final RouteAccessPolicy policy = loadPolicy();

    /** Refuses production: a route left open would act on the request it is sent. */
    public RouteAccessProbe(String token) {
        super(token);
        if (Env.isProduction()) {
            throw new IllegalStateException("The route walk never runs against production");
        }
    }

    public RouteWalk walkWithoutToken() {
        return walk(route -> !policy.isOpenByDesign(route), HttpStatus.SC_UNAUTHORIZED);
    }

    public RouteWalk walkAsRole(String role) {
        return walk(route -> !policy.allows(route, role), HttpStatus.SC_FORBIDDEN);
    }

    public RouteWalk findUnlistedRoutes() {
        List<ApiRoute> routes = readRoutes();
        List<String> unlisted = routes.stream().filter(route -> !policy.isListed(route)).map(ApiRoute::toString).toList();
        return new RouteWalk(routes.size(), unlisted);
    }

    private RouteWalk walk(Predicate<ApiRoute> isRefused, int expectedStatus) {
        List<ApiRoute> refused = readRoutes().stream().filter(isRefused).toList();
        List<String> findings = new ArrayList<>();
        for (ApiRoute route : refused) {
            int status = spec().noContentType().request(route.verb(), route.url()).statusCode();
            if (status != expectedStatus) {
                findings.add(route + " answered " + status);
            }
        }
        return new RouteWalk(refused.size(), findings);
    }

    private List<ApiRoute> readRoutes() {
        JsonNode document = read(spec().get(OPEN_API_PATH), HttpStatus.SC_OK, JsonNode.class);
        return document.path("paths").properties().stream().flatMap(RouteAccessProbe::routesOf).toList();
    }

    private static Stream<ApiRoute> routesOf(Map.Entry<String, JsonNode> path) {
        return path.getValue().properties().stream()
                .filter(operation -> VERBS.contains(operation.getKey()))
                .map(operation -> new ApiRoute(
                        operation.getKey().toUpperCase(Locale.ROOT),
                        path.getKey(),
                        urlOf(path.getKey(), path.getValue(), operation.getValue())));
    }

    private static String urlOf(String path, JsonNode... parameterOwners) {
        String url = path;
        for (JsonNode owner : parameterOwners) {
            for (JsonNode parameter : owner.path("parameters")) {
                url = url.replace("{" + parameter.path("name").asText() + "}", randomIdFor(parameter));
            }
        }
        return url;
    }

    private static String randomIdFor(JsonNode parameter) {
        boolean isInteger = parameter.path("schema").path("type").toString().contains("\"integer\"");
        return isInteger
                ? String.valueOf(ThreadLocalRandom.current().nextInt(1_000_000_000, Integer.MAX_VALUE))
                : UUID.randomUUID().toString();
    }

    private static RouteAccessPolicy loadPolicy() {
        try (InputStream file = RouteAccessProbe.class.getResourceAsStream(POLICY_FILE)) {
            return MAPPER.readValue(Objects.requireNonNull(file, POLICY_FILE + " is not in src/test/resources"), RouteAccessPolicy.class);
        } catch (IOException e) {
            throw new UncheckedIOException("Cannot read " + POLICY_FILE + " of the test classpath", e);
        }
    }
}
