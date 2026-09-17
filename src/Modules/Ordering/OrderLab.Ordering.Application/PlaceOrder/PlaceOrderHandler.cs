using OrderLab.BuildingBlocks.Domain;
using OrderLab.Catalog.Application.Products;
using OrderLab.Ordering.Application.Idempotency;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Contracts.Events;

namespace OrderLab.Ordering.Application.PlaceOrder;

public sealed class PlaceOrderHandler(
    IProductSnapshotReader productSnapshotReader,
    IOrderRepository orderRepository,
    IIdempotencyStore idempotencyStore,
    IIntegrationEventOutbox outbox)
{
    public async Task<Guid> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.IdempotencyKey);

        var existingOrderId = await idempotencyStore.GetOrderId(command.IdempotencyKey, cancellationToken);
        if (existingOrderId.HasValue)
        {
            return existingOrderId.Value;
        }

        var requestedSkus = command.Items.Select(item => item.Sku).ToArray();
        var snapshots = await productSnapshotReader.GetSellableProducts(requestedSkus, cancellationToken);
        var snapshotsBySku = snapshots.ToDictionary(snapshot => snapshot.Sku, StringComparer.OrdinalIgnoreCase);
        var itemDrafts = command.Items.Select(item =>
        {
            if (!snapshotsBySku.TryGetValue(item.Sku, out var snapshot))
            {
                throw new ProductUnavailableException(item.Sku);
            }

            return new OrderItemDraft(
                snapshot.Sku,
                snapshot.Name,
                new Money(snapshot.UnitPrice, snapshot.Currency),
                item.Quantity);
        }).ToArray();

        var order = Order.Place(command.CustomerId, itemDrafts);
        await orderRepository.Add(order, cancellationToken);
        await idempotencyStore.Store(command.IdempotencyKey, order.Id, cancellationToken);
        await outbox.Add(
            new OrderPlacedV1(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                order.Id,
                order.Total.Amount,
                order.Total.Currency,
                command.PaymentToken,
                order.Items.Select(item => new OrderItemV1(item.Sku, item.Quantity)).ToArray()),
            cancellationToken);

        return order.Id;
    }
}