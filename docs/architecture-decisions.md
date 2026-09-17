# Architecture Decisions

## Local Outbox And Consumer-Owned Inbox

Each bounded context persists its own state, Inbox receipt, and Outbox message. A generic router only discovers handlers; it does not own another context's Inbox transaction. This preserves local transaction ownership while supporting at-least-once delivery.

## Payment Coordinates Multi-Line Reservations

Inventory emits one reservation outcome per normalized SKU. Payment owns authorization, capture, and void, so it also owns the durable expected-versus-received reservation barrier. It does not query Ordering's database. Ordering advances to stock-reserved only after Payment publishes `AllStockReservedV1`.

## Unknown Payment Outcome Recovery

An authorization timeout is not retried as a new authorization. Payment persists the provider attempt ID with `OutcomeUnknown`; a Payment-owned periodic processor verifies that exact attempt and atomically stages the resumed `PaymentAuthorizedV1` event with persisted reservation expectations. A verification failure leaves the payment unresolved for a later retry.

## Optimistic Inventory Concurrency

`StockItem.Version` is an EF Core concurrency token. A real PostgreSQL test uses separate DbContexts to reserve the final unit concurrently and proves the invariant cannot rely only on one in-memory aggregate instance.

`Order.Version` applies the same protection to lifecycle transitions. A stale worker cannot silently overwrite a newer authorization, reservation, capture, or cancellation transition; it receives a concurrency conflict that the owning retry policy can handle.

## Request Idempotency

The `Idempotency-Key` API header maps repeated place-order requests to the original order ID. This is separate from Inbox idempotency: the former protects client retries, while the latter protects integration-event retries.

## Context-Owned EF Core Migrations

Catalog, Ordering, Payment, and Inventory each own an EF Core migration assembly beside their DbContext. A deployment applies all four context migrations to the dedicated `order_lab` database; contexts still remain schema-isolated and never share a DbContext. The original local lab schema predated migration history, so it was one-time baselined after verifying it matched the generated initial migrations. This baseline is only for that known schema and is not a replacement for applying migrations to new environments.