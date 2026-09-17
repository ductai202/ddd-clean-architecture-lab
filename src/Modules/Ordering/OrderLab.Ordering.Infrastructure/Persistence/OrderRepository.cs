using Microsoft.EntityFrameworkCore;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class OrderRepository(OrderingDbContext database) : IOrderRepository
{
    public Task Add(Order order, CancellationToken cancellationToken) =>
        database.Orders.AddAsync(order, cancellationToken).AsTask();

    public Task<Order?> Get(Guid orderId, CancellationToken cancellationToken) =>
        database.Orders.SingleOrDefaultAsync(order => order.Id == orderId, cancellationToken);
}