using OrderLab.Inventory.Domain.Reservations;

namespace OrderLab.Inventory.Domain.Stock;

public sealed class StockItem
{
    private List<Reservation> _reservations = [];

    private StockItem()
    {
        Sku = null!;
    }
    private StockItem(Guid id, string sku, int availableQuantity)
    {
        Id = id;
        Sku = sku;
        AvailableQuantity = availableQuantity;
    }

    public Guid Id { get; private set; }

    public string Sku { get; private set; }

    public int AvailableQuantity { get; private set; }

    public int Version { get; private set; }

    public IReadOnlyCollection<Reservation> Reservations => _reservations;

    public static StockItem Create(string sku, int availableQuantity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        ArgumentOutOfRangeException.ThrowIfNegative(availableQuantity);
        return new StockItem(Guid.NewGuid(), sku.Trim(), availableQuantity);
    }

    public Reservation Reserve(Guid orderId, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(orderId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        var existingReservation = _reservations.SingleOrDefault(reservation =>
            reservation.OrderId == orderId && !reservation.IsReleased);
        if (existingReservation is not null)
        {
            return existingReservation;
        }

        if (quantity > AvailableQuantity)
        {
            throw new InsufficientStockException(Sku, quantity, AvailableQuantity);
        }

        AvailableQuantity -= quantity;
        Version++;
        var reservation = new Reservation(Guid.NewGuid(), orderId, quantity);
        _reservations.Add(reservation);
        return reservation;
    }

    public void Release(Guid reservationId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(reservationId, Guid.Empty);

        var reservation = _reservations.SingleOrDefault(candidate => candidate.Id == reservationId)
            ?? throw new InvalidOperationException("The reservation was not found.");
        if (reservation.IsReleased)
        {
            return;
        }

        reservation.Release();
        AvailableQuantity += reservation.Quantity;
        Version++;
    }
}