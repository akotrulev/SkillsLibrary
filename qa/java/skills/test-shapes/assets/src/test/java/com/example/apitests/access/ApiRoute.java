package com.example.apitests.access;

public record ApiRoute(String verb, String path, String url) {
    @Override
    public String toString() {
        return verb + " " + path;
    }
}
