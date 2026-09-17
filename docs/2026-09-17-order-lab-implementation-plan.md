# Order Fulfillment Lab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a runnable .NET 10 modular monolith demonstrating DDD and Clean Architecture through Catalog, Ordering, Payment, and Inventory workflows backed by PostgreSQL Outbox/Inbox processing.

**Architecture:** One ASP.NET Core host composes four bounded-context modules. Each module owns its Domain, Application, Infrastructure, Contracts, PostgreSQL schema, and reliable-message state; modules communicate only through narrow query ports or versioned integration events.

**Tech Stack:** .NET 10, C#, ASP.NET Core Minimal API, built-in OpenAPI, EF Core, Npgsql, PostgreSQL, `BackgroundService`, xUnit, built-in assertions, and `Microsoft.AspNetCore.Mvc.Testing`.

---

## Execution Rules

- Work only under `ddd-clean-architecture-lab/`.
- Preserve all existing uncommitted files outside the lab.
- Write behavior tests before Domain/Application implementation.
- Run the narrowest listed executable check after every substantive edit.
- Do not add MediatR, AutoMapper, a generic repository, a broker, or shared domain entities.
- Commit commands are suggested checkpoints only; do not commit unless the user asks.
- Read PostgreSQL configuration only from `ConnectionStrings__OrderLab` or API User Secrets.

## Task 1: Solution and dependency boundaries

**Files:**
- Create: `OrderLab.slnx`, `Directory.Build.props`
- Create: `src/OrderLab.Api/OrderLab.Api.csproj`
- Create: `src/OrderLab.BuildingBlocks/OrderLab.BuildingBlocks.csproj`
- Create: `Domain`, `Application`, `Infrastructure`, and `Contracts` projects under each `src/Modules/{Catalog,Ordering,Inventory,Payment}/`
- Create: `tests/OrderLab.ArchitectureTests/DependencyTests.cs`

- [ ] Scaffold all projects with `dotnet new ... --framework net10.0` and add them to `OrderLab.slnx`.
- [ ] Add only these references: `Domain -> BuildingBlocks`; `Contracts -> BuildingBlocks`; `Application -> Domain + Contracts + BuildingBlocks`; `Infrastructure -> Application + Domain + Contracts + BuildingBlocks`; `Api -> module Infrastructure + Contracts`.
- [ ] Write an architecture test that loads each Domain assembly and rejects references containing `Infrastructure`, `Application`, `AspNetCore`, `EntityFrameworkCore`, or `Npgsql`.
- [ ] Run `dotnet test tests/OrderLab.ArchitectureTests/OrderLab.ArchitectureTests.csproj`; expected: four module cases pass.
- [ ] Run `dotnet build OrderLab.slnx`; expected: zero warnings and errors.

Suggested commit: `chore: scaffold order lab module boundaries`

## Task 2: Minimal shared building blocks

**Files:**
- Create: `src/OrderLab.BuildingBlocks/Domain/Money.cs`
- Create: `src/OrderLab.BuildingBlocks/Domain/DomainEvent.cs`
- Create: `src/OrderLab.BuildingBlocks/Messaging/IntegrationEvent.cs`
- Test: `tests/OrderLab.BuildingBlocks.Tests/MoneyTests.cs`

- [ ] Write failing tests proving Money rejects negative amounts, normalizes currency, rejects addition across currencies, and rejects multiplication by non-positive quantity.
- [ ] Run `dotnet test tests/OrderLab.BuildingBlocks.Tests/OrderLab.BuildingBlocks.Tests.csproj`; expected: compile failure because `Money` is absent.
- [ ] Implement immutable `Money(decimal Amount, string Currency)` with `Add` and `Multiply` behavior.
- [ ] Add event bases containing `EventId` and `OccurredAt`; do not put module-specific events in BuildingBlocks.
- [ ] Rerun BuildingBlocks and Architecture tests; expected: pass.

Suggested commit: `feat: add minimal domain building blocks`

## Task 3: Catalog upstream model and Published Language

