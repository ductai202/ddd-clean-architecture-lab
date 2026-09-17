namespace OrderLab.Catalog.Contracts;

public sealed record ProductSnapshot(
    Guid ProductId,
    string Sku,
    string Name,
    decimal UnitPrice,
    string Currency);