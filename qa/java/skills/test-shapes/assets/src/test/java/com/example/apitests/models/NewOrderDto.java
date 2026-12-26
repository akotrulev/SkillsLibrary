package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record NewOrderDto(
        @JsonProperty("quantity") int quantity
) {
}
