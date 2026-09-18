# Order Fulfillment Lab Architecture

## Purpose And Scope

Order Fulfillment Lab is a .NET 10 modular monolith used to practice DDD, Clean Architecture, PostgreSQL, EF Core migrations, and reliable asynchronous integration events. It models a small order lifecycle with four bounded contexts:

- Catalog owns sellable product snapshots.
- Ordering owns order lifecycle, cancellation intent, request idempotency, and the public order API.
- Payment owns payment authorization, verification, capture state, void/refund compensation, and reservation coordination.
- Inventory owns available stock and reservations.

This is one deployable ASP.NET Core process, but contexts do not share entities or `DbContext` instances. Cross-context communication uses versioned contracts and durable Outbox messages.

## Component And Data Ownership

```mermaid
flowchart LR
    Client[Client] --> Api[ASP.NET Core Minimal API]
    Api --> Ordering[Ordering Context]
    Api --> Diagnostics[Diagnostics Endpoints]

    Ordering --> OrderingDb[(ordering schema)]
    Payment[Payment Context] --> PaymentDb[(payment schema)]
    Inventory[Inventory Context] --> InventoryDb[(inventory schema)]
    Catalog[Catalog Context] --> CatalogDb[(catalog schema)]

    Ordering -. versioned events .-> Router[Integration Event Router]
    Payment -. versioned events .-> Router
    Inventory -. versioned events .-> Router
    Router --> Ordering
    Router --> Payment
    Router --> Inventory

    Worker[Outbox Background Service] --> Ordering
    Worker --> Payment
    Worker --> Inventory
    Worker --> Verify[Payment Verification Processor]
    Verify --> Payment
```

Each context persists its aggregate changes, Inbox record, and Outbox messages in its own PostgreSQL transaction. The schemas are isolated even though the lab uses the same dedicated `order_lab` database. EF Core migrations are owned and applied per context: Catalog, Ordering, Payment, and Inventory.

| Context | Owns | Does not own |
|---|---|---|
| Catalog | Product availability and snapshot data | Order/payment/reservation state |
| Ordering | `Order`, lifecycle state, cancellation intent, request idempotency | Provider operations or stock quantities |
| Payment | `Payment`, authorization outcome, capture/void/refund operations, reservation workflow | Order aggregate or inventory rows |
| Inventory | `StockItem`, available quantity, reservations and releases | Payment or order aggregates |

## Runtime Topology

The API accepts an asynchronous command, commits only local state, then returns `202 Accepted`. `OutboxBackgroundService` polls each context's Outbox approximately every two seconds. Its dispatchers use PostgreSQL `FOR UPDATE SKIP LOCKED`, and `IntegrationEventRouter` fans an event out to every registered handler. `PaymentVerificationProcessor` runs on the same cadence to resolve `OutcomeUnknown` payments by checking the original provider attempt.

Current public endpoints:

- `POST /orders` requires `Idempotency-Key` and returns an accepted order ID.
- `POST /orders/{orderId}/cancel` returns `202 Accepted` for an existing cancellable order, or `404 Not Found` when it is absent.
- `POST /orders/{orderId}/fulfillment/start` and `/fulfillment/ship` are operator/admin commands for the Ordering-owned fulfillment lifecycle.
- `GET /health/live` checks process liveness without database access.
- `GET /health/ready` checks all four database contexts and reports per-context status.
- `GET /diagnostics/outbox/pending` and `GET /diagnostics/outbox/failed` show delivery work needing attention; they require an operator or admin actor.
- `GET /diagnostics/orders/{orderId}` shows order-oriented diagnostic data and requires an operator or admin actor.
- `GET /diagnostics/ordering/inbox` and `/diagnostics/ordering/audit` expose bounded operator diagnostics.

Local API requests authenticate through synthetic `X-Actor-Id` and `X-Actor-Role`
headers. Customer actors can place and cancel orders; operator and admin actors can
read diagnostics. `CorrelationIdMiddleware` normalizes `X-Correlation-ID` and adds it
to every response. API exceptions are mapped to stable error codes, and Ordering
records command audit metadata transactionally with order/outbox changes. The host
also exposes built-in `ActivitySource` and `Meter` instruments for outbox dispatch,
retry, and duration metrics; production JWT/OIDC and exporter wiring are deferred.

