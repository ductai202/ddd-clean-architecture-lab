namespace OrderLab.Inventory.Domain.Reservations;

public sealed class Reservation
{
    private Reservation()
    {
    }

    internal Reservation(Guid id, Guid orderId, int quantity)
    {
        Id = id;
        OrderId = orderId;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    public int Quantity { get; private set; }

    public bool IsReleased { get; private set; }

    internal void Release() => IsReleased = true;
}