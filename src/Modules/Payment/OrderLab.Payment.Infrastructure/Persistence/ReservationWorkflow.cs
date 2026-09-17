namespace OrderLab.Payment.Infrastructure.Persistence;

public sealed class ReservationWorkflow
{
    private List<ReservationExpectation> _expectedReservations = [];
    private List<ReceivedReservation> _receivedReservations = [];

    private ReservationWorkflow()
    {
    }

    private ReservationWorkflow(Guid paymentId, Guid orderId, IEnumerable<ReservationExpectation> expectedReservations)
    {
        Id = Guid.NewGuid();
        PaymentId = paymentId;
        OrderId = orderId;
        _expectedReservations = expectedReservations.ToList();
    }

    public Guid Id { get; private set; }

    public Guid PaymentId { get; private set; }

    public Guid OrderId { get; private set; }

    public IReadOnlyCollection<ReservationExpectation> ExpectedReservations => _expectedReservations;

    public IReadOnlyCollection<ReceivedReservation> ReceivedReservations => _receivedReservations;

    public bool IsFailed { get; private set; }

    public static ReservationWorkflow Create(
        Guid paymentId,
        Guid orderId,
        IReadOnlyCollection<(string Sku, int Quantity)> expectedReservations) =>
        new(
            paymentId,
            orderId,
            expectedReservations.Select(item => new ReservationExpectation(item.Sku, item.Quantity)));

    public bool RecordReservation(Guid reservationId, string sku, int quantity)
    {
        if (_receivedReservations.Any(reservation => reservation.ReservationId == reservationId))
        {
            return false;
        }

        var expectation = _expectedReservations.SingleOrDefault(item =>
            string.Equals(item.Sku, sku, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"SKU '{sku}' was not expected for this workflow.");
        var receivedQuantity = _receivedReservations
            .Where(item => string.Equals(item.Sku, sku, StringComparison.Ordinal))
            .Sum(item => item.Quantity) + quantity;
        if (receivedQuantity > expectation.Quantity)
        {
            throw new InvalidOperationException($"Received quantity exceeds the expected reservation for SKU '{sku}'.");
        }

        _receivedReservations.Add(new ReceivedReservation(reservationId, sku, quantity));
        return true;
    }

    public bool HasAllReservations() => _expectedReservations.All(expectation =>
        _receivedReservations
            .Where(reservation => string.Equals(reservation.Sku, expectation.Sku, StringComparison.Ordinal))
            .Sum(reservation => reservation.Quantity) == expectation.Quantity);

    public bool RecordFailure()
    {
        if (IsFailed)
        {
            return false;
        }

        IsFailed = true;
        return true;
    }
}

public sealed class ReservationExpectation
{
    private ReservationExpectation()
    {
        Sku = null!;
    }

    internal ReservationExpectation(string sku, int quantity)
    {
        Id = Guid.NewGuid();
        Sku = sku;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }

    public string Sku { get; private set; }

    public int Quantity { get; private set; }
}

public sealed class ReceivedReservation
{
    private ReceivedReservation()
    {
        Sku = null!;
    }

    internal ReceivedReservation(Guid reservationId, string sku, int quantity)
    {
        Id = Guid.NewGuid();
        ReservationId = reservationId;
        Sku = sku;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }

    public Guid ReservationId { get; private set; }

    public string Sku { get; private set; }

    public int Quantity { get; private set; }
}