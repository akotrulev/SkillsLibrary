package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record HealthDto(
        @JsonProperty("status") String status
) {
}
