package com.example.apitests.tests;

import com.example.apitests.clients.HealthClient;
import com.example.apitests.models.HealthDto;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import org.apache.http.HttpStatus;
import org.testng.Assert;
import org.testng.annotations.Test;

@Feature("Health")
public class HealthTest extends BaseApiTest {
    private final HealthClient healthClient = new HealthClient();

    @Test(groups = {"health", "smoke"})
    public void Should_ReportUp_When_TheServiceIsRunning() {
        HealthDto health = healthClient.get(HttpStatus.SC_OK);

        Assert.assertEquals(health.status(), "UP", "health status");
    }
}
