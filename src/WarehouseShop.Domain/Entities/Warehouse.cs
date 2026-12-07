using WarehouseShop.Domain.Events;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Domain.Entities;

public sealed class Warehouse
{
    private readonly List<Vehicle> _vehicles;
    private readonly List<IDomainEvent> _domainEvents = [];

    public Warehouse(
        string id,
        string name,
        GeoLocation location,
        string vehicleSectionLocation,
        IEnumerable<Vehicle> vehicles,
        string eTag = "")
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new DomainValidationException("Warehouse id is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Warehouse name is required.");
        }

        if (string.IsNullOrWhiteSpace(vehicleSectionLocation))
        {
            throw new DomainValidationException("Vehicle section location is required.");
        }

        ArgumentNullException.ThrowIfNull(vehicles);

        Id = id.Trim();
        Name = name.Trim();
        Location = location;
        VehicleSectionLocation = vehicleSectionLocation.Trim();
        _vehicles = [.. vehicles];
        ETag = eTag ?? string.Empty;
    }

    public string Id { get; }

    public string Name { get; }

    public GeoLocation Location { get; }

    public string VehicleSectionLocation { get; }

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public string ETag { get; private set; }

    public IReadOnlyList<Vehicle> BuyVehicles(
        IReadOnlyCollection<int> vehicleIds,
        string buyerId,
        DateTimeOffset purchasedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(vehicleIds);

        if (string.IsNullOrWhiteSpace(buyerId))
        {
            throw new DomainValidationException("A buyer is required to purchase vehicles.");
        }

        if (vehicleIds.Count == 0)
        {
            throw new DomainValidationException("At least one vehicle id must be specified.");
        }

        var seen = new HashSet<int>();
        var byId = _vehicles.ToDictionary(v => v.Id);
        var targets = new List<Vehicle>(vehicleIds.Count);

        foreach (int vehicleId in vehicleIds)
        {
            if (!seen.Add(vehicleId))
            {
                throw new DomainValidationException($"Duplicate vehicle id {vehicleId} in purchase request.");
            }

            if (!byId.TryGetValue(vehicleId, out Vehicle? vehicle))
            {
                throw new VehicleNotFoundException($"Vehicle {vehicleId} was not found in warehouse '{Id}'.");
            }

            vehicle.EnsureCanBePurchased();
            targets.Add(vehicle);
        }

        foreach (Vehicle vehicle in targets)
        {
            vehicle.MarkSold(buyerId, purchasedAtUtc);
            _domainEvents.Add(new VehiclePurchasedDomainEvent(
                WarehouseId: Id,
                WarehouseName: Name,
                VehicleId: vehicle.Id,
                Make: vehicle.Make,
                Model: vehicle.Model,
                Price: vehicle.Price,
                BuyerId: buyerId,
                OccurredAtUtc: purchasedAtUtc));
        }

        return targets.AsReadOnly();
    }

    public IReadOnlyList<IDomainEvent> DequeueDomainEvents()
    {
        if (_domainEvents.Count == 0)
        {
            return [];
        }

        IDomainEvent[] snapshot = [.. _domainEvents];
        _domainEvents.Clear();
        return snapshot;
    }
}
