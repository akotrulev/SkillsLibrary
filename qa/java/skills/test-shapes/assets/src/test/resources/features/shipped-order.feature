Feature: Changing a shipped order
  Once an order has left the warehouse its quantity is final.
  The courier still reads the delivery note, so that stays open.

  Background:
    Given the customer has an order of 5 units

  @critical @AC-1
  Scenario: An order the operator ships is shown as shipped
    When the operator ships the order
    Then the order has Status "Shipped"

  @critical @AC-2
  Scenario: A shipped order keeps its quantity
    Given the operator ships the order
    When the customer sets 6 for Quantity
    Then the change is refused as "order-shipped"
    And the order has Quantity 5

  @regression @AC-3
  Scenario: A shipped order takes a new delivery note
    Given the operator ships the order
    When the customer sets "Leave at reception" for Delivery Note
    Then the order has Delivery Note "Leave at reception"
