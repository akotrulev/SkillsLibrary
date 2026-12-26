package com.example.apitests.access;

import com.fasterxml.jackson.annotation.JsonProperty;

public record OpenRoute(
        @JsonProperty("path") String path,
        @JsonProperty("verb") String verb,
        @JsonProperty("reason") String reason
) {
}
