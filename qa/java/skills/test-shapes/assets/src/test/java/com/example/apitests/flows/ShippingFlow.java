package com.example.apitests.flows;

import com.example.apitests.clients.AdminOrderClient;
import org.apache.http.HttpStatus;

import java.util.UUID;

public final class ShippingFlow {
    private final AdminOrderClient adminOrderClient;

    public ShippingFlow(AdminOrderClient adminOrderClient) {
        this.adminOrderClient = adminOrderClient;
    }

    public void packAndShip(UUID orderId) {
        adminOrderClient.pack(orderId, HttpStatus.SC_OK);
        adminOrderClient.ship(orderId, HttpStatus.SC_OK);
    }
}
