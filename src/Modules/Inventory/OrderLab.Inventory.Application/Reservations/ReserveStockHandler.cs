using OrderLab.Inventory.Contracts.Events;
using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Application.Reservations;

public sealed record ReserveStockCommand(Guid OrderId, string Sku, int Quantity);

public sealed class ReserveStockHandler(
    IStockItemRepository stockItemRepository,
    IIntegrationEventOutbox outbox)
{
    public async Task<Guid?> Handle(ReserveStockCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentOutOfRangeException.ThrowIfEqual(command.OrderId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Sku);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(command.Quantity);

        var stockItem = await stockItemRepository.GetBySku(command.Sku, cancellationToken)
            ?? throw new InvalidOperationException($"Stock item '{command.Sku}' was not found.");
        var existingReservation = stockItem.Reservations.SingleOrDefault(reservation =>
            reservation.OrderId == command.OrderId && !reservation.IsReleased);
        try
        {
            var reservation = stockItem.Reserve(command.OrderId, command.Quantity);

            if (existingReservation is null)
            {
                await outbox.Add(
                    new StockReservedV1(
                        Guid.NewGuid(),
                        DateTimeOffset.UtcNow,
                        reservation.Id,
                        command.OrderId,
                        stockItem.Sku,
                        reservation.Quantity),
                    cancellationToken);
            }

            return reservation.Id;
        }
        catch (InsufficientStockException)
        {
            await outbox.Add(
                new StockReservationRejectedV1(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    command.OrderId,
                    stockItem.Sku,
                    command.Quantity),
                cancellationToken);
            return null;
        }
    }
}