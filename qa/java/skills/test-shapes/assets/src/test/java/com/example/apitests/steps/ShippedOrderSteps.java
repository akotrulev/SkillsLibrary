package com.example.apitests.steps;

import com.example.apitests.models.ErrorDto;
import com.example.apitests.models.NewOrderDto;
import com.example.apitests.models.OrderDto;
import com.example.apitests.support.TestContext;
import io.cucumber.java.en.Given;
import io.cucumber.java.en.Then;
import io.cucumber.java.en.When;
import org.apache.http.HttpStatus;
import org.junit.jupiter.api.Assertions;

public class ShippedOrderSteps {
    private final TestContext context;

    public ShippedOrderSteps(TestContext context) {
        this.context = context;
    }

    @Given("the customer has an order of {int} units")
    public void theCustomerHasAnOrderOfUnits(int quantity) {
        OrderDto order = context.orders().create(new NewOrderDto(quantity), HttpStatus.SC_CREATED);
        context.cleanup().register("order " + order.id(), () -> context.orders().remove(order.id(), HttpStatus.SC_NO_CONTENT));
        context.setOrderId(order.id());
    }

    @When("the operator ships the order")
    public void theOperatorShipsTheOrder() {
        context.shipping().packAndShip(context.orderId());
    }

    @When("the customer sets {int} for Quantity")
    public void theCustomerSetsQuantity(int quantity) {
        context.setLastChange(context.orders().changeQuantity(context.orderId(), quantity));
    }

    @When("the customer sets {string} for Delivery Note")
    public void theCustomerSetsDeliveryNote(String deliveryNote) {
        context.setLastChange(context.orders().changeDeliveryNote(context.orderId(), deliveryNote));
    }

    @Then("the change is refused as {string}")
    public void theChangeIsRefusedAs(String reason) {
        ErrorDto error = context.orders().readError(context.lastChange(), HttpStatus.SC_CONFLICT);
        Assertions.assertEquals(reason, error.type(), "reason of the refusal");
    }

    @Then("the order has Quantity {int}")
    public void theOrderHasQuantity(int quantity) {
        OrderDto order = context.orders().getById(context.orderId(), HttpStatus.SC_OK);
        Assertions.assertEquals(quantity, order.quantity(), "Quantity of order " + order.id());
    }

    @Then("the order has Delivery Note {string}")
    public void theOrderHasDeliveryNote(String deliveryNote) {
        OrderDto order = context.orders().getById(context.orderId(), HttpStatus.SC_OK);
        Assertions.assertEquals(deliveryNote, order.deliveryNote(), "Delivery Note of order " + order.id());
    }

    @Then("the order has Status {string}")
    public void theOrderHasStatus(String status) {
        OrderDto order = context.orders().getById(context.orderId(), HttpStatus.SC_OK);
        Assertions.assertEquals(status, order.status(), "Status of order " + order.id());
    }
}
