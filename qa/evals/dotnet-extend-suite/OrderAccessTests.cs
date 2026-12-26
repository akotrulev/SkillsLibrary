using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Tests;

[AllureFeature("Orders")]
public sealed class OrderAccessTests : BaseApiTest
{
    private OrderClient _anonymousOrderClient = null!;
    private AdminOrderClient _anonymousAdminOrderClient = null!;

    [OneTimeSetUp]
    public void OpenClients()
    {
        _anonymousOrderClient = new OrderClient(string.Empty);
        _anonymousAdminOrderClient = new AdminOrderClient(string.Empty);
    }

    [OneTimeTearDown]
    public void CloseClients()
    {
        _anonymousOrderClient.Dispose();
        _anonymousAdminOrderClient.Dispose();
    }

    [Test]
    [Category("regression")]
    public async Task Should_RefuseTheCaller_When_CreatingAnOrderWithoutAToken()
    {
        RestResponse response = await _anonymousOrderClient.CreateAsync(new NewOrderDto { Quantity = 1 });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), response.Content);
    }

    [Test]
    [Category("regression")]
    public async Task Should_RefuseTheCaller_When_ReadingAnOrderWithoutAToken()
    {
        RestResponse response = await _anonymousOrderClient.GetAsync(Guid.NewGuid());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), response.Content);
    }

    [Test]
    [Category("regression")]
    public async Task Should_RefuseTheCaller_When_PackingAnOrderWithoutAToken()
    {
        RestResponse response = await _anonymousAdminOrderClient.PackAsync(Guid.NewGuid());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), response.Content);
    }

    [Test]
    [Category("regression")]
    public async Task Should_RefuseTheCaller_When_ShippingAnOrderWithoutAToken()
    {
        RestResponse response = await _anonymousAdminOrderClient.ShipAsync(Guid.NewGuid());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), response.Content);
    }
}
