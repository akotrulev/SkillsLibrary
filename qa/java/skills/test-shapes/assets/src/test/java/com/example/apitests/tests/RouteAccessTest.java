package com.example.apitests.tests;

import com.example.apitests.access.RouteAccessProbe;
import com.example.apitests.access.RouteWalk;
import com.example.apitests.clients.TokenProvider;
import com.example.apitests.support.BaseApiTest;
import io.qameta.allure.Feature;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;
import org.testng.asserts.SoftAssert;

import java.util.List;

@Feature("Access")
public class RouteAccessTest extends BaseApiTest {
    private RouteAccessProbe anonymousProbe;
    private RouteAccessProbe customerProbe;
    private RouteAccessProbe operatorProbe;

    @BeforeClass(alwaysRun = true)
    public void createProbes() {
        anonymousProbe = new RouteAccessProbe("");
        TokenProvider tokens = new TokenProvider();
        customerProbe = new RouteAccessProbe(tokens.tokenFor(TokenProvider.ANA));
        operatorProbe = new RouteAccessProbe(tokens.tokenFor(TokenProvider.OLGA));
    }

    @Test(groups = {"access", "critical"})
    public void Should_RefuseEveryClosedRoute_When_TheCallerHasNoToken() {
        RouteWalk walk = anonymousProbe.walkWithoutToken();

        SoftAssert softly = new SoftAssert();
        softly.assertNotEquals(walk.routesChecked(), 0, "routes walked");
        softly.assertEquals(walk.findings(), List.of(), walk.report());
        softly.assertAll();
    }

    @Test(groups = {"access", "critical"})
    public void Should_RefuseEveryOperatorRoute_When_TheCallerIsACustomer() {
        RouteWalk walk = customerProbe.walkAsRole("customer");

        SoftAssert softly = new SoftAssert();
        softly.assertNotEquals(walk.routesChecked(), 0, "routes walked");
        softly.assertEquals(walk.findings(), List.of(), walk.report());
        softly.assertAll();
    }

    @Test(groups = {"access", "critical"})
    public void Should_RefuseEveryCustomerRoute_When_TheCallerIsAnOperator() {
        RouteWalk walk = operatorProbe.walkAsRole("operator");

        SoftAssert softly = new SoftAssert();
        softly.assertNotEquals(walk.routesChecked(), 0, "routes walked");
        softly.assertEquals(walk.findings(), List.of(), walk.report());
        softly.assertAll();
    }

    @Test(groups = {"access", "critical"})
    public void Should_HaveAPolicyForEveryRoute_When_TheApiDocumentIsRead() {
        RouteWalk walk = anonymousProbe.findUnlistedRoutes();

        SoftAssert softly = new SoftAssert();
        softly.assertNotEquals(walk.routesChecked(), 0, "routes read");
        softly.assertEquals(walk.findings(), List.of(), walk.report());
        softly.assertAll();
    }
}
