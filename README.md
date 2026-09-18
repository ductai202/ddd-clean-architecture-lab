# Order Fulfillment Lab

A .NET 10 modular-monolith lab for DDD, Clean Architecture, PostgreSQL, and reliable integration events.

Read [the architecture overview](docs/architecture-overview.md) for bounded-context ownership, user-case workflow diagrams, reliability rules, verified behavior, and intentionally remaining scope.

## Bounded Contexts

- Catalog owns sellable product snapshots.
- Ordering owns orders, lifecycle state, and request idempotency.
- Payment owns authorization, capture, void, and the multi-line reservation workflow.
- Inventory owns available quantity and reservations.

Each context has Domain, Application, Infrastructure, and Contracts projects. Contexts communicate through versioned integration events or narrow application ports; they do not share entities or database contexts.

## Prerequisites

- .NET SDK 10
- PostgreSQL with a dedicated `order_lab` database

Configure the API User Secrets with a PostgreSQL connection string:

```powershell
dotnet user-secrets set "ConnectionStrings:OrderLab" "Host=localhost;Database=order_lab;Username=postgres;Password=your-password" --project src/OrderLab.Api/OrderLab.Api.csproj
```

The integration tests use the same User Secret. Use only synthetic payment tokens such as `card-ok`, `card-declined`, and `card-timeout`.

## Run And Test

```powershell
dotnet ef database update --project src/Modules/Catalog/OrderLab.Catalog.Infrastructure/OrderLab.Catalog.Infrastructure.csproj --startup-project src/OrderLab.Api/OrderLab.Api.csproj --context CatalogDbContext
dotnet ef database update --project src/Modules/Ordering/OrderLab.Ordering.Infrastructure/OrderLab.Ordering.Infrastructure.csproj --startup-project src/OrderLab.Api/OrderLab.Api.csproj --context OrderingDbContext
dotnet ef database update --project src/Modules/Payment/OrderLab.Payment.Infrastructure/OrderLab.Payment.Infrastructure.csproj --startup-project src/OrderLab.Api/OrderLab.Api.csproj --context PaymentDbContext
dotnet ef database update --project src/Modules/Inventory/OrderLab.Inventory.Infrastructure/OrderLab.Inventory.Infrastructure.csproj --startup-project src/OrderLab.Api/OrderLab.Api.csproj --context InventoryDbContext
dotnet run --project src/OrderLab.Api/OrderLab.Api.csproj
dotnet test OrderLab.slnx --no-restore
```

Each context owns a separate initial EF Core migration. On a new `order_lab` database, run all four updates before starting the API. The existing lab database was created before migrations existed, so its verified matching schemas were baselined once in `__EFMigrationsHistory`; do not rerun an initial migration against a separately hand-created schema. Subsequent migrations apply normally through the commands above.

The current host exposes:

- `POST /orders` with `Idempotency-Key`
- `POST /orders/{orderId}/cancel`
- `POST /orders/{orderId}/fulfillment/start` (operator or admin actor)
- `POST /orders/{orderId}/fulfillment/ship` (operator or admin actor)
- `GET /health/live`
- `GET /health/ready`
- `GET /diagnostics/outbox/pending` (operator or admin actor)
- `GET /diagnostics/outbox/failed` (operator or admin actor)
- `GET /diagnostics/orders/{orderId}` (operator or admin actor)
- `GET /diagnostics/ordering/inbox` (operator or admin actor)
- `GET /diagnostics/ordering/audit` (operator or admin actor)

See [diagnostics](docs/diagnostics.md), [observability](docs/observability.md), and
[saga and system design](docs/saga-and-system-design.md) for the operational model,
tools, and design patterns used by the lab.

In local development, command endpoints use synthetic actor headers:
`X-Actor-Id` and `X-Actor-Role`, where the role is `customer`, `operator`, or
`admin`. This is intentionally a local authentication handler; production JWT/OIDC
and external telemetry exporters remain deferred. Every response includes a bounded
`X-Correlation-ID` and API failures use a stable error code, status, title, detail,
and optional field-level validation errors. Ordering records command audit metadata
in the `ordering.audit_entries` table without storing payment tokens or request bodies.

## Order Flow

`OrderPlacedV1 -> PaymentAuthorizedV1 -> StockReservedV1 -> AllStockReservedV1 -> PaymentCapturedV1 -> Confirmed`

After confirmation, Ordering owns the fulfillment lifecycle:
`Confirmed -> FulfillmentStarted -> Shipped`. Cancellation is rejected after fulfillment starts; return/refund is a separate future workflow.

For multi-line orders, Payment persists expected SKU quantities and waits until Inventory has reserved every expected line before it captures. A stock rejection produces `PaymentVoidedV1`; Inventory releases active reservations and Ordering marks the order as failed.

For `card-timeout`, Payment records `OutcomeUnknown` with the provider attempt ID. The periodic worker verifies that same attempt instead of authorizing again, then publishes the normal `PaymentAuthorizedV1` event so the inventory workflow can resume.

## Cancellation Flow

`POST /orders/{orderId}/cancel` accepts a cancellable order and returns `202 Accepted`. Ordering moves to `CancellationPending` and stages `OrderCancellationRequestedV1`; it becomes `Cancelled` only after Payment has settled the funds and Inventory has released reservations.

- An authorized payment is voided; a captured payment is fully refunded.
- For `card-timeout`, Payment persists the cancellation operation while the authorization outcome is unknown. The verification worker checks the same provider attempt, voids it after authorization resolves, and emits `PaymentCancellationSettledV1` without publishing a normal authorization event.
- Payment then emits `PaymentCancellationSettledV1`; Inventory releases active reservations and emits `OrderReservationsReleasedV1`; Ordering completes cancellation.
- Consumers acknowledge repeated or out-of-order messages through their Inbox. An early reservation-release event is recorded durably and completes cancellation only after the cancellation request arrives. Late authorization, reservation, and capture events cannot advance a cancelling or cancelled order.

## Reliability Model

Producers stage state and an Outbox message in their own PostgreSQL transaction. Dispatch is at-least-once and uses `FOR UPDATE SKIP LOCKED`. Each consumer owns its Inbox row and business state transaction, so repeated deliveries do not repeat business effects. Failed dispatches remain visible with attempt count, error summary, and retry/terminal-failed state.

Integration tests initialize schemas through the same official migrations. The fixture retains a narrowly scoped history baseline only for the pre-existing local lab schema, allowing the test suite to run without destructive schema resets.