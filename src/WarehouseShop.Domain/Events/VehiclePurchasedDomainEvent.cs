namespace WarehouseShop.Domain.Events;

public sealed record VehiclePurchasedDomainEvent(
    string WarehouseId,
    string WarehouseName,
    int VehicleId,
    string Make,
    string Model,
    decimal Price,
    string BuyerId,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;
