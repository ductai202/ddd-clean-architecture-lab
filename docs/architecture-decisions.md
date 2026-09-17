# Architecture Decisions

## Local Outbox And Consumer-Owned Inbox

Each bounded context persists its own state, Inbox receipt, and Outbox message. A generic router only discovers handlers; it does not own another context's Inbox transaction. This preserves local transaction ownership while supporting at-least-once delivery.

## Payment Coordinates Multi-Line Reservations

Inventory emits one reservation outcome per normalized SKU. Payment owns authorization, capture, and void, so it also owns the durable expected-versus-received reservation barrier. It does not query Ordering's database. Ordering advances to stock-reserved only after Payment publishes `AllStockReservedV1`.

## Optimistic Inventory Concurrency

`StockItem.Version` is an EF Core concurrency token. A real PostgreSQL test uses separate DbContexts to reserve the final unit concurrently and proves the invariant cannot rely only on one in-memory aggregate instance.

## Request Idempotency

The `Idempotency-Key` API header maps repeated place-order requests to the original order ID. This is separate from Inbox idempotency: the former protects client retries, while the latter protects integration-event retries.