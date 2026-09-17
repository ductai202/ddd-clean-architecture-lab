# Order Fulfillment DDD and Clean Architecture Lab

## 1. Purpose

This lab teaches how to move from business requirements to a working C# design using Domain-Driven Design and Clean Architecture. It is intentionally separate from the existing learning program in the repository.

The first implementation is a modular monolith whose modules are designed as independently owned bounded contexts. This preserves focus on domain boundaries and dependency direction before adding deployment, networking, and broker complexity.

The lab uses a reference-first approach:

1. Document the business problem and unresolved questions.
2. Show how each domain and architecture decision follows from that problem.
3. Implement one complete reference workflow.
4. Leave focused extensions for the learner to implement and defend.

## 2. Scope

### In scope

- Manage a minimal product catalog.
- Place an order using current catalog product data.
- Snapshot product name and price into the order.
- Authorize payment before reserving stock.
- Reserve stock after payment authorization.
- Capture payment and confirm the order after stock reservation.
- Handle declined payment and unknown payment outcomes.
- Cancel before and after payment capture.
- Void an authorization or refund a captured payment as compensation.
- Release inventory reservations when cancellation permits it.
- Store integration messages transactionally in PostgreSQL Outbox tables.
- Dispatch messages with an in-process background worker.
- Make message processing and externally requested order creation idempotent.
- Expose Minimal API endpoints and OpenAPI documentation.
- Demonstrate domain, application, infrastructure, contract, API, concurrency, and idempotency tests.

### Out of scope for the first implementation

- Separate deployable microservices.
- RabbitMQ, Kafka, or a cloud message broker.
- User authentication and production authorization policy.
- Shipping and fulfillment execution beyond the condition needed for cancellation.
- Promotions, tax, multiple warehouses, partial fulfillment, or split payment.
- Real payment-provider integration or storage of card details.
- Event sourcing.
- Separate read and write databases.
- Kubernetes or cloud deployment.

These omissions are deliberate. They prevent infrastructure concerns from hiding the DDD and Clean Architecture decisions the lab is meant to expose.

## 3. Initial Business Narrative

A customer orders one or more sellable catalog products. Ordering uses the catalog's current product name and price, then snapshots those values so later catalog changes cannot alter an existing order.

The system authorizes payment before reserving stock. If authorization succeeds, Inventory tries to reserve all requested stock. If reservation succeeds, Payment captures the authorization and Ordering confirms the order. If reservation fails, Payment voids the authorization and the order ends unsuccessfully.

Payment may decline or time out. A timeout means the outcome is unknown, not that authorization failed. The order enters `PaymentVerificationPending`, and a worker checks the existing payment attempt before any further action.

A customer may request cancellation. Before capture, cancellation may require voiding an authorization and releasing a reservation. After capture, cancellation is a process rather than an immediate state change: the system requests a refund, releases stock when permitted, and completes cancellation only when required compensation succeeds.

## 4. Ubiquitous Language

| Term | Meaning in this lab |
|---|---|
| Product | A Catalog item with a current name, price, currency, and sellability status. |
| Sellable | Catalog permits the product to be included in a new order. It does not mean stock is available. |
| Order | Ordering's commercial record of a customer's purchase intent and snapshotted item prices. |
| Order item | A snapshotted SKU, name, unit price, currency, and quantity within an Order. It is not a Catalog Product. |
| Payment attempt | Payment's record of one authorization operation, identified independently from the Order. |
| Authorized | The provider has reserved the amount but it has not been captured. |
| Captured | The payment amount has been collected. |
| Unknown outcome | The call timed out or failed without proving whether authorization occurred. |
| Reservation | Inventory's allocation of stock to an Order. |
| Confirmed | Required payment capture and stock reservation have succeeded. |
| Cancellation requested | Cancellation was accepted as a process, but required compensation is incomplete. |
| Cancelled | All compensation required by the current order state has completed. |
| Void | Release a payment authorization before capture. |
| Refund | Return money after capture. It is a new business action, not a database rollback. |

Terms such as `paid`, `complete`, and `processed` are intentionally avoided because they hide materially different states.

## 5. Business Rules and Invariants

### Catalog

- A product has a non-empty SKU and name.
- Price is non-negative and has a supported currency.
- Only a sellable product can be used for a new order.
- Catalog sellability and Inventory availability are separate facts.

