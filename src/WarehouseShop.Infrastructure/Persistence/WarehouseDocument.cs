using System.Text.Json.Serialization;
using WarehouseShop.Domain.Entities;

namespace WarehouseShop.Infrastructure.Persistence;

public sealed class WarehouseDocument
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("partitionKey")]
    public required string PartitionKey { get; init; }

    [JsonPropertyName("_etag")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ETag { get; init; }

    [JsonPropertyName("location")]
    public required GeoLocationDocument Location { get; init; }

    [JsonPropertyName("vehicleSectionLocation")]
    public required string VehicleSectionLocation { get; init; }

    [JsonPropertyName("vehicles")]
    public required IReadOnlyList<VehicleDocument> Vehicles { get; init; }

    public static WarehouseDocument FromDomain(Warehouse warehouse, string? eTagOverride = null)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        string? resolvedETag = eTagOverride ?? (string.IsNullOrWhiteSpace(warehouse.ETag) ? null : warehouse.ETag);
        var vehicles = new List<VehicleDocument>(warehouse.Vehicles.Count);
        foreach (Vehicle v in warehouse.Vehicles)
        {
            vehicles.Add(new VehicleDocument
            {
                Id = v.Id,
                Make = v.Make,
                Model = v.Model,
                Year = v.Year,
                Price = v.Price,
                Licensed = v.Licensed,
                DateAddedUtc = v.DateAddedUtc,
                IsSold = v.IsSold,
                SoldAtUtc = v.SoldAtUtc,
            });
        }

        return new WarehouseDocument
        {
            Id = warehouse.Id,
            PartitionKey = warehouse.Name,
            ETag = resolvedETag,
            Location = new GeoLocationDocument
            {
                Latitude = warehouse.Location.Latitude,
                Longitude = warehouse.Location.Longitude,
            },
            VehicleSectionLocation = warehouse.VehicleSectionLocation,
            Vehicles = vehicles,
        };
    }

    public Warehouse ToDomain()
    {
        var vehicles = new List<Vehicle>(Vehicles.Count);
        foreach (VehicleDocument v in Vehicles)
        {
            vehicles.Add(new Vehicle(
                id: v.Id,
                make: v.Make,
                model: v.Model,
                year: v.Year,
                price: v.Price,
                licensed: v.Licensed,
                dateAddedUtc: v.DateAddedUtc,
                isSold: v.IsSold,
                soldAtUtc: v.SoldAtUtc));
        }

        return new Warehouse(
            id: Id,
            name: PartitionKey,
            location: new GeoLocation(Location.Latitude, Location.Longitude),
            vehicleSectionLocation: VehicleSectionLocation,
            vehicles: vehicles,
            eTag: ETag ?? string.Empty);
    }
}

public sealed class GeoLocationDocument
{
    [JsonPropertyName("latitude")]
    public double Latitude { get; init; }

    [JsonPropertyName("longitude")]
    public double Longitude { get; init; }
}

public sealed class VehicleDocument
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("make")]
    public required string Make { get; init; }

    [JsonPropertyName("model")]
    public required string Model { get; init; }

    [JsonPropertyName("year")]
    public int Year { get; init; }

    [JsonPropertyName("price")]
    public decimal Price { get; init; }

    [JsonPropertyName("licensed")]
    public bool Licensed { get; init; }

    [JsonPropertyName("dateAddedUtc")]
    public DateTimeOffset DateAddedUtc { get; init; }

    [JsonPropertyName("isSold")]
    public bool IsSold { get; init; }

    [JsonPropertyName("soldAtUtc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SoldAtUtc { get; init; }
}
