package com.example.apitests.support;

import com.example.apitests.clients.TokenProvider;
import io.cucumber.java.After;
import io.cucumber.java.Before;
import io.cucumber.java.Scenario;

public class Hooks {
    private final TestContext context;

    public Hooks(TestContext context) {
        this.context = context;
    }

    @Before
    public void signIn() {
        TokenProvider tokens = new TokenProvider();
        context.signIn(tokens.tokenFor(TokenProvider.ANA), tokens.tokenFor(TokenProvider.OLGA));
    }

    @After
    public void deleteScenarioData(Scenario scenario) {
        if (scenario.isFailed()) {
            context.cleanup().keepAll();
        } else {
            context.cleanup().deleteAll();
        }
    }
}
