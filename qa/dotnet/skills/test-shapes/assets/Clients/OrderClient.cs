using System.Net;
using Example.ApiTests.Models;
using RestSharp;

namespace Example.ApiTests.Clients;

public sealed class OrderClient(string token) : BaseApiClient(token)
{
    private const string OrdersPath = "/orders";
    private const string OrderPath = "/orders/{id}";
    private const string QuantityPath = "/orders/{id}/quantity";
    private const string DeliveryNotePath = "/orders/{id}/delivery-note";

    public Task<RestResponse> CreateAsync(NewOrderDto order) =>
        SendAsync(new RestRequest(OrdersPath, Method.Post).AddJsonBody(order));

    public async Task<OrderDto> CreateAsync(NewOrderDto order, HttpStatusCode expected) =>
        Read<OrderDto>(await CreateAsync(order), expected);

    public Task<RestResponse> GetAsync(Guid id) =>
        SendAsync(new RestRequest(OrderPath).AddUrlSegment("id", id));

    public async Task<OrderDto> GetAsync(Guid id, HttpStatusCode expected) =>
        Read<OrderDto>(await GetAsync(id), expected);

    public Task<RestResponse> ChangeQuantityAsync(Guid id, int quantity) =>
        SendAsync(new RestRequest(QuantityPath, Method.Put).AddUrlSegment("id", id).AddJsonBody(new QuantityDto { Quantity = quantity }));

    public Task<RestResponse> ChangeDeliveryNoteAsync(Guid id, string deliveryNote) =>
        SendAsync(new RestRequest(DeliveryNotePath, Method.Put).AddUrlSegment("id", id).AddJsonBody(new DeliveryNoteDto { DeliveryNote = deliveryNote }));

    public async Task DeleteAsync(Guid id, HttpStatusCode expected) =>
        AssertStatus(await SendAsync(new RestRequest(OrderPath, Method.Delete).AddUrlSegment("id", id)), expected);
}