**Files:**
- Create: `src/Modules/Catalog/OrderLab.Catalog.Domain/Products/{Product,ProductId}.cs`
- Create: `src/Modules/Catalog/OrderLab.Catalog.Contracts/ProductSnapshot.cs`
- Create: `src/Modules/Catalog/OrderLab.Catalog.Application/Products/IProductSnapshotReader.cs`
- Test: `tests/OrderLab.Catalog.Domain.Tests/ProductTests.cs`

- [ ] Write failing Product tests for required SKU/name, price behavior, `Discontinue`, and `ResumeSelling`.
- [ ] Run Catalog Domain tests; expected: failure because Product is absent.
- [ ] Implement Product with private state and explicit `ChangePrice`, `Discontinue`, and `ResumeSelling` methods.
- [ ] Define immutable `ProductSnapshot(ProductId, Sku, Name, UnitPrice, Currency)` and `IProductSnapshotReader.GetSellableProducts(skus, ct)`.
- [ ] Verify the contract exposes no Catalog Entity, EF type, or `IQueryable`.
- [ ] Run Catalog Domain and Architecture tests; expected: pass.

Suggested commit: `feat: model catalog product boundary`

## Task 4: Ordering aggregate and lifecycle

**Files:**
- Create: `src/Modules/Ordering/OrderLab.Ordering.Domain/Orders/{Order,OrderItem,OrderStatus,OrderErrors}.cs`
- Test: `tests/OrderLab.Ordering.Domain.Tests/OrderTests.cs`

- [ ] Write failing tests for empty items, zero quantity, mixed currency, snapshotted values, total calculation, and initial `PendingPayment` state.
- [ ] Implement the smallest `Order.Place(...)` and private `OrderItem` collection that pass creation tests.
- [ ] Add failing transition tests for payment unknown/authorized, stock reserved/rejected, capture, confirmation, cancellation request, and cancellation completion.
- [ ] Prove `Confirm` rejects missing reservation or capture; prove Cancelled is terminal.
- [ ] Implement explicit behavior methods with no public status setter and no HTTP/framework types.
- [ ] Run Ordering Domain tests; expected: all transitions pass.

Suggested commit: `feat: model ordering aggregate lifecycle`

## Task 5: Idempotent Place Order use case

**Files:**
- Create: `src/Modules/Ordering/OrderLab.Ordering.Application/PlaceOrder/{PlaceOrderCommand,PlaceOrderHandler}.cs`
- Create: `src/Modules/Ordering/OrderLab.Ordering.Application/Orders/IOrderRepository.cs`
- Create: `src/Modules/Ordering/OrderLab.Ordering.Application/Idempotency/IIdempotencyStore.cs`
- Test: `tests/OrderLab.Ordering.Application.Tests/PlaceOrderHandlerTests.cs`

- [ ] Define the command with Customer ID, Payment Method, Idempotency Key, and only SKU/quantity items; do not accept price/name.
- [ ] Write a failing test proving Catalog snapshots supply trusted names/prices.
- [ ] Write a failing test proving Catalog failure adds no Order.
- [ ] Write a failing test proving a duplicate Idempotency Key returns the original Order ID without calling Catalog again.
- [ ] Implement sequence: check idempotency, query snapshots, reject missing/non-sellable SKU, create Order, add Order, record idempotency outcome.
- [ ] Run Ordering Application and Domain tests; expected: pass.

Suggested commit: `feat: add idempotent place order use case`

## Task 6: First Minimal API boundary

**Files:**
- Create: `src/OrderLab.Api/Endpoints/Orders/{PlaceOrderEndpoint,PlaceOrderRequest}.cs`
- Create: `src/OrderLab.Api/Errors/ProblemDetailsMapping.cs`
- Modify: `src/OrderLab.Api/Program.cs`
- Test: `tests/OrderLab.Api.IntegrationTests/PlaceOrderApiTests.cs`

