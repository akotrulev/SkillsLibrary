package com.example.apitests.support;

import org.testng.ITestResult;
import org.testng.annotations.AfterMethod;

public abstract class BaseApiTest {
    protected final TeardownRegistry cleanup = new TeardownRegistry();

    @AfterMethod(alwaysRun = true)
    public void deleteTestData(ITestResult result) {
        if (result.isSuccess()) {
            cleanup.deleteAll();
        } else {
            cleanup.keepAll();
        }
    }
}
