package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.math.BigDecimal;
import java.util.UUID;

public record OrderDto(
        @JsonProperty("id") UUID id,
        @JsonProperty("customer") String customer,
        @JsonProperty("quantity") int quantity,
        @JsonProperty("deliveryNote") String deliveryNote,
        @JsonProperty("status") String status,
        @JsonProperty("total") BigDecimal total
) {
}
