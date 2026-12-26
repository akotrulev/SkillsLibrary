package com.example.uitests.clients;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.time.LocalDate;

public record NewOrder(
        @JsonProperty("number") String number,
        @JsonProperty("placedOn") LocalDate placedOn,
        @JsonProperty("status") String status
) {
}
