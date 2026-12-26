package com.example.uitests.support;

import com.example.uitests.pages.HomePage;
import com.example.uitests.pages.LoginPage;
import com.example.uitests.pages.LoginPage.Credentials;
import com.microsoft.playwright.Browser;
import com.microsoft.playwright.BrowserContext;
import com.microsoft.playwright.Page;
import com.microsoft.playwright.Playwright;
import org.testng.annotations.BeforeSuite;

import java.nio.file.Path;

import static com.microsoft.playwright.assertions.PlaywrightAssertions.assertThat;

public class AuthSetup {
    public static final Path USER_STATE = Path.of("build", ".auth", "user.json");

    @BeforeSuite(alwaysRun = true)
    public void signInOnce() {
        saveSignedInState(new Credentials(BaseTest.requiredEnv("E2E_USER"), BaseTest.requiredEnv("E2E_PASSWORD")), USER_STATE);
    }

    private static void saveSignedInState(Credentials credentials, Path file) {
        try (Playwright playwright = Playwright.create()) {
            playwright.selectors().setTestIdAttribute(BaseTest.TEST_ID_ATTRIBUTE);
            BrowserContext context = playwright.chromium().launch()
                    .newContext(new Browser.NewContextOptions().setBaseURL(BaseTest.requiredEnv("BASE_URL")));
            Page page = context.newPage();
            new LoginPage(page).signIn(credentials);
            assertThat(new HomePage(page).greeting()).isVisible();
            context.storageState(new BrowserContext.StorageStateOptions().setPath(file));
        }
    }
}
