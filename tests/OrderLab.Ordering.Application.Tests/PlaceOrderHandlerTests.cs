using OrderLab.Catalog.Application.Products;
using OrderLab.Catalog.Contracts;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Ordering.Application.Idempotency;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Application.Tests;

public sealed class PlaceOrderHandlerTests
{
    [Fact]
    public async Task Handle_uses_catalog_snapshot_for_the_order_item()
    {
        var repository = new FakeOrderRepository();
        var handler = CreateHandler(repository, new FakeSnapshotReader([
            new ProductSnapshot(Guid.NewGuid(), "SKU-KEYBOARD", "Keyboard", 50m, "USD"),
        ]));

        var orderId = await handler.Handle(Command("key-1"), CancellationToken.None);

        Assert.Equal(orderId, repository.AddedOrder!.Id);
        Assert.Equal("Keyboard", repository.AddedOrder.Items.Single().ProductName);
        Assert.Equal(50m, repository.AddedOrder.Items.Single().UnitPrice.Amount);
    }

    [Fact]
    public async Task Handle_does_not_add_order_when_catalog_fails()
    {
        var repository = new FakeOrderRepository();
        var handler = CreateHandler(repository, new ThrowingSnapshotReader());

        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            handler.Handle(Command("key-1"), CancellationToken.None));

        Assert.Null(repository.AddedOrder);
    }

    [Fact]
    public async Task Handle_returns_original_order_without_calling_catalog_for_duplicate_key()
    {
        var originalOrderId = Guid.NewGuid();
        var reader = new FakeSnapshotReader([]);
        var handler = new PlaceOrderHandler(
            reader,
            new FakeOrderRepository(),
            new FakeIdempotencyStore(originalOrderId),
            new FakeIntegrationEventOutbox());

        var orderId = await handler.Handle(Command("key-1"), CancellationToken.None);

        Assert.Equal(originalOrderId, orderId);
        Assert.Equal(0, reader.CallCount);
    }

    [Fact]
    public async Task Handle_stages_order_placed_event_for_the_payment_workflow()
    {
        var repository = new FakeOrderRepository();
        var outbox = new FakeIntegrationEventOutbox();
        var command = Command("key-1");
        var handler = new PlaceOrderHandler(
            new FakeSnapshotReader([
                new ProductSnapshot(Guid.NewGuid(), "SKU-KEYBOARD", "Keyboard", 50m, "USD"),
            ]),
            repository,
            new FakeIdempotencyStore(),
            outbox);

        var orderId = await handler.Handle(command, CancellationToken.None);

        var integrationEvent = Assert.IsType<OrderPlacedV1>(Assert.Single(outbox.Events));
        Assert.Equal(orderId, integrationEvent.OrderId);
        Assert.Equal(command.PaymentToken, integrationEvent.PaymentToken);
        Assert.Equal(100m, integrationEvent.Amount);
        Assert.Equal("USD", integrationEvent.Currency);
    }

    private static PlaceOrderCommand Command(string idempotencyKey) => new(
        Guid.NewGuid(),
        "card-ok",
        idempotencyKey,
        [new PlaceOrderItem("SKU-KEYBOARD", 2)]);

    private static PlaceOrderHandler CreateHandler(
        FakeOrderRepository repository,
        IProductSnapshotReader snapshotReader) => new(
        snapshotReader,
        repository,
        new FakeIdempotencyStore(),
        new FakeIntegrationEventOutbox());

    private sealed class FakeSnapshotReader(IReadOnlyList<ProductSnapshot> snapshots) : IProductSnapshotReader
    {
        public int CallCount { get; private set; }

        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(snapshots);
        }
    }

    private sealed class ThrowingSnapshotReader : IProductSnapshotReader
    {
        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken) => throw new CatalogUnavailableException();
    }

    private sealed class FakeOrderRepository : IOrderRepository
    {
        public Order? AddedOrder { get; private set; }

        public Task Add(Order order, CancellationToken cancellationToken)
        {
            AddedOrder = order;
            return Task.CompletedTask;
        }

        public Task<Order?> Get(Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult<Order?>(null);
    }

    private sealed class FakeIdempotencyStore(Guid? existingOrderId = null) : IIdempotencyStore
    {
        private Guid? _existingOrderId = existingOrderId;

        public Task<Guid?> GetOrderId(string key, CancellationToken cancellationToken) =>
            Task.FromResult(_existingOrderId);

        public Task Store(string key, Guid orderId, CancellationToken cancellationToken)
        {
            _existingOrderId = orderId;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeIntegrationEventOutbox : IIntegrationEventOutbox
    {
        public List<IntegrationEvent> Events { get; } = [];

        public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}