### Ordering

- An order contains at least one item.
- Item quantity is greater than zero.
- All items in the first slice use one currency.
- The total is calculated from snapshotted unit prices and quantities.
- A client idempotency key can create at most one order.
- An order cannot be confirmed until stock is reserved and payment is captured.
- A cancelled order cannot return to an active state.
- A request to cancel a captured order moves it to `CancellationPending`; it does not immediately mark it `Cancelled`.
- Ordering never stores or accepts raw card data.

### Inventory

- Available quantity cannot become negative.
- One Order can have at most one active reservation for the same stock requirement.
- A duplicate reservation command returns the original outcome instead of reserving twice.
- Release cannot increase stock more than the reservation originally consumed.
- Concurrent reservations for the final item must allow at most one success.

### Payment

- A Payment Attempt is processed idempotently.
- Authorization must not be repeated merely because its outcome is unknown.
- Capture requires a successful authorization.
- Void applies only to an authorization that has not been captured.
- Refund applies only to captured funds and cannot exceed the captured amount minus prior refunds.
- Duplicate capture, void, or refund requests return the existing outcome without repeating the side effect.

## 6. Discovery Notes and Open Assumptions

The lab treats the following as explicit assumptions rather than universal e-commerce truth:

- Payment is authorized before stock reservation to make compensation visible.
- Capture occurs after stock reservation and before order confirmation.
- The first slice reserves all items atomically; partial reservation is not supported.
- Inventory can be released until fulfillment begins. Fulfillment itself is represented only by a cancellation guard in the first slice.
- One currency is used per order.
- `card-ok`, `card-declined`, and `card-timeout` are synthetic payment methods, not card data.
- The timeout simulator eventually resolves deterministically when its existing Payment Attempt is queried.

Questions intentionally retained for later exercises:

- Should stock reservation expire automatically?
- What happens if capture succeeds but the confirmation event cannot be processed for an extended period?
- Who may cancel after fulfillment starts?
- Should refund failure require automatic retry forever, a retry budget, or manual review?
- Does Catalog price validation need a quote/version to protect against price changes between lookup and order creation?

## 7. Bounded Contexts

### Catalog

Owns Product identity, current product description, current price, currency, and sellability. It exposes a narrow product snapshot query contract. It does not own stock.

### Ordering

Owns the Order aggregate, its snapshotted items, lifecycle, total, customer-visible status, and orchestration state needed to decide whether the order can be confirmed or cancelled.

### Inventory

Owns Stock Item quantities and Reservations. Ordering cannot read or update Inventory tables directly.

### Payment

Owns Payment Attempt, authorization, capture, void, refund, provider translation, and unknown-outcome verification.

### Context relationships

- Catalog is upstream of Ordering for product snapshots. The public query result is a Published Language inside the application, not a shared Product entity.
- Ordering publishes integration events consumed by Payment and Inventory.
- Payment and Inventory publish outcomes consumed by Ordering and by subsequent process steps.
- The synthetic payment provider is outside Payment and is protected by a provider adapter acting as an Anti-Corruption Layer.
- No context shares a domain Entity with another context.

## 8. Aggregate Decisions

### Product aggregate

`Product` is the Catalog aggregate root. It protects price and sellability transitions. Catalog queries return an immutable public snapshot rather than the aggregate itself.

### Order aggregate

`Order` is the Ordering aggregate root. `OrderItem` belongs to the aggregate and is changed only through Order behavior. The aggregate protects lifecycle transitions and monetary invariants.

The Order stores references and outcomes from other contexts, such as `PaymentAttemptId` and `ReservationId`, but does not embed Payment or Reservation entities.

### StockItem aggregate

`StockItem` is the Inventory aggregate root for quantity changes. A Reservation is owned by Inventory and linked to the Order by ID. Persistence must enforce concurrency and idempotency in addition to in-memory rules.

### Payment aggregate

`Payment` or `PaymentAttempt` is the Payment aggregate root. It owns authorization, capture, void, refund totals, provider operation IDs, and unknown-outcome verification state.

### Why aggregates stay separate

Order, Product, StockItem, and Payment have different ownership, lifecycle, consistency, and failure modes. Combining them would require large object graphs and a false cross-system transaction. Cross-context consistency is handled as an explicit workflow.

