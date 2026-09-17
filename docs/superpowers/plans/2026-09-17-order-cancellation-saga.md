# Order Cancellation Saga Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Compensate cancellable orders through durable Ordering, Payment, and Inventory events before marking the order cancelled.

**Architecture:** Ordering owns cancellation acceptance and completion. Payment settles money and Inventory releases reservations; both own their Inbox, Outbox, and local transactions. All integration messages are at-least-once and use existing Outbox dispatch/retry behavior.

**Tech Stack:** .NET 10, ASP.NET Core Minimal API, EF Core, Npgsql, xUnit.

---

## Task 1: Domain And Contracts

- [ ] Add domain tests for idempotent cancellation request/completion and payment refund operation idempotency.
- [ ] Add `OrderCancellationRequestedV1`, `PaymentCancellationSettledV1`, and `OrderReservationsReleasedV1` contracts.
- [ ] Add only the domain methods/properties required by those tests.

## Task 2: Ordering Acceptance

- [ ] Add a repository lookup and `CancelOrderHandler` that transitions an existing order and stages the request event in one transaction.
- [ ] Add `POST /orders/{orderId}/cancel` returning `202 Accepted` and an existing order status response.
- [ ] Test duplicate cancellation requests produce one pending workflow.

## Task 3: Payment Settlement

- [ ] Consume cancellation request with a consumer-owned Inbox transaction.
- [ ] Void authorized payments or fully refund captured payments with the cancellation event ID as stable operation ID.
- [ ] Publish settlement completion and test duplicate delivery does not repeat settlement.

## Task 4: Inventory Release And Completion

- [ ] Consume settlement completion, release active reservations, and publish a release-complete event only after the local transaction commits.
- [ ] Complete the pending order only after the release event.
- [ ] Test duplicate and reordered compensation messages preserve a one-way cancellation transition.

## Task 5: Migration, Diagnostics, And Verification

- [ ] Generate migrations for persisted refund-operation tracking if the aggregate mapping changes.
- [ ] Document API, event flow, and pending-compensation recovery behavior.
- [ ] Run formatter, `-warnaserror` build, full tests, and focused end-to-end cancellation scenarios.