## Integration Event Catalog

| Event | Produced by | Main consumer purpose |
|---|---|---|
| `OrderPlacedV1` | Ordering | Start payment authorization |
| `OrderCancellationRequestedV1` | Ordering | Settle payment compensation |
| `PaymentAuthorizedV1` | Payment | Reserve stock and project authorization to Ordering |
| `PaymentOutcomeUnknownV1` | Payment | Diagnostic record of uncertain authorization |
| `PaymentDeclinedV1` | Payment | Diagnostic record of declined authorization |
| `AllStockReservedV1` | Payment | Allow Ordering to record reservation completion |
| `PaymentCapturedV1` | Payment | Allow Ordering to confirm the order |
| `PaymentVoidedV1` | Payment | Release stock after reservation failure |
| `PaymentCancellationSettledV1` | Payment | Release stock after cancellation settlement |
| `StockReservedV1` | Inventory | Advance Payment reservation workflow |
| `StockReservationRejectedV1` | Inventory | Void Payment and fail Ordering |
| `StockReleasedV1` | Inventory | Audit individual release |
| `OrderReservationsReleasedV1` | Inventory | Complete cancellation in Ordering |

## User Workflows

### 1. Successful Order: `card-ok`

The happy path captures payment only after Payment has collected successful reservations for every expected SKU quantity.

```mermaid
sequenceDiagram
    participant Customer
    participant Ordering
    participant OrderingOutbox as Ordering Outbox
    participant Payment
    participant PaymentOutbox as Payment Outbox
    participant Inventory

    Customer->>Ordering: POST order with idempotency key
    Ordering->>OrderingOutbox: OrderPlacedV1 in same transaction
    Ordering-->>Customer: 202 Accepted with orderId
    OrderingOutbox->>Payment: OrderPlacedV1
    Payment->>Payment: Authorize card-ok
    Payment->>PaymentOutbox: PaymentAuthorizedV1 and expected reservations
    PaymentOutbox->>Ordering: PaymentAuthorizedV1
    Ordering->>Ordering: PendingPayment -> PaymentAuthorized
    PaymentOutbox->>Inventory: PaymentAuthorizedV1
    Inventory->>Payment: StockReservedV1 for each SKU
    Payment->>Payment: All expected quantities received
    Payment->>PaymentOutbox: AllStockReservedV1 and PaymentCapturedV1
    PaymentOutbox->>Ordering: AllStockReservedV1
    Ordering->>Ordering: PaymentAuthorized -> StockReserved
    PaymentOutbox->>Ordering: PaymentCapturedV1
    Ordering->>Ordering: StockReserved -> PaymentCapturePending -> Confirmed
```

### 2. Declined Payment: `card-declined`

A declined authorization never asks Inventory to reserve stock. The lab currently emits `PaymentDeclinedV1` for diagnostics; Ordering remains `PendingPayment` rather than applying a terminal decline projection.

```mermaid
sequenceDiagram
    participant Customer
    participant Ordering
    participant Payment
    participant Inventory

    Customer->>Ordering: POST /orders
    Ordering->>Payment: OrderPlacedV1
    Payment->>Payment: Authorize card-declined
    Payment->>Payment: Payment status = Declined
    Payment-->>Ordering: PaymentDeclinedV1 diagnostic event
    Note over Ordering,Inventory: No PaymentAuthorizedV1 is sent and Inventory receives no reservation request
    Ordering->>Ordering: Order remains PendingPayment
```

### 3. Reservation Failure: Out Of Stock

When one reservation is rejected, Payment marks the durable reservation workflow failed and voids the uncaptured payment. Inventory then releases any earlier successful reservations. Ordering transitions to `Failed`.

```mermaid
sequenceDiagram
    participant Payment
    participant Inventory
    participant Ordering

    Payment->>Inventory: PaymentAuthorizedV1
    Inventory-->>Payment: StockReservedV1 for an earlier SKU
    Inventory-->>Payment: StockReservationRejectedV1
    Inventory-->>Ordering: StockReservationRejectedV1
    Payment->>Payment: Record workflow failure and void once
    Payment-->>Inventory: PaymentVoidedV1
    Inventory->>Inventory: Release active reservations
    Inventory-->>Inventory: StockReleasedV1 for each release
    Ordering->>Ordering: Active state becomes Failed
```