## 9. Workflow State Model

The exact names may be refined during implementation, but transitions must preserve these meanings:

```text
PendingPayment
  -> PaymentVerificationPending
  -> PaymentDeclined
  -> PaymentAuthorized

PaymentAuthorized
  -> StockReservationPending
  -> CancellationPending

StockReservationPending
  -> StockRejected -> AuthorizationVoidPending -> Cancelled
  -> StockReserved -> PaymentCapturePending

PaymentCapturePending
  -> Confirmed
  -> PaymentVerificationPending

Confirmed
  -> CancellationPending -> RefundPending -> Cancelled

Any terminal failure or cancellation state must reject invalid forward transitions.
```

The model distinguishes a customer's cancellation request from completed cancellation. It also distinguishes known failure from unknown provider outcome.

## 10. Reference Workflow

### Place order

1. Minimal API validates transport shape and requires `Idempotency-Key`.
2. Ordering Application queries Catalog's public product-snapshot contract.
3. Catalog unavailable or timed out: no Order is created; API reports a temporary dependency failure.
4. Catalog rejects unknown or non-sellable products.
5. Ordering creates an Order from trusted snapshots and calculated Money values.
6. Ordering stores the Order, idempotency record, and `OrderPlacedV1` Outbox message in one database transaction.
7. The Outbox worker claims and dispatches `OrderPlacedV1` to Payment.
8. Payment creates one Payment Attempt and calls the deterministic provider adapter.
9. Payment writes its state and outcome event to its own schema and Outbox transaction.
10. `PaymentAuthorizedV1` causes Inventory to reserve stock idempotently.
11. `StockReservedV1` causes Payment to capture idempotently.
12. `PaymentCapturedV1` allows Ordering to confirm the Order.

### Payment declined

1. Payment records a declined attempt.
2. `PaymentDeclinedV1` causes Ordering to transition to a terminal failed state.
3. Inventory is never called because authorization did not succeed.

### Payment timeout

1. Payment records `OutcomeUnknown` for the existing attempt.
2. Ordering transitions to `PaymentVerificationPending`.
3. A worker queries the provider adapter using the existing Payment Attempt ID.
4. It publishes the resolved authorized or declined outcome.
5. The system never creates a second authorization merely because the first request timed out.

### Stock rejected after authorization

1. Inventory publishes `StockReservationRejectedV1`.
2. Payment voids the existing authorization idempotently.
3. Ordering completes the unsuccessful order only after the required void outcome is known.

### Cancel after capture

1. Ordering validates that cancellation is permitted and records `CancellationPending`.
2. Ordering stores `OrderCancellationRequestedV1` in the same transaction.
3. Payment refunds captured funds idempotently.
4. Inventory releases the reservation if fulfillment has not begun.
5. Ordering marks the Order `Cancelled` only after required compensation outcomes are complete.
6. Failed refund or release remains visible and retryable; history is not rewritten.

## 11. Clean Architecture Boundaries

Each context uses these conceptual layers without requiring ceremony for every type:

### Domain

- Entities, Value Objects, aggregates, domain errors, and domain events.
- No ASP.NET Core, EF Core, Npgsql, JSON, or payment-provider types.
- Behavior protects invariants; public setters do not expose arbitrary state transitions.

### Application

- Use cases and integration-event handlers.
- Ports required by use cases, such as repositories, Catalog snapshot lookup, clock, and provider-facing capability where appropriate.
- Transaction and orchestration boundaries.
- No SQL or HTTP response construction.

### Infrastructure

- EF Core DbContexts, mappings, migrations, repositories, Outbox/Inbox persistence, provider simulator adapter, and background workers.
- Translation between provider/persistence representations and application/domain language.

### Presentation

- Minimal API route registration, request/response DTOs, authentication placeholder, validation of transport shape, and mapping outcomes to HTTP.
- No direct aggregate mutation or cross-schema DbContext access.

### Dependency rule

Domain knows no outer layer. Application depends on Domain and abstractions it owns. Infrastructure implements those abstractions. API is the composition root that wires modules together.

## 12. Proposed Solution Structure

