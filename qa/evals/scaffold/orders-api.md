# Orders API

The service is `src/OrdersApi`. Its OpenAPI document is at `/openapi/v1.json`. Errors are problem details, and `type` says why.

## Rules

1. An order holds at most 20 units. More is refused with `422`, type `quantity-cap`. An order that exists keeps the quantity it had.
2. A unit costs 20.00. From 5 units the whole order gets 5% off, from 10 units 10%:

   | Units | Total |
   |---|---|
   | 4 | 80.00 |
   | 5 | 95.00 |
   | 9 | 171.00 |
   | 10 | 180.00 |

3. A customer sees and changes only their own orders. An order of someone else answers `404`.
4. An operator packs a `Placed` order and ships a `Packed` one. A `Shipped` order keeps its quantity: a change is refused with
   `409`, type `order-shipped`. Its delivery note can still change.

## Who calls what

Customers call `/orders`, operators call `/admin/orders`. `/health` and `/test-tokens/{caller}` need no token.

## Fields

| Field | Rule | Otherwise |
|---|---|---|
| `quantity` | required, a whole number, 1 or more | `400` |
| `deliveryNote` | optional text | |

An order id that does not exist answers `404`.

## Signing in on a test environment

`POST /test-tokens/{caller}` answers `{"token": "…"}` for the customers `ana` and `boris` and the operator `olga`.
