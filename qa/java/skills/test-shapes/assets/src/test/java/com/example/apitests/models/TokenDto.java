package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record TokenDto(
        @JsonProperty("token") String token
) {
}
