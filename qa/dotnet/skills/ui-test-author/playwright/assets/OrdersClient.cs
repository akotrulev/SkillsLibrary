using Microsoft.Playwright;

namespace Example.UiTests.Clients;

public sealed class OrdersClient(IAPIRequestContext request) : BaseApiClient(request)
{
    public Task<string> CreateAsync(NewOrder order) => CreateAsync("/api/orders", order);

    public Task DeleteAsync(string location) => RemoveAsync(location);
}
