package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record DeliveryNoteDto(
        @JsonProperty("deliveryNote") String deliveryNote
) {
}
