using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Ordering.Application.CancelOrder;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Application.Tests;

public sealed class CancelOrderHandlerTests
{
    [Fact]
    public async Task Handle_marks_an_existing_order_pending_and_stages_a_single_cancellation_event()
    {
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-KEYBOARD", "Keyboard", new Money(50m, "USD"), 1),
        ]);
        var outbox = new RecordingOutbox();
        var handler = new CancelOrderHandler(new RecordingOrderRepository(order), outbox);

        await handler.Handle(new CancelOrderCommand(order.Id), CancellationToken.None);
        await handler.Handle(new CancelOrderCommand(order.Id), CancellationToken.None);

        Assert.Equal(OrderStatus.CancellationPending, order.Status);
        var cancellation = Assert.IsType<OrderCancellationRequestedV1>(Assert.Single(outbox.Events));
        Assert.Equal(order.Id, cancellation.OrderId);
    }

    private sealed class RecordingOrderRepository(Order? order) : IOrderRepository
    {
        public Task Add(Order addedOrder, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Order?> Get(Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult(orderId == order?.Id ? order : null);
    }

    private sealed class RecordingOutbox : IIntegrationEventOutbox
    {
        public List<IntegrationEvent> Events { get; } = [];

        public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}