namespace WarehouseShop.Domain.Events;

public interface IDomainEvent
{
    DateTimeOffset OccurredAtUtc { get; }
}
