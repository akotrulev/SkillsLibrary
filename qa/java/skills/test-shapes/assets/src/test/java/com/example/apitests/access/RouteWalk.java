package com.example.apitests.access;

import java.util.List;

public record RouteWalk(int routesChecked, List<String> findings) {
    public String report() {
        return String.join(System.lineSeparator(), findings);
    }
}
