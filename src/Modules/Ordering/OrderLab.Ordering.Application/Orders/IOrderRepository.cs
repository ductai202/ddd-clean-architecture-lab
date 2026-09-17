using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Application.Orders;

public interface IOrderRepository
{
    Task Add(Order order, CancellationToken cancellationToken);

    Task<Order?> Get(Guid orderId, CancellationToken cancellationToken);
}