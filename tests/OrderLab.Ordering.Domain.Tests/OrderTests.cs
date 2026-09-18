using OrderLab.BuildingBlocks.Domain;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Domain.Tests;

public sealed class OrderTests
{
    [Fact]
    public void Place_rejects_an_empty_item_list()
    {
        Assert.Throws<ArgumentException>(() => Order.Place(Guid.NewGuid(), []));
    }

    [Fact]
    public void Place_rejects_mixed_currencies()
    {
        var items = new[]
        {
            new OrderItemDraft("SKU-1", "Keyboard", new Money(50m, "USD"), 1),
            new OrderItemDraft("SKU-2", "Mouse", new Money(100_000m, "VND"), 1),
        };

        Assert.Throws<InvalidOperationException>(() => Order.Place(Guid.NewGuid(), items));
    }

    [Fact]
    public void Place_snapshots_items_and_calculates_total()
    {
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-1", "Keyboard", new Money(50m, "USD"), 2),
        ]);

        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Equal(new Money(100m, "USD"), order.Total);
        Assert.Single(order.Items);
    }

    [Fact]
    public void Confirm_requires_stock_reservation_and_payment_capture()
    {
        var order = CreateOrder();

        Assert.Throws<InvalidOperationException>(order.Confirm);
    }

    [Fact]
    public void Confirm_succeeds_after_reservation_and_capture()
    {
        var order = CreateOrder();
        order.RecordPaymentAuthorized();
        order.RecordStockReserved();
        order.RecordPaymentCaptured();

        order.Confirm();

        Assert.Equal(OrderStatus.Confirmed, order.Status);
    }

    [Fact]
    public void Fulfillment_moves_from_confirmed_to_started_and_shipped()
    {
        var order = CreateConfirmedOrder();

        order.StartFulfillment();
        Assert.Equal(OrderStatus.FulfillmentStarted, order.Status);

        order.Ship();
        Assert.Equal(OrderStatus.Shipped, order.Status);
    }

    [Fact]
    public void Fulfillment_rejects_invalid_order_states()
    {
        var order = CreateOrder();

        Assert.Throws<InvalidOperationException>(order.StartFulfillment);
        Assert.Throws<InvalidOperationException>(order.Ship);
    }

    [Fact]
    public void Fulfillment_started_order_cannot_be_cancelled()
    {
        var order = CreateConfirmedOrder();
        order.StartFulfillment();

        Assert.Throws<InvalidOperationException>(() => order.RequestCancellation());
    }

    [Fact]
    public void Cancelled_order_rejects_forward_transition()
    {
        var order = CreateOrder();
        order.RequestCancellation();
        order.CompleteCancellation();

        Assert.Throws<InvalidOperationException>(order.RecordPaymentAuthorized);
    }

    [Fact]
    public void Repeated_cancellation_request_and_completion_are_idempotent()
    {
        var order = CreateOrder();

        order.RequestCancellation();
        order.RequestCancellation();
        order.CompleteCancellation();
        order.CompleteCancellation();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    private static Order CreateOrder() => Order.Place(Guid.NewGuid(), [
        new OrderItemDraft("SKU-1", "Keyboard", new Money(50m, "USD"), 1),
    ]);

    private static Order CreateConfirmedOrder()
    {
        var order = CreateOrder();
        order.RecordPaymentAuthorized();
        order.RecordStockReserved();
        order.RecordPaymentCaptured();
        order.Confirm();
        return order;
    }
}