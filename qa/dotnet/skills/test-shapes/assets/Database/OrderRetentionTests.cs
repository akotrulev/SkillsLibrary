using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;

namespace Example.ApiTests.Database;

[AllureFeature("Order retention")]
[Category("database")]
public sealed class OrderRetentionTests : BaseApiTest
{
    private DbConnectionFactory _connections = null!;
    private OrderDbProbe _orderDbProbe = null!;
    private OrderClient _orderClient = null!;

    [OneTimeSetUp]
    public async Task SignInAndOpenDatabase()
    {
        _connections = new DbConnectionFactory();
        _orderDbProbe = new OrderDbProbe(_connections);
        using TokenProvider tokens = new();
        _orderClient = new OrderClient(await tokens.GetTokenAsync(TokenProvider.Ana));
    }

    [OneTimeTearDown]
    public async Task SignOutAndCloseDatabase()
    {
        _orderClient.Dispose();
        await _connections.DisposeAsync();
    }

    [Test]
    [Category("regression")]
    [AllureTms("TC-ORD-004")]
    public async Task Should_KeepTheOrderForAudit_When_TheCustomerDeletesIt()
    {
        OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 1 }, HttpStatusCode.Created);

        await _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent);

        bool isKeptAsDeleted = await _orderDbProbe.IsKeptAsDeletedAsync(order.Id);
        Assert.That(isKeptAsDeleted, Is.True, $"order {order.Id} is kept, marked as deleted");
    }
}
