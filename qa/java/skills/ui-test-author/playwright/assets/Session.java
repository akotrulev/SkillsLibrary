package com.example.uitests.clients;

import com.fasterxml.jackson.annotation.JsonProperty;

public record Session(
        @JsonProperty("title") String title,
        @JsonProperty("credits") int credits,
        @JsonProperty("seats") int seats,
        @JsonProperty("seatsTaken") int seatsTaken
) {
}
