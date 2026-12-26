using Example.ApiTests.Clients;
using Reqnroll;

namespace Example.ApiTests.Support;

[Binding]
public sealed class ScenarioHooks(ScenarioState state)
{
    [BeforeScenario]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        state.SignIn(await tokens.GetTokenAsync(TokenProvider.Ana), await tokens.GetTokenAsync(TokenProvider.Olga));
    }

    [AfterScenario]
    public async Task DeleteScenarioData() => await state.Cleanup.RunAsync();
}
