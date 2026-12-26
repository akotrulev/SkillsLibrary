package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record QuantityDto(
        @JsonProperty("quantity") int quantity
) {
}
