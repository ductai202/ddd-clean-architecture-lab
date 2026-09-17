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
dotnet run --project src/OrderLab.Api/OrderLab.Api.csproj
dotnet test OrderLab.slnx --no-restore
```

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

## Reliability Model

Producers stage state and an Outbox message in their own PostgreSQL transaction. Dispatch is at-least-once and uses `FOR UPDATE SKIP LOCKED`. Each consumer owns its Inbox row and business state transaction, so repeated deliveries do not repeat business effects. Failed dispatches remain visible with attempt count, error summary, and retry/terminal-failed state.

The test fixture currently uses generated and incremental PostgreSQL DDL because the `dotnet-ef` CLI is not installed in this environment. Official migrations remain a planned replacement before production use.