### 4. Authorization Timeout: `card-timeout`

Timeout does not cause a second authorization. Payment saves the provider attempt ID as `OutcomeUnknown`; the worker verifies that exact attempt later. A verified authorization resumes the normal reservation workflow.

```mermaid
sequenceDiagram
    participant Ordering
    participant Payment
    participant Worker as Verification Worker
    participant Provider as Payment Provider
    participant Inventory

    Ordering->>Payment: OrderPlacedV1
    Payment->>Provider: Authorize card-timeout
    Provider-->>Payment: OutcomeUnknown with provider attempt ID
    Payment->>Payment: Persist OutcomeUnknown and provider attempt ID
    Worker->>Payment: Find OutcomeUnknown payment
    Worker->>Provider: Verify the same provider attempt
    Provider-->>Worker: Authorized
    Worker->>Payment: RecordVerifiedAuthorized
    Payment-->>Inventory: PaymentAuthorizedV1
    Note over Payment,Inventory: Reservation and capture continue through the happy path
```

### 5. Cancel Before Capture: Void

Cancellation is asynchronous. Ordering reports `CancellationPending` after its local transaction and becomes `Cancelled` only after money settlement and reservation release finish.

```mermaid
sequenceDiagram
    participant Customer
    participant Ordering
    participant Payment
    participant Provider as Payment Provider
    participant Inventory

    Customer->>Ordering: POST order cancellation
    Ordering->>Ordering: RequestCancellation
    Ordering-->>Payment: OrderCancellationRequestedV1
    Ordering-->>Customer: 202 Accepted
    Payment->>Provider: Void with provider attempt and cancellation ID
    Provider-->>Payment: Success
    Payment->>Payment: Authorized -> Voided
    Payment-->>Inventory: PaymentCancellationSettledV1
    Inventory->>Inventory: Release active reservations
    Inventory-->>Ordering: OrderReservationsReleasedV1
    Ordering->>Ordering: CancellationPending -> Cancelled
```

### 6. Cancel After Capture: Full Refund

For this lab, a `Confirmed` order remains cancellable. Payment refunds the full captured amount, then Inventory releases active reservations before Ordering completes the cancellation.

```mermaid
sequenceDiagram
    participant Customer
    participant Ordering
    participant Payment
    participant Provider as Payment Provider
    participant Inventory

    Customer->>Ordering: POST order cancellation
    Ordering->>Ordering: Confirmed -> CancellationPending
    Ordering-->>Payment: OrderCancellationRequestedV1
    Payment->>Provider: Refund full amount with cancellation ID
    Provider-->>Payment: Success
    Payment->>Payment: Captured -> Refunded
    Payment-->>Inventory: PaymentCancellationSettledV1
    Inventory->>Inventory: Release active reservations
    Inventory-->>Ordering: OrderReservationsReleasedV1
    Ordering->>Ordering: CancellationPending -> Cancelled
```

### 7. Cancellation During Unknown Outcome

When a cancellation request arrives while authorization outcome is unknown, Payment persists the cancellation operation ID and acknowledges the event. After verification authorizes the existing provider attempt, Payment voids it and publishes settlement instead of publishing `PaymentAuthorizedV1`.

```mermaid
sequenceDiagram
    participant Ordering
    participant Payment
    participant Worker as Verification Worker
    participant Provider as Payment Provider
    participant Inventory

    Ordering->>Payment: OrderCancellationRequestedV1
    Payment->>Payment: Persist CancellationOperationId
    Note over Payment: Inbox acknowledgement commits and avoids retry budget exhaustion
    Worker->>Provider: Verify the original provider attempt
    Provider-->>Worker: Authorized
    Worker->>Provider: Void with provider attempt and cancellation ID
    Worker->>Payment: OutcomeUnknown becomes Authorized then Voided
    Payment-->>Inventory: PaymentCancellationSettledV1
    Inventory-->>Ordering: OrderReservationsReleasedV1
    Ordering->>Ordering: CancellationPending -> Cancelled
```

### 8. Duplicate And Out-Of-Order Delivery

