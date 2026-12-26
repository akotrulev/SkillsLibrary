using System.Net;
using Example.ApiTests.Models;
using RestSharp;

namespace Example.ApiTests.Clients;

public sealed class TokenProvider() : BaseApiClient(token: string.Empty)
{
    public const string Ana = "ana";
    public const string Boris = "boris";
    public const string Olga = "olga";

    private const string TokenPath = "/test-tokens/{caller}";

    public async Task<string> GetTokenAsync(string caller)
    {
        RestResponse response = await SendAsync(new RestRequest(TokenPath, Method.Post).AddUrlSegment("caller", caller));
        return Read<TokenDto>(response, HttpStatusCode.OK).Token;
    }
}