- [ ] Write failing API tests: missing `Idempotency-Key` -> `400`; invalid quantity -> `400`; valid request -> `202` with Order ID; non-sellable SKU -> `409`; temporary Catalog failure -> `503`.
- [ ] Implement request DTO mapping without price/name fields.
- [ ] Map predictable errors to Problem Details without leaking infrastructure exceptions.
- [ ] Run `dotnet test tests/OrderLab.Api.IntegrationTests/OrderLab.Api.IntegrationTests.csproj --filter PlaceOrderApiTests`; expected: pass.
- [ ] Run full build; expected: pass.

Suggested commit: `feat: expose place order api contract`

## Task 7: PostgreSQL Catalog and Ordering persistence

**Files:**
- Create: `src/Modules/Catalog/OrderLab.Catalog.Infrastructure/Persistence/{CatalogDbContext,ProductConfiguration,ProductSnapshotReader}.cs`
- Create: `src/Modules/Ordering/OrderLab.Ordering.Infrastructure/Persistence/{OrderingDbContext,OrderConfiguration,OrderRepository}.cs`
- Create: module migration files
- Test: `tests/OrderLab.Infrastructure.IntegrationTests/{CatalogPersistenceTests,OrderingPersistenceTests}.cs`

- [ ] Add stable .NET 10-compatible EF Core Design and Npgsql packages only to Infrastructure projects.
- [ ] Write a PostgreSQL test proving Catalog returns only sellable snapshots.
- [ ] Write a PostgreSQL test that saves an Order plus Outbox intent in one transaction, reloads both in a new DbContext, then proves forced rollback stores neither.
- [ ] Implement `catalog` and `ordering` default schemas, mappings, repositories/projections, and Order concurrency token.
- [ ] Generate `InitialCatalog` and `InitialOrdering` migrations using the API startup project.
- [ ] Require `ConnectionStrings__OrderLab`; never silently substitute EF InMemory.
- [ ] Run focused persistence tests against PostgreSQL; expected: pass.

Suggested commit: `feat: persist catalog and ordering boundaries`

## Task 8: Outbox, Inbox, retry, and event routing

**Files:**
- Create: `src/OrderLab.BuildingBlocks/Outbox/{OutboxMessage,InboxMessage}.cs`
- Create: `src/OrderLab.BuildingBlocks/Messaging/IIntegrationEventHandler.cs`
- Create: `src/OrderLab.Api/Workers/{OutboxDispatcher,IntegrationEventRouter}.cs`
- Test: `tests/OrderLab.Infrastructure.IntegrationTests/OutboxDispatcherTests.cs`

- [ ] Write a failing test that dispatches one Event ID twice and observes one persisted business effect and one consumer Inbox row.
- [ ] Write a failing test where a handler throws once; assert attempt count, safe last-error summary, and future `NextAttemptAt`.
- [ ] Implement at-least-once claiming with PostgreSQL row locking (`FOR UPDATE SKIP LOCKED`) or equivalent atomic claim.
- [ ] Commit handler state and Inbox completion in the owning module transaction.
- [ ] Add bounded deterministic retry and visible terminal-failed state; never delete failed messages silently.
- [ ] Run the dispatcher suite five consecutive times; expected: no duplicate effects or flaky claims.

Suggested commit: `feat: add retryable outbox inbox dispatcher`

## Task 9: Payment aggregate and provider Anti-Corruption Layer

**Files:**
- Create: `src/Modules/Payment/OrderLab.Payment.Domain/Payments/{Payment,PaymentStatus}.cs`
- Create: `src/Modules/Payment/OrderLab.Payment.Application/Providers/IPaymentProvider.cs`
- Create: `src/Modules/Payment/OrderLab.Payment.Infrastructure/Providers/DeterministicPaymentProvider.cs`
- Create: `src/Modules/Payment/OrderLab.Payment.Contracts/Events/PaymentEventsV1.cs`
- Create: Payment DbContext, mappings, migrations, Outbox/Inbox
- Test: `tests/OrderLab.Payment.Domain.Tests/PaymentTests.cs`
- Test: `tests/OrderLab.Payment.Application.Tests/AuthorizePaymentHandlerTests.cs`

