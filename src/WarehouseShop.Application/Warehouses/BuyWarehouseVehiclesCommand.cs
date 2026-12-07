using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Events;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Application.Warehouses;

public sealed record BuyWarehouseVehiclesCommand(
    string WarehouseId,
    string WarehouseName,
    string ExpectedETag,
    IReadOnlyCollection<int> VehicleIds);

public sealed class BuyWarehouseVehiclesHandler(
    IWarehouseRepository repository,
    IDomainEventDispatcher eventDispatcher,
    TimeProvider timeProvider)
    : ICommandHandler<BuyWarehouseVehiclesCommand, PurchaseReceiptDto>
{
    private readonly IWarehouseRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IDomainEventDispatcher _eventDispatcher = eventDispatcher ?? throw new ArgumentNullException(nameof(eventDispatcher));
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    public async Task<PurchaseReceiptDto> HandleAsync(
        BuyWarehouseVehiclesCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.WarehouseId))
        {
            throw new DomainValidationException("WarehouseId is required.");
        }

        if (string.IsNullOrWhiteSpace(command.WarehouseName))
        {
            throw new DomainValidationException("WarehouseName (partition key) is required.");
        }

        if (string.IsNullOrWhiteSpace(command.ExpectedETag))
        {
            throw new DomainValidationException("ExpectedETag (or If-Match header) is required for optimistic concurrency.");
        }

        if (command.VehicleIds is null || command.VehicleIds.Count == 0)
        {
            throw new DomainValidationException("At least one vehicle id is required.");
        }

        string id = command.WarehouseId.Trim();
        string partitionKey = command.WarehouseName.Trim();

        Warehouse? warehouse = await _repository
            .GetByIdAsync(id, partitionKey, cancellationToken)
            .ConfigureAwait(false);

        if (warehouse is null)
        {
            throw new WarehouseNotFoundException(
                $"Warehouse '{id}' in partition '{partitionKey}' was not found.");
        }

        IReadOnlyList<Vehicle> purchased = warehouse.BuyVehicles(command.VehicleIds, _timeProvider.GetUtcNow());

        // Persist with optimistic concurrency BEFORE publishing domain events.
        Warehouse saved = await _repository
            .ReplaceAsync(warehouse, command.ExpectedETag.Trim(), cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<IDomainEvent> events = warehouse.DequeueDomainEvents();
        if (events.Count > 0)
        {
            await _eventDispatcher.DispatchAsync(events, cancellationToken).ConfigureAwait(false);
        }

        var purchasedDtos = new List<VehicleDto>(purchased.Count);
        decimal total = 0m;
        foreach (Vehicle vehicle in purchased)
        {
            purchasedDtos.Add(WarehouseMapper.ToVehicleDto(vehicle));
            total += vehicle.Price;
        }

        return new PurchaseReceiptDto(
            WarehouseId: saved.Id,
            WarehouseName: saved.Name,
            NewETag: saved.ETag,
            PurchasedVehicles: purchasedDtos,
            TotalPrice: total);
    }
}
