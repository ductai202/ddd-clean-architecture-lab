using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Application.Reservations;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Inventory.Infrastructure.Consumers;

public sealed class PaymentAuthorizedConsumer(InventoryDbContext database)
    : IIntegrationEventHandler<PaymentAuthorizedV1>
{
    public const string ConsumerName = "Inventory.PaymentAuthorizedConsumer";

    public async Task Handle(PaymentAuthorizedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(
                message => message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName,
                cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var handler = new ReserveStockHandler(
            new StockItemRepository(database),
            new InventoryIntegrationEventOutbox(database));

        foreach (var item in integrationEvent.Items
                 .GroupBy(item => item.Sku, StringComparer.Ordinal)
                 .Select(group => new { Sku = group.Key, Quantity = group.Sum(item => item.Quantity) }))
        {
            await handler.Handle(
                new ReserveStockCommand(integrationEvent.OrderId, item.Sku, item.Quantity),
                cancellationToken);
        }

        database.InboxMessages.Add(new InboxMessage(
            integrationEvent.EventId,
            ConsumerName,
            DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}