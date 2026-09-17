namespace OrderLab.Ordering.Domain.Orders;

public sealed class OrderLifecycleException(string message) : InvalidOperationException(message);