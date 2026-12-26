using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using Microsoft.Playwright.TestAdapter;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Example.UiTests;

[SetUpFixture]
public class AuthSetup
{
    public static string UserState => Path.Combine(TestContext.CurrentContext.WorkDirectory, "auth-user.json");

    [OneTimeSetUp]
    public async Task SaveSignedInState()
    {
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright[PlaywrightSettingsProvider.BrowserName].LaunchAsync(PlaywrightSettingsProvider.LaunchOptions);
        IBrowserContext context = await browser.NewContextAsync(new() { BaseURL = BaseTest.RequiredEnv("BASE_URL") });
        IPage page = await context.NewPageAsync();

        await new LoginPage(page).SignInAsync(new LoginPage.Credentials(BaseTest.RequiredEnv("E2E_USER"), BaseTest.RequiredEnv("E2E_PASSWORD")));
        await Expect(new HomePage(page).Greeting, "greeting before saving the signed-in state").ToBeVisibleAsync();

        await context.StorageStateAsync(new() { Path = UserState });
    }
}
