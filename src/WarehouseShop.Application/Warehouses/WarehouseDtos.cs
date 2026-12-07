using WarehouseShop.Domain.Entities;

namespace WarehouseShop.Application.Warehouses;

public sealed record GeoLocationDto(double Latitude, double Longitude);

public sealed record VehicleDto(
    int Id,
    string Make,
    string Model,
    int Year,
    decimal Price,
    bool Licensed,
    DateTimeOffset DateAddedUtc,
    bool IsSold,
    DateTimeOffset? SoldAtUtc);

public sealed record WarehouseSummaryDto(
    string Id,
    string Name,
    GeoLocationDto Location,
    string VehicleSectionLocation,
    int TotalVehicles,
    int AvailableVehicles);

public sealed record WarehouseDetailDto(
    string Id,
    string Name,
    GeoLocationDto Location,
    string VehicleSectionLocation,
    string ETag,
    IReadOnlyList<VehicleDto> Vehicles);

public sealed record PurchaseReceiptDto(
    string WarehouseId,
    string WarehouseName,
    string NewETag,
    IReadOnlyList<VehicleDto> PurchasedVehicles,
    decimal TotalPrice);

public static class WarehouseMapper
{
    public static WarehouseSummaryDto ToSummary(Warehouse warehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        int available = 0;
        foreach (Vehicle vehicle in warehouse.Vehicles)
        {
            if (vehicle.Licensed && !vehicle.IsSold)
            {
                available++;
            }
        }

        return new WarehouseSummaryDto(
            Id: warehouse.Id,
            Name: warehouse.Name,
            Location: new GeoLocationDto(warehouse.Location.Latitude, warehouse.Location.Longitude),
            VehicleSectionLocation: warehouse.VehicleSectionLocation,
            TotalVehicles: warehouse.Vehicles.Count,
            AvailableVehicles: available);
    }

    public static WarehouseDetailDto ToDetail(Warehouse warehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        var vehicles = new List<VehicleDto>(warehouse.Vehicles.Count);
        foreach (Vehicle v in warehouse.Vehicles)
        {
            vehicles.Add(ToVehicleDto(v));
        }

        return new WarehouseDetailDto(
            Id: warehouse.Id,
            Name: warehouse.Name,
            Location: new GeoLocationDto(warehouse.Location.Latitude, warehouse.Location.Longitude),
            VehicleSectionLocation: warehouse.VehicleSectionLocation,
            ETag: warehouse.ETag,
            Vehicles: vehicles);
    }

    public static VehicleDto ToVehicleDto(Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);

        return new VehicleDto(
            Id: vehicle.Id,
            Make: vehicle.Make,
            Model: vehicle.Model,
            Year: vehicle.Year,
            Price: vehicle.Price,
            Licensed: vehicle.Licensed,
            DateAddedUtc: vehicle.DateAddedUtc,
            IsSold: vehicle.IsSold,
            SoldAtUtc: vehicle.SoldAtUtc);
    }
}