```text
ddd-clean-architecture-lab/
  README.md
  OrderLab.slnx
  docs/
    2026-09-17-order-lab-design.md
    business-scenarios.md
    architecture-decisions.md
    exercises.md
  src/
    OrderLab.Api/
    OrderLab.BuildingBlocks/
    Modules/
      Catalog/
        OrderLab.Catalog.Domain/
        OrderLab.Catalog.Application/
        OrderLab.Catalog.Infrastructure/
        OrderLab.Catalog.Contracts/
      Ordering/
        OrderLab.Ordering.Domain/
        OrderLab.Ordering.Application/
        OrderLab.Ordering.Infrastructure/
        OrderLab.Ordering.Contracts/
      Inventory/
        OrderLab.Inventory.Domain/
        OrderLab.Inventory.Application/
        OrderLab.Inventory.Infrastructure/
        OrderLab.Inventory.Contracts/
      Payment/
        OrderLab.Payment.Domain/
        OrderLab.Payment.Application/
        OrderLab.Payment.Infrastructure/
        OrderLab.Payment.Contracts/
  tests/
    OrderLab.Ordering.Domain.Tests/
    OrderLab.Ordering.Application.Tests/
    OrderLab.Inventory.Domain.Tests/
    OrderLab.Payment.Domain.Tests/
    OrderLab.Infrastructure.IntegrationTests/
    OrderLab.Api.IntegrationTests/
```

The final project count may be reduced if a separate assembly does not enforce a useful dependency boundary. Folder and assembly count are implementation tools, not architectural goals.

## 13. Data Ownership

One local PostgreSQL database contains four schemas:

```text
catalog
ordering
inventory
payment
```

Each module owns its DbContext, migrations, tables, Outbox, and Inbox records in its schema. No module directly queries or updates another module's tables.

The earlier three-schema option was superseded when Catalog became a real bounded context. Four contexts therefore require four owned schemas.

Connection configuration:

- Environment variable: `ConnectionStrings__OrderLab`.
- Alternatively .NET User Secrets for the API project.
- No password, token, or real payment data in source control.

## 14. Messaging, Outbox, and Inbox

The first implementation uses PostgreSQL-backed Outbox tables and an in-process `BackgroundService` dispatcher.

- Aggregate/application changes and Outbox messages are committed atomically within the owning module's transaction.
- The dispatcher claims pending messages without allowing two worker loops to process the same row concurrently.
- Delivery is at least once.
- Consumers use an Inbox/processed-message record keyed by Event ID.
- Handler state changes and Inbox completion are committed together.
- Failed messages record attempt count, last error summary, and next-attempt time.
- A bounded retry policy ends in a visible failed/dead state for manual inspection in the lab.

The dispatcher is an infrastructure adapter. Replacing it with RabbitMQ publishing later must not require changes to aggregate behavior or integration-event meanings.

## 15. API Surface

The initial Minimal API surface will include:

- Manage or seed Catalog products for synthetic scenarios.
- Set or seed Inventory quantities.
- Place an Order using SKUs and quantities.
- Request Order cancellation.
- Query Order details and workflow history.
- Query Payment Attempt/refund state.
- Query Inventory reservation state.
- Query Outbox/Inbox processing state through lab-only diagnostic endpoints.

Transport DTOs are not domain entities. API errors use a consistent Problem Details representation without exposing SQL, stack traces, or provider internals.

Expected error categories include invalid input, business conflict, not found, duplicate/idempotent replay, and temporary dependency failure.

## 16. Technology Choices

- .NET 10 and C#.
- ASP.NET Core Minimal API and built-in OpenAPI support.
- EF Core with `Npgsql.EntityFrameworkCore.PostgreSQL`.
- PostgreSQL installed locally by the learner.
- `BackgroundService` for Outbox dispatch and payment verification.
- xUnit for tests.
- FluentAssertions only if its current license and package terms are acceptable at implementation time; otherwise built-in assertions or an alternative will be used.
- `Microsoft.AspNetCore.Mvc.Testing` for API integration tests.

Packages and exact versions will be verified against current official sources during implementation. No mediator, generic repository, AutoMapper, broker, or resilience package is assumed unless a demonstrated need appears.

## 17. Testing Strategy

### Domain tests

- Order creation and total calculation.
- Legal and illegal Order transitions.
- Cancellation before authorization, after authorization, and after capture.
- Stock never becomes negative.
- Duplicate reservation/release behavior.
- Payment capture, void, and refund invariants.

