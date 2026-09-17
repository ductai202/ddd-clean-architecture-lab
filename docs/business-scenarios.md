# Business Scenarios

## Successful Order

Business fact: a customer submits sellable products with `card-ok`.

Ordering validates the request, snapshots Catalog data, records the order and `OrderPlacedV1` atomically. Payment authorizes and persists a reservation workflow. Inventory reserves every normalized SKU quantity. Payment captures only after all expected reservations arrive, then Ordering confirms the order.

## Payment Decline And Unknown Outcome

`card-declined` records a declined Payment attempt, so no `PaymentAuthorizedV1` is produced and Inventory is not asked to reserve stock. `card-timeout` records an unknown authorization outcome and is reserved for a verification/resume workflow; no second authorization attempt may be made for that provider attempt.

## Out Of Stock

Inventory emits `StockReservationRejectedV1` for an unavailable SKU. Payment marks its workflow failed and voids the authorization. Inventory consumes `PaymentVoidedV1` and releases any reservations already held by the same order. Ordering consumes the rejection and transitions to `Failed`.

## Duplicate And Out-Of-Order Delivery

Inbox keys are `(EventId, Consumer)`. Duplicate events are accepted but do not repeat state changes. Payment's reservation workflow also stores received reservation IDs and ignores late success events after a failure, preventing a voided payment from being captured.