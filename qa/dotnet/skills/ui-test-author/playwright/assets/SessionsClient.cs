using Microsoft.Playwright;

namespace Example.UiTests.Clients;

public sealed class SessionsClient(IAPIRequestContext request) : BaseApiClient(request)
{
    public Task<string> CreateAsync(Session session) => CreateAsync("/api/sessions", session);

    public Task<Session> GetAsync(string location) => ReadAsync<Session>(location);

    public Task DeleteAsync(string location) => RemoveAsync(location);
}
