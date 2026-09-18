# Saga And System Design

## Saga used by this project

Order fulfillment is implemented as a distributed-style saga inside a modular monolith. The bounded contexts remain separate even though they share one PostgreSQL server and one process.

The happy path is:

`Ordering -> Payment -> Inventory -> Payment -> Ordering`

1. Ordering accepts a command and writes the order, idempotency record, and `OrderPlacedV1` to its local database transaction.
2. Ordering's Outbox dispatcher publishes the event to the in-process `IntegrationEventRouter`.
3. Payment authorizes the synthetic provider operation and writes its state plus payment outbox event.
4. Inventory reserves every requested line. Payment waits for the reservation barrier before capture.
5. Ordering consumes payment authorization, stock reservation, and capture events before confirming the order.

Cancellation is a compensation saga:

`CancellationRequested -> Payment void/refund -> Inventory release -> Order cancelled`

The steps are asynchronous and can arrive repeatedly or out of order. Inbox records deduplicate each consumer, and the order aggregate stores the durable `ReservationsReleased` fact so an early release event is not lost.

Timeout recovery is a recovery branch. Payment persists `OutcomeUnknown` and the provider attempt ID. `PaymentVerificationProcessor` verifies the same attempt instead of authorizing again. If cancellation is pending, it voids the resolved operation and emits settlement without publishing normal-flow authorization.

## Tools and how they are used

- **ASP.NET Core Minimal API**: composition root, HTTP endpoints, authentication middleware, authorization policies, health, diagnostics, and hosted worker registration.
- **EF Core 10 + Npgsql**: each bounded context owns a `DbContext`, schema, configuration, and migrations. State and local outbox/inbox changes are committed in one local transaction.
- **PostgreSQL**: durable source of truth. `FOR UPDATE SKIP LOCKED` lets multiple dispatcher instances claim available outbox rows without double-locking the same work.
- **xUnit**: domain, application, API, architecture, and PostgreSQL integration evidence.
- **`ILogger`**: correlation-scoped operational logs without sensitive request data.
- **`ActivitySource` and `Meter`**: built-in tracing and metrics hooks without forcing an exporter into the lab.

There is no Kafka, RabbitMQ, service mesh, or external workflow engine. The in-process router is intentionally replaceable: event contracts and outbox boundaries are already explicit, so a real broker can be introduced later if scale or deployment topology requires it.

## System-design patterns

- **DDD bounded contexts**: Catalog, Ordering, Payment, and Inventory own different models and persistence boundaries.
- **Modular monolith**: one deployable process with explicit module contracts; the boundaries support later extraction without prematurely paying distributed-system cost.
- **Clean Architecture**: domain rules do not depend on EF Core or ASP.NET; application ports are implemented by infrastructure adapters.
- **Transactional Outbox**: business state and an integration message are committed atomically, preventing a successful state change with a lost message.
- **Inbox/idempotent consumer**: consumers record `(EventId, Consumer)` and skip repeated delivery.
- **At-least-once delivery**: dispatch retries failures and leaves failed work visible; consumers must be idempotent.
- **Compensation saga**: cancellation does not roll back remote work. It issues explicit void/refund and stock-release actions.
- **Choreography with local orchestration**: contexts react to versioned events; Payment owns the reservation barrier and timeout verification because it owns those facts.
- **Optimistic concurrency**: `Order.Version` prevents stale lifecycle updates from silently overwriting newer state.
- **Idempotency key**: HTTP place-order retries reuse the original order identity.
- **Correlation and audit**: requests, worker actions, and order command transitions remain diagnosable without storing secrets.
- **Health/readiness separation**: liveness checks process availability; readiness checks all context databases and worker visibility.

## Fulfillment lifecycle

After the payment/inventory saga confirms an order, an operator or future fulfillment worker advances:

`Confirmed -> FulfillmentStarted -> Shipped`

These transitions are Ordering-owned and optimistic-concurrency protected. Cancellation is rejected after fulfillment starts. Return/refund after shipment is a separate future workflow rather than a reuse of the pre-fulfillment compensation saga.

## Deliberate scope boundaries

Event sourcing, Kafka, service mesh, Kubernetes operators, multiple vector stores, and a second agent framework are not required by this lab. They would be introduced only with a documented requirement, measurable benefit, and deployment decision. Production JWT/OIDC and telemetry exporters are also deferred; local synthetic actor headers exist only for repeatable development tests.
