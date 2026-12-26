# 007 — Cancel an order

A customer can call off an order that has not left the warehouse.

## Acceptance criteria

- **AC1** A customer cancels their own `Placed` order. The order's status becomes `Cancelled`.
- **AC2** A `Shipped` order cannot be cancelled: `409`, type `order-shipped`. Its status stays `Shipped`.
- **AC3** An order of another customer cannot be cancelled: the answer is `404`, and the order stays `Placed`.
- **AC4** `reason` is required and has at most 200 characters. Otherwise the answer is `400`.

## API surface

`POST /orders/{id}/cancellation`, customers only.

- Body: `{ "reason": "Ordered twice" }`
- `200` with the order; `400`, `404` and `409` as problem details, `type` holding the reason.
- Acceptance: AC1, AC2, AC3, AC4

The rules that hold today are in `docs/orders-api.md`.
