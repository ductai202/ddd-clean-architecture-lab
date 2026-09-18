using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.Ordering.Domain.Orders;

public sealed class Order
{
    private List<OrderItem> _items = [];
    private bool _paymentCaptured;
    private bool _stockReserved;

    private Order()
    {
        Total = null!;
    }

    private Order(Guid id, Guid customerId, List<OrderItem> items, Money total)
    {
        Id = id;
        CustomerId = customerId;
        _items = items;
        Total = total;
        Status = OrderStatus.PendingPayment;
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items;

    public Money Total { get; private set; }

    public OrderStatus Status { get; private set; }

    public int Version { get; private set; }

    public bool ReservationsReleased { get; private set; }

    public static Order Place(Guid customerId, IReadOnlyCollection<OrderItemDraft> itemDrafts)
    {
        if (itemDrafts.Count == 0)
        {
            throw new ArgumentException("An order requires at least one item.", nameof(itemDrafts));
        }

        var items = itemDrafts.Select(OrderItem.FromDraft).ToList();
        var currency = items[0].UnitPrice.Currency;

        if (items.Any(item => !string.Equals(item.UnitPrice.Currency, currency, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("An order can contain one currency only.");
        }

        var total = items.Select(item => item.LineTotal).Aggregate((sum, next) => sum.Add(next));
        return new Order(Guid.NewGuid(), customerId, items, total);
    }

    public void RecordPaymentVerificationPending()
    {
        EnsureActive();
        AdvanceTo(OrderStatus.PaymentVerificationPending);
    }

    public void RecordPaymentAuthorized()
    {
        EnsureActive();
        AdvanceTo(OrderStatus.PaymentAuthorized);
    }

    public void RecordStockReserved()
    {
        EnsureActive();
        if (Status != OrderStatus.PaymentAuthorized)
        {
            throw new InvalidOperationException("Stock requires an authorized payment.");
        }

        _stockReserved = true;
        AdvanceTo(OrderStatus.StockReserved);
    }

    public void RecordPaymentCaptured()
    {
        EnsureActive();
        if (!_stockReserved)
        {
            throw new InvalidOperationException("Payment capture requires reserved stock.");
        }

        _paymentCaptured = true;
        AdvanceTo(OrderStatus.PaymentCapturePending);
    }

    public void RecordStockReservationRejected()
    {
        EnsureActive();
        AdvanceTo(OrderStatus.Failed);
    }

    public void Confirm()
    {
        EnsureActive();
        if (!_stockReserved || !_paymentCaptured)
        {
            throw new InvalidOperationException("Order confirmation requires stock and payment.");
        }

        AdvanceTo(OrderStatus.Confirmed);
    }

    public void RequestCancellation()
    {
        if (Status is OrderStatus.CancellationPending or OrderStatus.Cancelled)
        {
            return;
        }

        EnsureActive();
        AdvanceTo(OrderStatus.CancellationPending);
        if (ReservationsReleased)
        {
            CompleteCancellation();
        }
    }

    public void StartFulfillment()
    {
        if (Status != OrderStatus.Confirmed)
        {
            throw new InvalidOperationException("Fulfillment can start only for a confirmed order.");
        }

        AdvanceTo(OrderStatus.FulfillmentStarted);
    }

    public void Ship()
    {
        if (Status != OrderStatus.FulfillmentStarted)
        {
            throw new InvalidOperationException("An order must start fulfillment before it can ship.");
        }

        AdvanceTo(OrderStatus.Shipped);
    }

    public void RecordReservationsReleased()
    {
        if (Status == OrderStatus.Cancelled)
        {
            return;
        }

        ReservationsReleased = true;
        if (Status == OrderStatus.CancellationPending)
        {
            CompleteCancellation();
        }
    }

    public void CompleteCancellation()
    {
        if (Status == OrderStatus.Cancelled)
        {
            return;
        }

        if (Status != OrderStatus.CancellationPending)
        {
            throw new InvalidOperationException("Cancellation was not requested.");
        }

        AdvanceTo(OrderStatus.Cancelled);
    }

    private void AdvanceTo(OrderStatus status)
    {
        Status = status;
        Version++;
    }

    private void EnsureActive()
    {
        if (Status is OrderStatus.Cancelled or OrderStatus.Failed or OrderStatus.FulfillmentStarted or OrderStatus.Shipped)
        {
            throw new InvalidOperationException("A terminal order cannot change state.");
        }
    }
}