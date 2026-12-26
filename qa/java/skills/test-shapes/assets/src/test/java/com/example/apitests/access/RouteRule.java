package com.example.apitests.access;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.util.List;

public record RouteRule(
        @JsonProperty("prefix") String prefix,
        @JsonProperty("verbs") List<String> verbs,
        @JsonProperty("roles") List<String> roles
) {
    public boolean covers(ApiRoute route) {
        return verbs.contains(route.verb()) && (route.path().equals(prefix) || route.path().startsWith(prefix + "/"));
    }
}