Delivery is at least once, so duplicates and reordering are expected conditions rather than exceptional ones. Inbox keys are `(EventId, Consumer)` and consumers stage Inbox plus business state in one transaction. Payment operations use stable event IDs to make void/refund idempotent; Ordering ignores late authorization, reservation, and capture events once cancellation has started.

```mermaid
sequenceDiagram
    participant Broker as Outbox Dispatcher
    participant Consumer
    participant Inbox
    participant Aggregate

    Broker->>Consumer: Deliver event E
    Consumer->>Inbox: Lookup event and consumer key
    alt already processed
        Inbox-->>Consumer: Found
        Consumer-->>Broker: Acknowledge without business effect
    else first delivery
        Consumer->>Aggregate: Apply idempotent transition
        Consumer->>Inbox: Insert event and consumer key in same transaction
        Consumer-->>Broker: Acknowledge
    end
    Note over Aggregate: Early OrderReservationsReleasedV1 sets a durable marker.
    Note over Aggregate: Cancellation later completes only when both facts exist.
```

## Reliability And Recovery Rules

- Producers write their state and corresponding Outbox message atomically.
- Dispatch is at least once. Failed messages keep an attempt count, error summary, retry schedule, and eventual terminal failed state for diagnostics.
- Inbox deduplication protects each consumer, while aggregate operation IDs protect provider-facing effects; these solve separate duplicate-delivery risks.
- `Order.Version` is an EF Core optimistic concurrency token. A concurrent stale update cannot silently overwrite lifecycle state.
- Cancellation never speculates about uncertain funds. `OutcomeUnknown` is verified using its original provider attempt before the workflow settles it.
- An early `OrderReservationsReleasedV1` is preserved through `Order.ReservationsReleased`; it completes only after a cancellation request. Conversely, late normal-flow events cannot revive a cancelling or cancelled order.

## Verified Implementation Status

The following behavior is implemented and covered by domain, application, API, or PostgreSQL integration tests:

- Place-order idempotency and Order lifecycle progression.
- Multi-line reservation barrier, stock rejection compensation, and reservation release.
- Outbox dispatch, Inbox deduplication, retry visibility, and consumer fan-out.
- Ordering optimistic concurrency protection.
- Unknown payment outcome verification using the original provider attempt.
- Cancellation acceptance, authorized-payment void, captured-payment full refund, inventory release, and eventual completion.
- Cancellation duplicate delivery, delayed authorization, and early release event ordering.
- API error contracts, correlation IDs, local actor authorization, operator-only diagnostics, and Ordering audit persistence.

The latest full validation completed with `86` passing tests, a warning-as-error solution build, and formatter verification.

## Remaining Work

These items are deliberately outside the current verified slice:

1. Implement provider-level capture behavior. Current capture state is a durable domain/workflow transition; the deterministic provider currently exposes no real external capture effect.
2. Add a genuine HTTP-to-background-worker end-to-end scenario that drives dispatchers until idle, rather than invoking selected consumers directly in an integration test.
3. Expand operational visibility with Inbox, reservation, and payment-outcome diagnostics; add OpenAPI descriptions and example requests/responses.
4. Replace local synthetic authentication with production JWT/OIDC and configure OpenTelemetry exporters.
5. Containerize the workload, add health/failure drills, CI/CD, and a deployment topology. These are roadmap work, not properties of the current lab.
6. Model fulfillment states such as `FulfillmentStarted` and `Shipped`. Those states should reject cancellation and require an explicit return/refund policy rather than reusing this compensation flow.

## Reading The Code

- API composition and handler registration: `src/OrderLab.Api/Program.cs`.
- Endpoint contracts: `src/OrderLab.Api/Endpoints/`.
- Bounded contexts: `src/Modules/Catalog`, `src/Modules/Ordering`, `src/Modules/Payment`, and `src/Modules/Inventory`.
- Background dispatch and verification: `src/OrderLab.Api/Workers/` and `src/Modules/Payment/OrderLab.Payment.Infrastructure/Workers/PaymentVerificationProcessor.cs`.
- Cancellation verification evidence: `tests/OrderLab.Infrastructure.IntegrationTests/OrderCancellationSagaTests.cs`.
- Migration commands and database safety notes: `README.md`.