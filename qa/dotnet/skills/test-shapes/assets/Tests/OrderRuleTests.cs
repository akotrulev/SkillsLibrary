using System.Net;
using Allure.NUnit.Attributes;
using Example.ApiTests.Clients;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using RestSharp;

namespace Example.ApiTests.Tests;

[AllureFeature("Orders")]
public sealed class OrderRuleTests : BaseApiTest
{
    private OrderClient _orderClient = null!;

    [OneTimeSetUp]
    public async Task SignIn()
    {
        using TokenProvider tokens = new();
        _orderClient = new OrderClient(await tokens.GetTokenAsync(TokenProvider.Ana));
    }

    [OneTimeTearDown]
    public void SignOut() => _orderClient.Dispose();

    [TestCase(4, 80.00)]
    [TestCase(5, 95.00)]
    [TestCase(9, 171.00)]
    [TestCase(10, 180.00)]
    [Category("critical")]
    [AllureTms("TC-ORD-001")]
    public async Task Should_ChargeTheTierPrice_When_QuantityReachesTheTier(int quantity, decimal expectedTotal)
    {
        OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = quantity }, HttpStatusCode.Created);
        Cleanup.Register(() => _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        Assert.That(order.Total, Is.EqualTo(expectedTotal), $"total of {quantity} units");
    }

    [Test]
    [Category("critical")]
    [AllureTms("TC-ORD-002")]
    public async Task Should_RefuseTheQuantity_When_ItIsAboveTheCap()
    {
        OrderDto order = await _orderClient.CreateAsync(new NewOrderDto { Quantity = 5 }, HttpStatusCode.Created);
        Cleanup.Register(() => _orderClient.DeleteAsync(order.Id, HttpStatusCode.NoContent));

        RestResponse refusal = await _orderClient.ChangeQuantityAsync(order.Id, 21);

        ProblemDto problem = _orderClient.ReadProblem(refusal, HttpStatusCode.UnprocessableEntity);
        OrderDto unchanged = await _orderClient.GetAsync(order.Id, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(problem.Type, Is.EqualTo("quantity-cap"), "reason of the refusal");
            Assert.That(unchanged.Quantity, Is.EqualTo(5), "quantity after the refusal");
        });
    }
}
