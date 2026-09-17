# Order Fulfillment Lab

A .NET 10 modular-monolith lab for DDD, Clean Architecture, PostgreSQL, and reliable integration events.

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
- `GET /health/live`
- `GET /health/ready`
- `GET /diagnostics/outbox/pending`
- `GET /diagnostics/outbox/failed`
- `GET /diagnostics/orders/{orderId}`

## Order Flow

`OrderPlacedV1 -> PaymentAuthorizedV1 -> StockReservedV1 -> AllStockReservedV1 -> PaymentCapturedV1 -> Confirmed`

For multi-line orders, Payment persists expected SKU quantities and waits until Inventory has reserved every expected line before it captures. A stock rejection produces `PaymentVoidedV1`; Inventory releases active reservations and Ordering marks the order as failed.

For `card-timeout`, Payment records `OutcomeUnknown` with the provider attempt ID. The periodic worker verifies that same attempt instead of authorizing again, then publishes the normal `PaymentAuthorizedV1` event so the inventory workflow can resume.

## Reliability Model

Producers stage state and an Outbox message in their own PostgreSQL transaction. Dispatch is at-least-once and uses `FOR UPDATE SKIP LOCKED`. Each consumer owns its Inbox row and business state transaction, so repeated deliveries do not repeat business effects. Failed dispatches remain visible with attempt count, error summary, and retry/terminal-failed state.

Integration tests initialize schemas through the same official migrations. The fixture retains a narrowly scoped history baseline only for the pre-existing local lab schema, allowing the test suite to run without destructive schema resets.