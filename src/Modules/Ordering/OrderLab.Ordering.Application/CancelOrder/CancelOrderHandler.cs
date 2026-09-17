using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Contracts.Events;

namespace OrderLab.Ordering.Application.CancelOrder;

public sealed record CancelOrderCommand(Guid OrderId);

public sealed class CancelOrderHandler(IOrderRepository orderRepository, IIntegrationEventOutbox outbox)
{
    public async Task Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentOutOfRangeException.ThrowIfEqual(command.OrderId, Guid.Empty);

        var order = await orderRepository.Get(command.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("The order was not found.");
        if (order.Status is OrderLab.Ordering.Domain.Orders.OrderStatus.CancellationPending or
            OrderLab.Ordering.Domain.Orders.OrderStatus.Cancelled)
        {
            return;
        }

        order.RequestCancellation();
        await outbox.Add(new OrderCancellationRequestedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            order.Id), cancellationToken);
    }
}