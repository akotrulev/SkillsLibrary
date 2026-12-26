using System.Net;
using Example.ApiTests.Models;
using Example.ApiTests.Support;
using NUnit.Framework;
using Reqnroll;

namespace Example.ApiTests.StepDefinitions;

[Binding]
public sealed class ShippedOrderSteps(ScenarioState state)
{
    [Given("the customer has an order of {int} units")]
    public async Task GivenTheCustomerHasAnOrderOfUnits(int quantity)
    {
        OrderDto order = await state.Orders.CreateAsync(new NewOrderDto { Quantity = quantity }, HttpStatusCode.Created);
        state.Cleanup.Register(() => state.Orders.DeleteAsync(order.Id, HttpStatusCode.NoContent));
        state.OrderId = order.Id;
    }

    [Given("the operator ships the order")]
    [When("the operator ships the order")]
    public async Task TheOperatorShipsTheOrder() => await state.Shipping.PackAndShipAsync(state.OrderId);

    [When("the customer sets {int} for Quantity")]
    public async Task WhenTheCustomerSetsQuantity(int quantity) =>
        state.LastChange = await state.Orders.ChangeQuantityAsync(state.OrderId, quantity);

    [When("the customer sets {string} for Delivery Note")]
    public async Task WhenTheCustomerSetsDeliveryNote(string deliveryNote) =>
        state.LastChange = await state.Orders.ChangeDeliveryNoteAsync(state.OrderId, deliveryNote);

    [Then("the change is refused as {string}")]
    public void ThenTheChangeIsRefusedAs(string reason)
    {
        ProblemDto problem = state.Orders.ReadProblem(state.LastChange, HttpStatusCode.Conflict);
        Assert.That(problem.Type, Is.EqualTo(reason), "reason of the refusal");
    }

    [Then("the order has Quantity {int}")]
    public async Task ThenTheOrderHasQuantity(int quantity)
    {
        OrderDto order = await state.Orders.GetAsync(state.OrderId, HttpStatusCode.OK);
        Assert.That(order.Quantity, Is.EqualTo(quantity), $"Quantity of order {order.Id}");
    }

    [Then("the order has Delivery Note {string}")]
    public async Task ThenTheOrderHasDeliveryNote(string deliveryNote)
    {
        OrderDto order = await state.Orders.GetAsync(state.OrderId, HttpStatusCode.OK);
        Assert.That(order.DeliveryNote, Is.EqualTo(deliveryNote), $"Delivery Note of order {order.Id}");
    }

    [Then("the order has Status {string}")]
    public async Task ThenTheOrderHasStatus(string status)
    {
        OrderDto order = await state.Orders.GetAsync(state.OrderId, HttpStatusCode.OK);
        Assert.That(order.Status, Is.EqualTo(status), $"Status of order {order.Id}");
    }
}
