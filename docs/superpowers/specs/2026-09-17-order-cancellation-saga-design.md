# Order Cancellation Saga Design

## Scope

An order can be cancelled while it is pending payment, authorized, reserved, capture pending, or confirmed. The request is asynchronous: the Ordering context records `CancellationPending` and does not report `Cancelled` until settlement and active reservation release complete.

## Ownership And Flow

1. Ordering receives `POST /orders/{orderId}/cancel`, transitions the aggregate to `CancellationPending`, and persists `OrderCancellationRequestedV1` in its Outbox in the same transaction.
2. Payment consumes that event. It voids an authorization before capture or refunds the full captured amount after capture, using the cancellation event ID as its stable operation ID. It publishes `PaymentCancellationSettledV1` only after the business effect is durable.
3. Inventory consumes the settlement event, releases every active order reservation idempotently, and publishes `OrderReservationsReleasedV1` after the release transaction completes.
4. Ordering consumes `OrderReservationsReleasedV1` and completes cancellation only if the order remains `CancellationPending`.

## Invariants

- The API returns `202 Accepted` after the local Ordering transaction, never an immediate cancelled result.
- Repeated cancellation requests do not enqueue a second compensation flow once the order is `CancellationPending` or `Cancelled`.
- Void, refund, release, Inbox processing, and completion consume duplicate events without repeating the business effect.
- A payment with `PendingAuthorization` or `OutcomeUnknown` remains pending until its authorization outcome is resolved; it is not voided or refunded speculatively.
- Payment settlement failures and Inventory release failures remain in their producer Outbox retry state. Ordering remains `CancellationPending` for diagnostics/manual recovery.

## Explicit Lab Boundary

`Confirmed` is cancellable in this lab and triggers refund plus release. A future `FulfillmentStarted` or `Shipped` state will reject cancellation, but those fulfillment states are out of scope for this slice.
