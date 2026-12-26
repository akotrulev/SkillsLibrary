using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Tests;

[AllureFeature("Orders")]
public sealed class OrderOwnershipTests : BaseApiTest
{
    private OrderClient _ownerOrderClient = null!;
    private OrderClient _otherCustomerOrderClient = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _ownerOrderClient = new OrderClient(await tokens.GetTokenAsync(TokenProvider.Ana));
        _otherCustomerOrderClient = new OrderClient(await tokens.GetTokenAsync(TokenProvider.Boris));
    }

    [OneTimeTearDown]
    public void SignOut()
    {
        _ownerOrderClient.Dispose();
        _otherCustomerOrderClient.Dispose();
    }

    [Test]
    [Category("critical")]
    [AllureTms("TC-ORD-003")]
    public async Task Should_HideTheOrder_When_ItBelongsToAnotherCustomer()
    {
        OrderDto order = await _ownerOrderClient.CreateAsync(new NewOrderDto { Quantity = 1 }, HttpStatusCode.Created);
        Cleanup.Register(() => _ownerOrderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        RestResponse response = await _otherCustomerOrderClient.GetAsync(order.Id);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), response.Content);
    }
}
