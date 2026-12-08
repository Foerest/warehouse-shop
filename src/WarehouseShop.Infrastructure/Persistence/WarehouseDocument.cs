using System.Text.Json.Serialization;
using WarehouseShop.Domain.Entities;

namespace WarehouseShop.Infrastructure.Persistence;

public sealed class WarehouseDocument
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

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
                BuyerId = v.BuyerId,
            });
        }

        return new WarehouseDocument
        {
            Id = warehouse.Id,
            Name = warehouse.Name,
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
            vehicles.Add(v.ToDomain());
        }

        return new Warehouse(
            id: Id,
            name: Name,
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

    [JsonPropertyName("buyerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BuyerId { get; init; }

    public Vehicle ToDomain() => new(
        id: Id,
        make: Make,
        model: Model,
        year: Year,
        price: Price,
        licensed: Licensed,
        dateAddedUtc: DateAddedUtc,
        isSold: IsSold,
        soldAtUtc: SoldAtUtc,
        buyerId: BuyerId);
}

/// <summary>One row of the "purchases by buyer" query (a warehouse joined with one of its vehicles).</summary>
public sealed class BuyerPurchaseDocument
{
    [JsonPropertyName("warehouseId")]
    public required string WarehouseId { get; init; }

    [JsonPropertyName("warehouseName")]
    public required string WarehouseName { get; init; }

    [JsonPropertyName("vehicle")]
    public required VehicleDocument Vehicle { get; init; }
}
