using System.Net;
using Example.ApiTests.Models;
using RestSharp;

namespace Example.ApiTests.Clients;

public sealed class AdminOrderClient(string token) : BaseApiClient(token)
{
    private const string PackPath = "/admin/orders/{id}/pack";
    private const string ShipPath = "/admin/orders/{id}/ship";

    public Task<RestResponse> PackAsync(Guid id) =>
        SendAsync(new RestRequest(PackPath, Method.Post).AddUrlSegment("id", id));

    public async Task<OrderDto> PackAsync(Guid id, HttpStatusCode expected) =>
        Read<OrderDto>(await PackAsync(id), expected);

    public Task<RestResponse> ShipAsync(Guid id) =>
        SendAsync(new RestRequest(ShipPath, Method.Post).AddUrlSegment("id", id));

    public async Task<OrderDto> ShipAsync(Guid id, HttpStatusCode expected) =>
        Read<OrderDto>(await ShipAsync(id), expected);
}
