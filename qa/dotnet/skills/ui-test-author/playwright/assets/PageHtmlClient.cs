using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Example.UiTests.Clients;

public sealed class PageHtmlClient(IAPIRequestContext request)
{
    public async Task<PageHtml> GetAsync(string route)
    {
        IAPIResponse response = await request.GetAsync(route);
        string body = await response.TextAsync();
        string markup = Regex.Replace(body, "<script[\\s\\S]*?</script>", string.Empty, RegexOptions.IgnoreCase);
        return new PageHtml(response.Status, response.Headers.GetValueOrDefault("cache-control", string.Empty), markup);
    }
}
