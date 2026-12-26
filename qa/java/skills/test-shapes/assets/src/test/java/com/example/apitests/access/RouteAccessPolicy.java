package com.example.apitests.access;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.util.Comparator;
import java.util.List;
import java.util.Optional;

public record RouteAccessPolicy(
        @JsonProperty("rules") List<RouteRule> rules,
        @JsonProperty("openByDesign") List<OpenRoute> openByDesign
) {
    public boolean isListed(ApiRoute route) {
        return isOpenByDesign(route) || ruleFor(route).isPresent();
    }

    public boolean isOpenByDesign(ApiRoute route) {
        return openByDesign.stream().anyMatch(open -> open.path().equals(route.path()) && open.verb().equals(route.verb()));
    }

    public boolean allows(ApiRoute route, String role) {
        return isOpenByDesign(route) || ruleFor(route).filter(rule -> rule.roles().contains(role)).isPresent();
    }

    private Optional<RouteRule> ruleFor(ApiRoute route) {
        return rules.stream()
                .filter(rule -> rule.covers(route))
                .max(Comparator.comparingInt(rule -> rule.prefix().length()));
    }
}