- [ ] Write failing tests proving capture requires authorization, void rejects capture, refund requires capture, cumulative refund cannot exceed capture, and repeated operation IDs are idempotent.
- [ ] Implement explicit `RecordAuthorized`, `RecordOutcomeUnknown`, `Capture`, `Void`, and `Refund` behavior.
- [ ] Test provider mapping: `card-ok -> Authorized`, `card-declined -> Declined`, `card-timeout -> OutcomeUnknown`.
- [ ] Test verification reuses the Payment Attempt ID and never invokes `Authorize` again.
- [ ] Persist Payment and reliable-message state under `payment` schema; generate migration.
- [ ] Run Payment Domain, Application, and PostgreSQL tests; expected: pass.

Suggested commit: `feat: add idempotent payment lifecycle`

## Task 10: Inventory aggregate and concurrency protection

**Files:**
- Create: `src/Modules/Inventory/OrderLab.Inventory.Domain/Stock/StockItem.cs`
- Create: `src/Modules/Inventory/OrderLab.Inventory.Domain/Reservations/Reservation.cs`
- Create: `src/Modules/Inventory/OrderLab.Inventory.Contracts/Events/InventoryEventsV1.cs`
- Create: Inventory DbContext, mappings, migrations, Outbox/Inbox
- Test: `tests/OrderLab.Inventory.Domain.Tests/StockItemTests.cs`
- Test: `tests/OrderLab.Infrastructure.IntegrationTests/InventoryConcurrencyTests.cs`

- [ ] Write failing Domain tests proving available quantity never goes negative, duplicate Order reservation returns the original result, and duplicate release does not add stock twice.
- [ ] Implement `Reserve(orderId, quantity)` and `Release(reservationId)` with no public quantity setter.
- [ ] Write a PostgreSQL test where two DbContexts reserve the final item concurrently; assert exactly one success and final availability `0`.
- [ ] Add optimistic concurrency or an atomic conditional update; document why it protects the invariant beyond one in-memory aggregate instance.
- [ ] Persist Inventory under `inventory` schema and generate migration.
- [ ] Run the concurrency test ten times; expected: no oversell.

Suggested commit: `feat: reserve inventory without overselling`

## Task 11: Happy path and failure Process Manager workflow

**Files:**
- Create: module `Contracts/Events/*V1.cs` records
- Create: module `Application/Integration/*Handler.cs` handlers
- Create only if needed: `Ordering.Application/Workflow/OrderWorkflowState.cs`
- Test: `tests/OrderLab.Api.IntegrationTests/OrderWorkflowTests.cs`

- [ ] Write a failing end-to-end test: seed Catalog/Inventory, place `card-ok` order, drive workers until idle, assert Order Confirmed, Payment Captured, active Reservation, no pending Outbox rows, and at most one Inbox row per consumer/Event ID.
- [ ] Implement flow: `OrderPlacedV1 -> Authorize`; `PaymentAuthorizedV1 -> Reserve`; `StockReservedV1 -> Capture`; `PaymentCapturedV1 -> Confirm`.
- [ ] Add decline test proving Inventory is never called.
- [ ] Add out-of-stock test proving authorization is voided before unsuccessful completion.
- [ ] Add timeout test proving `PaymentVerificationPending`, existing-attempt verification, and eventual resumed outcome.
- [ ] Deliver events twice and out of order; handlers must ignore duplicate/stale effects safely.
- [ ] Run workflow tests and verify Correlation/Causation/Event/Order IDs remain traceable in structured logs.

Suggested commit: `feat: coordinate order fulfillment workflow`

## Task 12: Cancellation, void, refund, and reservation release

**Files:**
- Create: `src/Modules/Ordering/OrderLab.Ordering.Application/CancelOrder/{CancelOrderCommand,CancelOrderHandler}.cs`
- Create: compensation V1 events and handlers in owning modules
- Create: `src/OrderLab.Api/Endpoints/Orders/CancelOrderEndpoint.cs`
- Test: `tests/OrderLab.Api.IntegrationTests/OrderCancellationTests.cs`