### Application tests

- Catalog snapshots are used rather than request prices.
- Catalog failure creates no Order.
- Use cases store Outbox intent in successful transactions.
- Duplicate Idempotency Key returns the original Order outcome.
- Integration handlers coordinate domain behavior without duplicating side effects.

### Infrastructure integration tests

- EF mappings and aggregate rehydration against PostgreSQL.
- One transaction stores business state and Outbox message.
- Inbox uniqueness prevents duplicate handling.
- Two concurrent stock reservations cannot oversell.
- Worker claiming and retry metadata behave correctly.

### API integration tests

- Request binding, validation, Problem Details, and response contracts.
- Place-order idempotency through HTTP.
- Reference happy path and selected failure paths through the complete host.

### Contract tests

- Versioned integration-event serialization and required fields.
- Consumer handlers remain compatible with published V1 contracts.

## 18. Observability and Lab Diagnostics

- Structured logs include Correlation ID, Causation ID, Event ID, Order ID, Payment Attempt ID, and Reservation ID when available.
- Outbox attempts and terminal failures are queryable.
- Workflow history records business-relevant transitions without storing sensitive payment data.
- Health checks distinguish application liveness from PostgreSQL readiness.

These features are kept small but explicit because asynchronous workflows cannot be understood safely without correlation and visible failure state.

## 19. Key Trade-offs

### Modular monolith instead of immediate microservices

Benefits: simpler local operation, debugger-friendly, one deployment, and strong focus on model boundaries. Cost: process isolation and broker behavior are not proven. Migration path: retain contracts and ownership, replace in-process adapters with network/broker adapters later.

### Authorization before reservation

Benefits: demonstrates compensation and unknown payment outcomes. Cost: more workflow states and void handling than stock-first ordering. This is a teaching choice, not a universal recommendation.

### In-process Outbox dispatch

Benefits: teaches atomic event intent, retries, and idempotency without broker administration. Cost: does not model broker topology, network partitions, or broker acknowledgements.

### Four schemas in one database

Benefits: ownership is visible while setup remains easy. Cost: PostgreSQL cannot fully prevent privileged application code from crossing boundaries; architecture tests, project references, and code review remain necessary.

### Reference-first implementation

Benefits: the learner sees one coherent end-to-end example. Cost: reading AI-written code is not mastery evidence. Follow-up features require learner implementation and explanation.

## 20. Implementation Milestones

1. Solution skeleton, module references, configuration, and architecture tests.
2. Catalog and Ordering synchronous place-order boundary with domain tests.
3. PostgreSQL schemas, migrations, repositories, and idempotent order creation.
4. Outbox/Inbox building blocks and in-process dispatcher.
5. Payment authorization simulator including declined and unknown outcomes.
6. Inventory reservation with concurrency protection.
7. Capture and order confirmation workflow.
8. Cancellation, void, refund, and release compensation workflow.
9. API/error contracts, diagnostics, integration tests, and learner exercises.

Each milestone must have a focused executable check before the next milestone begins.

## 21. Success Criteria

- The solution builds with the installed .NET 10 SDK.
- Migrations create four owned PostgreSQL schemas from an empty lab database.
- The reference happy path reaches a confirmed Order through Outbox-dispatched steps.
- Decline, timeout/verification, out-of-stock/void, and post-capture cancellation/refund have explicit observable states.
- Repeating an HTTP Idempotency Key, integration Event ID, capture, void, refund, or reservation does not repeat its business effect.
- A concurrency test demonstrates that the final stock item cannot be reserved twice.
- Domain projects do not reference ASP.NET Core, EF Core, Npgsql, or infrastructure projects.
- No module directly accesses another module's schema or domain entities.
- Documentation explains why each boundary exists and where the design is deliberately simplified.

## 22. Learning Extensions

After the reference slice, learner-owned exercises will include:

- Add reservation expiration without breaking aggregate ownership.
- Add a price quote/version and decide which context owns price-change handling.
- Implement a finite retry budget and manual-review state for failed refunds.
- Replace in-process dispatch with RabbitMQ while preserving event contracts.
- Extract Payment into a separate process and database.
- Defend whether Catalog should remain synchronous during order creation.

Each exercise must include a business scenario, boundary decision, failure mode, tests, and a short trade-off note before code changes.