- [ ] Write failing tests for cancellation from PendingPayment, Authorized, Reserved, and Confirmed/Captured states.
- [ ] Assert API acceptance does not immediately claim `Cancelled` when compensation remains; state must be `CancellationPending`.
- [ ] Implement Order cancellation request behavior and reject fulfillment-started cancellation with a business conflict.
- [ ] Implement idempotent void before capture and refund after capture using stable operation IDs.
- [ ] Release reservation only when permitted; duplicate release/refund/void must not repeat effects.
- [ ] Deliver refund and release outcomes in both orders and twice; assert eventual one-way transition to `Cancelled`.
- [ ] Keep failed refund/release visible for retry or manual review.

Suggested commit: `feat: compensate cancelled orders safely`

## Task 13: Diagnostics, health, and explanatory documents

**Files:**
- Create: `src/OrderLab.Api/Endpoints/Diagnostics/{OutboxEndpoints,WorkflowEndpoints}.cs`
- Create: `README.md`
- Create: `docs/{business-scenarios,architecture-decisions,exercises}.md`

- [ ] Add read-only lab endpoints for pending/failed Outbox, Inbox history, Order workflow, Payment Attempt, and Reservation state; expose no secrets or stack traces.
- [ ] Add process liveness and PostgreSQL readiness checks with distinct meanings.
- [ ] Document local PostgreSQL setup, environment/User Secrets, four migrations, run command, test command, and OpenAPI URL.
- [ ] For every reference scenario, document: `business fact -> context owner -> invariant -> use case -> transaction -> event -> failure handling -> tests`.
- [ ] Add learner exercises for reservation expiry, price quote/version, finite refund retry/manual review, RabbitMQ adapter, and Payment extraction; each includes acceptance criteria and required failure tests.
- [ ] Run Markdown diagnostics and full solution build; expected: pass.

Suggested commit: `docs: explain and expose order lab workflows`

## Task 14: Final verification

**Files:**
- Modify only lab files needed to fix failures caused by this implementation

- [ ] Run `dotnet format OrderLab.slnx --verify-no-changes`; format only this solution if needed, then rerun.
- [ ] Run `dotnet build OrderLab.slnx -warnaserror`; expected: zero warnings/errors.
- [ ] Run `dotnet test OrderLab.slnx --no-build`; expected: all Domain, Application, Architecture, PostgreSQL, API, workflow, idempotency, and concurrency tests pass.
- [ ] Start the API and manually verify: success/confirm, decline/no reservation, timeout/verification, out-of-stock/void, confirmed cancellation/refund/release, and repeated Idempotency Key returning the original Order.
- [ ] Search for forbidden dependencies with `rg "EntityFrameworkCore|Npgsql|AspNetCore|DbContext" src/Modules`; expected: no framework hits in Domain and no DbContext hits in Application.
- [ ] Run `git status --short ddd-clean-architecture-lab` and inspect `git diff -- ddd-clean-architecture-lab`; verify no file outside the lab changed.

Suggested commit: `feat: complete ddd clean architecture order lab`

## Review Checkpoints

1. **After Task 6:** framework-light vertical slice from HTTP through Catalog snapshot to Order aggregate.
2. **After Task 8:** PostgreSQL ownership plus reliable in-process messaging.
3. **After Task 11:** complete confirm workflow and major failure paths.
4. **After Task 14:** cancellation compensation, diagnostics, docs, and final verification.

## Spec Coverage

| Requirement | Tasks |
|---|---|
| Four bounded contexts and dependency rule | 1, 3, 4, 9, 10 |
| Catalog snapshot and synchronous failure | 3, 5, 7 |
| Order lifecycle and invariants | 4 |
| Four PostgreSQL schemas | 7, 9, 10 |
| HTTP idempotency | 5-7 |
| Outbox/Inbox/retry | 8 |
| Payment decline and unknown outcome | 9, 11 |
| Inventory concurrency | 10 |
| Full confirmation workflow | 11 |
| Cancellation and compensation | 12 |
| API, Problem Details, diagnostics | 6, 13 |
| Test layers and architecture enforcement | 1-14 |
| Decision and exercise documentation | 13 |